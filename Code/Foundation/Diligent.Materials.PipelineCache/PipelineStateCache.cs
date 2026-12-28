using System;
using System.Collections.Generic;
using Diligent.Materials;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Materials.PipelineCache;

/// The render side pipeline cache: a pipeline config, the layout it draws through and the
/// target format it writes, mapped to a compiled render pipeline.
///
/// The one piece of the shader and material stack that sits OUTSIDE the resource system. A
/// pipeline is not content: it is derived from content, per render target signature, and it
/// has no identity anybody authors.
///
/// Reload is handled by VERSION POLLING at the point of use. Each entry records the shader
/// system's version of its shader when it was built, and a request compares that against
/// the current one, rebuilding lazily when a shader has been invalidated since. That costs
/// one lookup, a key compare and an integer compare per draw, and needs no listener
/// bookkeeping at all. A superseded pipeline is destroyed at once; the device keeps it while a
/// frame in flight draws with it.
public sealed class PipelineStateCache : IDisposable
{
    /// By the key's hash; each entry holds the whole key, so two configs whose hashes collide
    /// are two pipelines.
    private readonly Dictionary<ulong, List<Entry>> m_entries = [];

    private readonly ShaderSystem m_shaders;
    private readonly IDevice m_device;

    private int m_count;
    private ulong m_builds;

    /// Both are BORROWED and must outlive this.
    public PipelineStateCache(ShaderSystem shaderSystem, IDevice device)
    {
        ArgumentNullException.ThrowIfNull(shaderSystem);
        ArgumentNullException.ThrowIfNull(device);

        m_shaders = shaderSystem;
        m_device = device;
    }

    public int Size => m_count;

    /// How many pipelines it has tried to build: a failure kept is not tried again.
    public ulong BuildAttempts => m_builds;

    /// DISPOSABLE where the Beef had a destructor: the pipelines are the device's, and a
    /// finalizer is the wrong place to hand them back.
    public void Dispose() => Clear();

    /// The pipeline for this combination, built on first request and REBUILT when its
    /// shader has been reloaded since. Invalid when the build fails; a failure is kept, not
    /// tried again every draw, until the shader's version changes (an edit that may fix it).
    ///
    /// <paramref name="layout"/> is the assembled pipeline layout, which the caller owns. It
    /// takes part in the key by identity: two layouts describing the same thing are still two
    /// layouts as far as a pipeline is concerned.
    public RenderPipelineHandle GetPipeline(PipelineConfig config, PipelineLayoutHandle layout,
        TextureFormat colorOverride = TextureFormat.Undefined)
    {
        ulong hash = KeyOf(config, layout, colorOverride);
        ulong version = m_shaders.Version(config.ShaderName);

        if (m_entries.TryGetValue(hash, out List<Entry>? bucket))
        {
            // Matched on the whole key, not the hash.
            foreach (Entry entry in bucket)
            {
                if (!entry.Matches(config, layout, colorOverride))
                {
                    continue;
                }

                if (entry.BuiltVersion == version)
                {
                    return entry.Pipeline; // invalid: it failed for this version of the shader
                }

                // The shader was reloaded since this was built: the stale pipeline goes (the
                // device keeps it while a frame in flight draws with it), and one rebuilds.
                if (entry.Pipeline.IsValid)
                {
                    RenderPipelineHandle stale = entry.Pipeline;
                    m_device.DestroyRenderPipeline(ref stale);
                }

                entry.Pipeline = Build(config, layout, colorOverride);
                entry.BuiltVersion = version;
                return entry.Pipeline;
            }
        }
        else
        {
            bucket = [];
            m_entries[hash] = bucket;
        }

        // The Beef copied the config's name into the entry, because the caller's view may point
        // at storage that goes. A C# string is a reference the collector keeps alive, so the
        // config is stored as it came.
        Entry fresh = new Entry
        {
            Config = config,
            Layout = layout,
            ColorOverride = colorOverride,
            Pipeline = Build(config, layout, colorOverride),
            BuiltVersion = version,
        };
        bucket.Add(fresh);
        m_count++;
        return fresh.Pipeline;
    }

    /// Destroys every live pipeline.
    public void Clear()
    {
        foreach (KeyValuePair<ulong, List<Entry>> bucket in m_entries)
        {
            foreach (Entry entry in bucket.Value)
            {
                RenderPipelineHandle pipeline = entry.Pipeline;
                if (pipeline.IsValid)
                {
                    m_device.DestroyRenderPipeline(ref pipeline);
                }
            }
        }

        m_entries.Clear();
        m_count = 0;
    }

    private static ulong KeyOf(PipelineConfig config, PipelineLayoutHandle layout,
        TextureFormat colorOverride)
    {
        // UNCHECKED, because this folds content and MUST be allowed to wrap, as the Beef's
        // `&*` and `&+` did.
        unchecked
        {
            ulong hash = config.ContentHash;
            hash = (hash * 31) + (ulong)layout.GetHashCode();
            hash = (hash * 31) + (ulong)colorOverride;
            return hash;
        }
    }

    /// NULL rather than a passthrough blend for the opaque modes: disabling blending lets
    /// the hardware skip reading the target entirely, which a blend that happens to be an
    /// identity does not.
    private static BlendState? BlendFor(BlendMode mode) => mode switch
    {
        BlendMode.AlphaBlend => BlendState.AlphaBlend,
        BlendMode.Additive => BlendState.AlphaAdditive,
        BlendMode.Multiply => BlendState.Multiply,
        BlendMode.PremultipliedAlpha => BlendState.PremultipliedAlpha,

        // Offsets add, so overlapping distortions sum in any order; the alpha keeps the nearest
        // one's depth.
        BlendMode.Distortion => BlendState.AdditiveMaxAlpha,
        _ => null,
    };

    private static CullMode CullFor(CullModeConfig mode) => mode switch
    {
        CullModeConfig.Back => CullMode.Back,
        CullModeConfig.Front => CullMode.Front,
        _ => CullMode.None,
    };

    private RenderPipelineHandle Build(PipelineConfig config, PipelineLayoutHandle layout,
        TextureFormat colorOverride)
    {
        m_builds++;
        ShaderModuleHandle vertexModule = m_shaders.GetVariant(config.ShaderName,
            Shaders.ShaderStage.Vertex, config.ShaderFlags);
        if (!vertexModule.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = layout,
            Label = config.ShaderName,
        };

        // ---- vertex ----
        //
        // Up to two buffers, in the slot order the renderer binds them: the mesh stream first
        // and, when skinned, the skinning stream (joints at location six and weights at seven).
        // The shaders pin their input locations. An instanced draw's per instance offsets are a
        // storage buffer in its instance set, not a vertex stream.
        //
        // An ARRAY, where the Beef declared a fixed sized one on the stack and handed the
        // descriptor a pointer into it. A RHI descriptor's spans are ReadOnlyMemory here, which
        // cannot be made from the stack, and the pipeline outlives this call.
        VertexBufferLayout[] buffers =
            (config.VertexLayout == VertexLayoutType.SkinnedMesh)
                ? [VertexLayouts.BufferLayout(config.VertexLayout),
                    VertexLayouts.SkinningStreamBufferLayout()]
                : (config.VertexLayout != VertexLayoutType.None)
                    ? [VertexLayouts.BufferLayout(config.VertexLayout)]
                    : [];

        desc.Vertex.Shader = new ProgrammableStage(vertexModule, RHI.ShaderStage.Vertex);
        if (buffers.Length > 0)
        {
            desc.Vertex.Buffers = buffers;
        }

        // ---- fragment, omitted for a depth only pass ----
        if (!config.DepthOnly)
        {
            ShaderModuleHandle fragmentModule = m_shaders.GetVariant(config.ShaderName,
                Shaders.ShaderStage.Fragment, config.ShaderFlags);
            if (!fragmentModule.IsValid)
            {
                return RenderPipelineHandle.Invalid;
            }

            // The target count is honoured EXACTLY, zero included: a masked shadow pass has
            // a fragment stage that discards and writes no colour at all. Falling back to
            // one would give it a target the pass does not have.
            int count = System.Math.Min((int)config.ColorTargetCount,
                RhiLimits.MaxColorAttachments);
            ColorTargetState[] colorTargets = new ColorTargetState[count];
            for (int i = 0; i < count; i++)
            {
                // Target zero is the shaded colour, and takes the override when one is
                // given: that is how a per view HDR or LDR format reaches the pipeline.
                colorTargets[i].Format = ((i == 0) && (colorOverride != TextureFormat.Undefined))
                    ? colorOverride
                    : config.ColorFormats[i];

                // Only target zero blends. The rest are G buffer outputs, which are values
                // rather than colour and have nothing to blend with.
                colorTargets[i].Blend = (i == 0) ? BlendFor(config.BlendMode) : null;

                // The auxiliary targets write only when the config says so. A transparent
                // draw still BINDS them, because the render pass declares them, but leaves
                // the opaque normal and velocity underneath intact.
                colorTargets[i].WriteMask = ((i == 0) || config.WriteAuxTargets)
                    ? config.ColorWriteMask
                    : ColorWriteMask.None;
            }

            desc.Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragmentModule, RHI.ShaderStage.Fragment),
                Targets = colorTargets,
            };
        }

        // ---- primitive ----
        desc.Primitive.Topology = config.Topology;
        desc.Primitive.FrontFace = config.FrontFace;
        desc.Primitive.CullMode = CullFor(config.CullMode);
        desc.Primitive.FillMode = config.FillMode;

        // Asked for and supported: without the device feature the flag is invalid, and the pass
        // clips as before.
        desc.Primitive.DepthClipEnabled = !(config.DepthClamp && m_device.Features.DepthClamp);

        // ---- depth and stencil ----
        if (config.DepthMode != DepthMode.Disabled)
        {
            desc.DepthStencil = new DepthStencilState
            {
                Format = config.DepthFormat,
                DepthTestEnabled = (config.DepthMode == DepthMode.ReadWrite)
                    || (config.DepthMode == DepthMode.ReadOnly),
                DepthWriteEnabled = (config.DepthMode == DepthMode.ReadWrite)
                    || (config.DepthMode == DepthMode.WriteOnly),
                DepthCompare = config.DepthCompare,
                DepthBias = config.DepthBias,
                DepthBiasSlopeScale = config.DepthBiasSlopeScale,
            };
        }

        // ---- multisample ----
        desc.Multisample.Count = config.SampleCount;

        return m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline)
            ? pipeline
            : RenderPipelineHandle.Invalid;
    }

    /// One pipeline and the whole key it was built for.
    private sealed class Entry
    {
        public PipelineConfig Config;
        public PipelineLayoutHandle Layout;
        public TextureFormat ColorOverride;

        /// Invalid when the build failed for this version of the shader.
        public RenderPipelineHandle Pipeline;
        public ulong BuiltVersion;

        public bool Matches(PipelineConfig config, PipelineLayoutHandle layout,
            TextureFormat colorOverride) =>
            Layout.Equals(layout) && (ColorOverride == colorOverride) && Config.Equals(config);
    }
}
