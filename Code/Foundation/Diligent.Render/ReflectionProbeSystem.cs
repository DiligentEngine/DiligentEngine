using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Reflection probes: local, parallax corrected cubemap reflections, each fragment blending the
/// view's probes whose boxes hold it.
///
/// Three resources. The captured array holds each probe's raw six face render of the scene.
/// The prefiltered array holds its convolved specular, one level per roughness, which is what
/// the forward samples. The metadata buffer carries each probe's centre, box, blend and slice,
/// which the forward reads per fragment to test and weigh it.
///
/// A probe keeps its slice from frame to frame, keyed on a stable per entity tag, so only a
/// probe that is new or has moved captures again. That static caching is the whole point: a
/// six face render per probe per frame would cost more than the reflections are worth.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources. The fixed arrays are
/// [InlineArray] structs, as the Beef's were, which keeps them in the object rather than as six
/// more allocations. Both ShaderStage enums are in scope, so each use is qualified.
public sealed class ReflectionProbeSystem : IDisposable
{
    /// The roughness of a level is its index over the last.
    public const uint PrefilterMips = 5;

    /// ONE resolution for every probe, captured and prefiltered alike: they share one cube
    /// array, and its slices cannot differ (SetResolution).
    public const uint MaxProbes = RenderLimits.MaxReflectionProbes;

    public const TextureFormat CubeFormat = TextureFormat.RGBA16Float;

    /// The face cameras' planes, which have to cover the box's inside out to distant geometry
    /// and the sky.
    public const float CaptureNear = 0.1f;
    public const float CaptureFar = 1000.0f;

    private const uint InvalidSlot = 0xFFFFFFFF;

    /// The probe and layer counts as ints, which is what [InlineArray] takes.
    private const int SlotCount = (int)MaxProbes;
    private const int FaceSlotCount = SlotCount * 6;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;

    private readonly List<ProbeCaptureTask> m_captures = [];
    private readonly List<SceneRange> m_sceneRanges = [];
    private readonly Dictionary<ulong, uint> m_slots = [];

    /// The arrays' size from now on, and the size they were made at.
    private uint m_resolution = 128;
    private uint m_arraysResolution;

    // The captured into prefiltered blit, which corrects the horizontal mirror the face
    // cameras leave. Per face two dimensional views, so the filtering stays within a face and
    // a smooth gradient like the sky shows no seam across one.
    private BindGroupLayoutHandle m_blitLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_blitPipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_blitPipeline = RenderPipelineHandle.Invalid;
    private FaceViewArray m_capturedFaceViews;
    private FaceGroupArray m_blitFaceBindGroups;

    // The roughness convolution, from the corrected first level into the rest.
    private BindGroupLayoutHandle m_prefilterLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_prefilterPipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_prefilterPipeline = RenderPipelineHandle.Invalid;
    private ulong m_pipelineShaderVersion;
    private SlotViewArray m_prefilterSourceViews;
    private SlotGroupArray m_prefilterSourceBindGroups;

    private TextureHandle m_capturedCube = TextureHandle.Invalid;
    private TextureViewHandle m_capturedArrayView = TextureViewHandle.Invalid;

    /// Persists ACROSS frames, since the resource is imported rather than transient.
    private ResourceState m_capturedState = ResourceState.Undefined;
    private bool m_layoutsInitialised;

    private TextureHandle m_prefilterCube = TextureHandle.Invalid;
    private TextureViewHandle m_prefilterArrayView = TextureViewHandle.Invalid;
    private ResourceState m_prefilterState = ResourceState.Undefined;

    private BufferHandle m_probeBuffer = BufferHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;

    private uint m_nextSlot;

    /// BeginFrame's count, for SlotState.LastSeen.
    private ulong m_frame;

    private SlotStateArray m_slotStates;
    private ProbeArray m_cpuProbes;
    private uint m_active;

    public ReflectionProbeSystem(IDevice device, ShaderSystem shaders)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
    }

    /// The arrays' size: BeginFrame keeps them at the one set.
    public uint Resolution => m_resolution;

    public uint ActiveCount => m_active;

    /// This frame's records, which are what Upload copies and a consumer reads.
    public ReadOnlySpan<GpuProbe> CpuProbes => ((ReadOnlySpan<GpuProbe>)m_cpuProbes)[..(int)m_active];

    public ReadOnlySpan<ProbeCaptureTask> Captures => CollectionsMarshal.AsSpan(m_captures);

    /// The captured array as a sample view, which the forward binds directly for its sharp
    /// first level. The same view the import uses, so there is one allocation of it.
    public TextureViewHandle CapturedSampleView => m_capturedArrayView;

    public TextureViewHandle PrefilterArrayView => m_prefilterArrayView;

    public BufferHandle ProbeBuffer => m_probeBuffer;

    public SamplerHandle Sampler => m_sampler;

    public static uint LayerBase(uint slot) => slot * 6;

    public Result Initialize()
    {
        if (!CreateResources())
        {
            return ErrorCode.Unknown;
        }

        if (!CreateBlitPipeline() || !CreatePrefilterPipeline())
        {
            return ErrorCode.Unknown;
        }

        m_pipelineShaderVersion = ShaderVersion();
        return Result.Ok;
    }

    /// Every probe's face resolution from now on (a quality level's environment tier). At the
    /// next BeginFrame the arrays are remade at it, and every probe is captured once more.
    public void SetResolution(uint resolution) =>
        m_resolution = System.Math.Clamp(resolution, 32u, 512u);

    /// Opens the frame, clearing the record accumulation. The slots and what has been captured
    /// persist; only this frame's ranges and capture list are per frame.
    public void BeginFrame()
    {
        // Another resolution (a quality level's environment tier): the arrays are remade at it,
        // and every probe is captured again, once (an uncaptured slot is dirty at its next
        // Assign).
        if (m_capturedCube.IsValid && (m_arraysResolution != m_resolution))
        {
            uint previous = m_arraysResolution;
            ReleaseArrays();
            if (!CreateArrays())
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Render: reflection probes: the arrays did not remake at {m_resolution}; back to {previous}");
                ReleaseArrays();
                m_resolution = previous;
                _ = CreateArrays();
            }

            for (int i = 0; i < SlotCount; i++)
            {
                m_slotStates[i].Captured = false;
            }
        }

        ulong shaderVersion = ShaderVersion();
        if (shaderVersion != m_pipelineShaderVersion)
        {
            // The layouts and the cached groups survive a reload; only the pipelines rebuild.
            if (m_blitPipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_blitPipeline);
            }

            if (m_prefilterPipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_prefilterPipeline);
            }

            _ = CreateBlitPipeline();
            _ = CreatePrefilterPipeline();
            m_pipelineShaderVersion = shaderVersion;
        }

        m_frame++;
        m_active = 0;
        m_captures.Clear();
        m_sceneRanges.Clear();
    }

    /// Maps ONE SCENE's probes onto their persistent slots and appends their records to this
    /// frame's buffer. Called once per extracted scene per frame; a scene assigned twice, which
    /// is what several views of one scene amount to, is a no op the second time.
    ///
    /// A probe is marked for capture when it takes a new slot or its transform has changed.
    /// A slot passes to another probe only once its own was not assigned in a frame (SlotFor).
    /// Probes beyond the limit are dropped.
    public uint Assign(ExtractedScene scene, ReadOnlySpan<ReflectionProbe> probes)
    {
        foreach (SceneRange existing in CollectionsMarshal.AsSpan(m_sceneRanges))
        {
            // This frame's records for a scene are the same whichever view asks.
            if (ReferenceEquals(existing.Scene, scene))
            {
                return m_active;
            }
        }

        SceneRange range = new SceneRange
        {
            Scene = scene,
            Base = m_active,
        };

        foreach (ReflectionProbe probe in probes)
        {
            if (m_active >= MaxProbes)
            {
                break;
            }

            uint slot = SlotFor(probe.Key);
            if (slot == InvalidSlot)
            {
                continue;
            }

            Float3 boxMin = probe.Center - probe.HalfExtents;
            Float3 boxMax = probe.Center + probe.HalfExtents;

            GpuProbe record = new GpuProbe
            {
                Center = probe.Center,
                Intensity = probe.Intensity,
                BoxMin = boxMin,
                BlendDistance = probe.BlendDistance,
                BoxMax = boxMax,
                Slice = slot,
                MipCount = PrefilterMips,
                Priority = probe.Priority,
                Parallax = probe.Parallax ? 1.0f : 0.0f,
            };

            m_cpuProbes[(int)m_active] = record;

            int index = (int)slot;
            ulong signature = TransformSignature(probe);
            if (!m_slotStates[index].Captured || (m_slotStates[index].Signature != signature)
                || (probe.Update == ProbeUpdateMode.Realtime)
                || (m_slotStates[index].CaptureRequest != probe.CaptureRequest))
            {
                m_slotStates[index].Dirty = true;
            }

            m_slotStates[index].Signature = signature;
            m_slotStates[index].CaptureRequest = probe.CaptureRequest;
            m_slotStates[index].ProbeKey = probe.Key;
            m_slotStates[index].LastSeen = m_frame;

            if (m_slotStates[index].Dirty)
            {
                // Deduplicated BY SLOT: a scene assigned twice, or a reused key, must not
                // queue the same capture again.
                bool queued = false;
                foreach (ProbeCaptureTask task in CollectionsMarshal.AsSpan(m_captures))
                {
                    if (task.Slot == slot)
                    {
                        queued = true;
                        break;
                    }
                }

                // The capture renders THIS probe's own scene, never another's geometry.
                if (!queued)
                {
                    m_captures.Add(new ProbeCaptureTask(slot, probe.Center, scene));
                }
            }

            m_active++;
        }

        range.Count = m_active - range.Base;
        m_sceneRanges.Add(range);
        return m_active;
    }

    /// This frame's record range for a scene.
    public ProbeRange RangeFor(ExtractedScene scene)
    {
        foreach (SceneRange range in CollectionsMarshal.AsSpan(m_sceneRanges))
        {
            if (ReferenceEquals(range.Scene, scene))
            {
                return new ProbeRange(range.Base, range.Count);
            }
        }

        return new ProbeRange();
    }

    /// Copies this frame's records into the metadata buffer. Once per frame, after assigning.
    public unsafe void Upload()
    {
        if (!m_probeBuffer.IsValid || (m_active == 0))
        {
            return;
        }

        GpuProbe* mapped = (GpuProbe*)m_device.Map(m_probeBuffer);
        if (mapped != null)
        {
            CpuProbes.CopyTo(new Span<GpuProbe>(mapped, (int)m_active));
            m_device.Unmap(m_probeBuffer);
        }
    }

    public void MarkCaptured(uint slot)
    {
        if (slot < MaxProbes)
        {
            m_slotStates[(int)slot].Captured = true;
            m_slotStates[(int)slot].Dirty = false;
        }
    }

    /// Puts the WHOLE captured array into a readable state once, outside the graph, so the
    /// slices no probe has claimed are not left undefined when the forward binds the array. It
    /// only does anything the first time.
    public void InitLayouts(ICommandEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (m_layoutsInitialised)
        {
            return;
        }

        encoder.TransitionTexture(m_capturedCube, ResourceState.Undefined,
            ResourceState.ShaderRead);
        encoder.TransitionTexture(m_prefilterCube, ResourceState.Undefined,
            ResourceState.ShaderRead);
        m_capturedState = ResourceState.ShaderRead;
        m_prefilterState = ResourceState.ShaderRead;
        m_layoutsInitialised = true;
    }

    /// Imports the captured array whole; the capture passes target individual layers through
    /// their own subresource ranges. Its state persists across frames, as the shadow atlas's
    /// does.
    public RGHandle ImportCaptured(Diligent.RenderGraph.RenderGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);

        RGHandle handle = graph.ImportTarget("probes.captured", m_capturedCube,
            m_capturedArrayView, ResourceState.ShaderRead, m_capturedState);
        m_capturedState = ResourceState.ShaderRead;
        return handle;
    }

    /// Imports the prefiltered array, which is a SEPARATE texture from the captured one and
    /// never a capture target, so there is no read against write between the two.
    public RGHandle ImportPrefiltered(Diligent.RenderGraph.RenderGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);

        RGHandle handle = graph.ImportTarget("probes.prefilter", m_prefilterCube,
            m_prefilterArrayView, ResourceState.ShaderRead, m_prefilterState);
        m_prefilterState = ResourceState.ShaderRead;
        return handle;
    }

    /// Bridges the captured faces into the prefiltered array's first level, correcting the
    /// horizontal mirror the face cameras leave. That level stays sharp, being roughness
    /// nought; the convolution below fills the rougher ones.
    public void DeclareBlit(Diligent.RenderGraph.RenderGraph graph, RGHandle captured,
        RGHandle prefiltered, uint slot)
    {
        ArgumentNullException.ThrowIfNull(graph);

        // A shader broken mid reload: skip until it compiles again.
        if (!m_blitPipeline.IsValid)
        {
            return;
        }

        for (uint face = 0; face < 6; face++)
        {
            BindGroupHandle faceBindGroup = EnsureFaceBlit(slot, face);
            if (!faceBindGroup.IsValid)
            {
                continue;
            }

            uint layer = (slot * 6) + face;
            _ = graph.AddRenderPass("probes.blit", builder =>
            {
                _ = builder.SetColorTarget(0, prefiltered, LoadOp.Clear, StoreOp.Store,
                    ClearColor.Black, new RGSubresourceRange(0, 0, layer, 1));
                _ = builder.ReadTexture(captured);
                _ = builder.SetViewport(0, 0, m_arraysResolution, m_arraysResolution);
                _ = builder.NeverCull();

                _ = builder.SetExecute(encoder =>
                {
                    encoder.SetPipeline(m_blitPipeline);
                    encoder.SetBindGroup(0, faceBindGroup);
                    encoder.Draw(3, 1, 0, 0);
                });
            });
        }
    }

    /// Convolves the prefiltered first level into the rougher ones. The graph orders it after
    /// the blit, which wrote that level, through the handle they share.
    public unsafe void DeclarePrefilter(Diligent.RenderGraph.RenderGraph graph,
        RGHandle prefiltered, uint slot)
    {
        ArgumentNullException.ThrowIfNull(graph);

        if (!m_prefilterPipeline.IsValid)
        {
            return;
        }

        BindGroupHandle sourceBindGroup = EnsurePrefilterSource(slot);
        if (!sourceBindGroup.IsValid)
        {
            return;
        }

        for (uint mip = 1; mip < PrefilterMips; mip++)
        {
            uint level = mip;
            float roughness = mip / (float)(PrefilterMips - 1);
            uint resolution = System.Math.Max(m_arraysResolution >> (int)mip, 1u);

            for (uint face = 0; face < 6; face++)
            {
                // A COPY of the face index, where the Beef's closure copied it for itself: a C#
                // lambda captures the loop variable, which by execute time holds six.
                uint faceIndex = face;
                _ = graph.AddRenderPass("probes.prefilter", builder =>
                {
                    _ = builder.ReadTexture(prefiltered,
                        new RGSubresourceRange(0, 1, slot * 6, 6));
                    _ = builder.SetColorTarget(0, prefiltered, LoadOp.Clear, StoreOp.Store,
                        ClearColor.Black,
                        new RGSubresourceRange(level, 1, (slot * 6) + faceIndex, 1));
                    _ = builder.SetViewport(0, 0, resolution, resolution);
                    _ = builder.NeverCull();

                    _ = builder.SetExecute(encoder =>
                    {
                        ProbePrefilterPush push = new ProbePrefilterPush
                        {
                            FaceIndex = (int)faceIndex,
                            Roughness = roughness,
                        };

                        encoder.SetPipeline(m_prefilterPipeline);
                        encoder.SetBindGroup(0, sourceBindGroup);
                        encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                            (uint)sizeof(ProbePrefilterPush), &push);
                        encoder.Draw(3, 1, 0, 0);
                    });
                });
            }
        }
    }

    public void Dispose() => DestroyResources();

    /// A cheap signature over what a capture depends on. Exact equality is all that is wanted
    /// here: the question is only whether it changed since last frame.
    private static ulong TransformSignature(ReflectionProbe probe)
    {
        ulong hash = Hashing.FnvOffsetBasis;

        Mix(probe.Center.X);
        Mix(probe.Center.Y);
        Mix(probe.Center.Z);
        Mix(probe.HalfExtents.X);
        Mix(probe.HalfExtents.Y);
        Mix(probe.HalfExtents.Z);
        return hash;

        // A local function where the Beef had a mixin; it closes over the hash by reference,
        // so each call carries the running value forward as the mixin's did.
        void Mix(float value)
        {
            hash ^= BitConverter.SingleToUInt32Bits(value);
            hash = unchecked(hash * Hashing.FnvPrime);
        }
    }

    private ulong ShaderVersion() =>
        m_shaders.Version("probe_blit_vs") + m_shaders.Version("probe_blit_ps")
        + m_shaders.Version("probe_prefilter_ps");

    /// The stable slot for a key: the one it already has, else the next never used, else the
    /// slot of the probe seen longest ago that no scene assigned this frame (a probe gone, or
    /// one in a scene no longer drawn, which captures again if it comes back). With every slot
    /// holding a probe of this frame, none.
    private uint SlotFor(ulong key)
    {
        if (m_slots.TryGetValue(key, out uint existing))
        {
            return existing;
        }

        uint slot = InvalidSlot;
        if (m_nextSlot < MaxProbes)
        {
            slot = m_nextSlot++;
        }
        else
        {
            for (uint i = 0; i < MaxProbes; i++)
            {
                ulong lastSeen = m_slotStates[(int)i].LastSeen;
                if ((lastSeen < m_frame)
                    && ((slot == InvalidSlot) || (lastSeen < m_slotStates[(int)slot].LastSeen)))
                {
                    slot = i;
                }
            }

            if (slot == InvalidSlot)
            {
                return InvalidSlot;
            }

            // Not captured: the new probe captures into it.
            _ = m_slots.Remove(m_slotStates[(int)slot].ProbeKey);
            m_slotStates[(int)slot] = default;
        }

        m_slots[key] = slot;
        return slot;
    }

    private bool CreateResources()
    {
        if (!CreateArrays())
        {
            return false;
        }

        // The metadata, host visible so the forward reads this frame's records directly. It is
        // small enough that streaming it through a staging buffer would cost more than it saves.
        BufferDesc bufferDesc = new BufferDesc
        {
            Size = (ulong)Unsafe.SizeOf<GpuProbe>() * MaxProbes,
            Usage = BufferUsage.StorageRead,
            Memory = MemoryLocation.CpuToGpu,
            Label = "probes.meta",
        };

        if (!m_device.CreateBuffer(bufferDesc).TryGetValue(out m_probeBuffer))
        {
            return false;
        }

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            MipmapFilter = MipmapFilterMode.Linear,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "probes.sampler",
        };

        return m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler);
    }

    /// The captured and prefiltered cube arrays and their array views, at the current
    /// resolution.
    private bool CreateArrays()
    {
        const uint Layers = MaxProbes * 6;

        // The captured array: the raw six face render per probe, which the blit samples.
        TextureDesc capturedDesc = new TextureDesc
        {
            Format = CubeFormat,
            Width = m_resolution,
            Height = m_resolution,
            ArrayLayerCount = Layers,
            MipLevelCount = 1,
            Usage = TextureUsage.RenderTarget | TextureUsage.Sampled | TextureUsage.CopySrc,
            Label = "probes.captured",
        };

        if (!m_device.CreateTexture(capturedDesc).TryGetValue(out m_capturedCube))
        {
            return false;
        }

        TextureViewDesc capturedViewDesc = new TextureViewDesc
        {
            Format = CubeFormat,
            Dimension = TextureViewDimension.TextureCubeArray,
            ArrayLayerCount = Layers,
            MipLevelCount = 1,
        };

        if (!m_device.CreateTextureView(m_capturedCube, capturedViewDesc)
            .TryGetValue(out m_capturedArrayView))
        {
            return false;
        }

        // The prefiltered array, one level per roughness, which the forward samples.
        TextureDesc prefilterDesc = new TextureDesc
        {
            Format = CubeFormat,
            Width = m_resolution,
            Height = m_resolution,
            ArrayLayerCount = Layers,
            MipLevelCount = PrefilterMips,
            Usage = TextureUsage.RenderTarget | TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "probes.prefilter",
        };

        if (!m_device.CreateTexture(prefilterDesc).TryGetValue(out m_prefilterCube))
        {
            return false;
        }

        TextureViewDesc prefilterViewDesc = new TextureViewDesc
        {
            Format = CubeFormat,
            Dimension = TextureViewDimension.TextureCubeArray,
            ArrayLayerCount = Layers,
            MipLevelCount = PrefilterMips,
        };

        if (!m_device.CreateTextureView(m_prefilterCube, prefilterViewDesc)
            .TryGetValue(out m_prefilterArrayView))
        {
            return false;
        }

        m_arraysResolution = m_resolution;

        // The new arrays start undefined: their layouts are set once more.
        m_capturedState = ResourceState.Undefined;
        m_prefilterState = ResourceState.Undefined;
        m_layoutsInitialised = false;
        return true;
    }

    /// The arrays and every slot's face views and bind groups over them (the device keeps them
    /// while frames in flight sample them).
    private void ReleaseArrays()
    {
        for (int i = 0; i < FaceSlotCount; i++)
        {
            DropGroup(ref m_blitFaceBindGroups[i]);
            DropView(ref m_capturedFaceViews[i]);
        }

        for (int i = 0; i < SlotCount; i++)
        {
            DropGroup(ref m_prefilterSourceBindGroups[i]);
            DropView(ref m_prefilterSourceViews[i]);
        }

        DropView(ref m_prefilterArrayView);
        DropTexture(ref m_prefilterCube);
        DropView(ref m_capturedArrayView);
        DropTexture(ref m_capturedCube);
        m_arraysResolution = 0;
    }

    private void DropGroup(ref BindGroupHandle group)
    {
        if (!group.IsValid)
        {
            return;
        }

        m_device.DestroyBindGroup(ref group);
    }

    private void DropView(ref TextureViewHandle view)
    {
        if (!view.IsValid)
        {
            return;
        }

        m_device.DestroyTextureView(ref view);
    }

    private void DropTexture(ref TextureHandle texture)
    {
        if (!texture.IsValid)
        {
            return;
        }

        m_device.DestroyTexture(ref texture);
    }

    private bool CreateBlitPipeline()
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("probe_blit_vs",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("probe_blit_ps",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return false;
        }

        // The layouts survive a shader reload.
        if (!m_blitLayout.IsValid)
        {
            // An ARRAY view, not a plain two dimensional one: the source is ONE LAYER of the
            // captured array, and a plain two dimensional view cannot address a layer other
            // than the first on every backend. The per face view carries the slice, and the
            // shader samples the first of it.
            BindGroupLayoutEntry[] entries =
            [
                BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment,
                    TextureViewDimension.Texture2DArray),
                BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
            ];

            BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
            {
                Entries = entries,
            };

            if (!m_device.CreateBindGroupLayout(layoutDesc).TryGetValue(out m_blitLayout))
            {
                return false;
            }

            BindGroupLayoutHandle[] layouts = [m_blitLayout];
            PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
            {
                BindGroupLayouts = layouts,
            };

            if (!m_device.CreatePipelineLayout(pipelineLayoutDesc)
                .TryGetValue(out m_blitPipelineLayout))
            {
                return false;
            }
        }

        m_blitPipeline = MakeFullscreenPipeline(vertex, fragment, m_blitPipelineLayout,
            "probes.blit");
        return m_blitPipeline.IsValid;
    }

    /// The single face view and its group, built the first time a slot's face is blitted.
    /// Sampling the one layer keeps the filtering inside the face, so there are no seams.
    private BindGroupHandle EnsureFaceBlit(uint slot, uint face)
    {
        int index = (int)((slot * 6) + face);
        if (m_blitFaceBindGroups[index].IsValid)
        {
            return m_blitFaceBindGroups[index];
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = CubeFormat,
            Dimension = TextureViewDimension.Texture2DArray,
            BaseArrayLayer = (uint)index,
            ArrayLayerCount = 1,
            MipLevelCount = 1,
        };

        if (!m_device.CreateTextureView(m_capturedCube, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return BindGroupHandle.Invalid;
        }

        m_capturedFaceViews[index] = view;

        m_blitFaceBindGroups[index] = MakeSourceBindGroup(m_blitLayout, view);
        return m_blitFaceBindGroups[index];
    }

    private unsafe bool CreatePrefilterPipeline()
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("probe_blit_vs",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("probe_prefilter_ps",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return false;
        }

        if (!m_prefilterLayout.IsValid)
        {
            // An ARRAY view for the same reason as the blit's: the source is ONE CUBE of the
            // array, and a plain cube view cannot address a first face other than nought.
            BindGroupLayoutEntry[] entries =
            [
                BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment,
                    TextureViewDimension.TextureCubeArray),
                BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
            ];

            BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
            {
                Entries = entries,
            };

            if (!m_device.CreateBindGroupLayout(layoutDesc).TryGetValue(out m_prefilterLayout))
            {
                return false;
            }

            BindGroupLayoutHandle[] layouts = [m_prefilterLayout];
            PushConstantRange[] pushRanges =
            [
                new PushConstantRange
                {
                    Stages = RHI.ShaderStage.Fragment,
                    Offset = 0,
                    Size = (uint)sizeof(ProbePrefilterPush),
                },
            ];

            PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
            {
                BindGroupLayouts = layouts,
                PushConstantRanges = pushRanges,
            };

            if (!m_device.CreatePipelineLayout(pipelineLayoutDesc)
                .TryGetValue(out m_prefilterPipelineLayout))
            {
                return false;
            }
        }

        m_prefilterPipeline = MakeFullscreenPipeline(vertex, fragment,
            m_prefilterPipelineLayout, "probes.prefilter");
        return m_prefilterPipeline.IsValid;
    }

    /// The slot's own cube view of the first level, which is the convolution's source.
    private BindGroupHandle EnsurePrefilterSource(uint slot)
    {
        if (m_prefilterSourceBindGroups[(int)slot].IsValid)
        {
            return m_prefilterSourceBindGroups[(int)slot];
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = CubeFormat,
            Dimension = TextureViewDimension.TextureCubeArray,
            BaseMipLevel = 0,
            MipLevelCount = 1,
            BaseArrayLayer = slot * 6,
            ArrayLayerCount = 6,
        };

        if (!m_device.CreateTextureView(m_prefilterCube, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return BindGroupHandle.Invalid;
        }

        m_prefilterSourceViews[(int)slot] = view;

        m_prefilterSourceBindGroups[(int)slot] = MakeSourceBindGroup(m_prefilterLayout, view);
        return m_prefilterSourceBindGroups[(int)slot];
    }

    private BindGroupHandle MakeSourceBindGroup(BindGroupLayoutHandle layout,
        TextureViewHandle view)
    {
        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(view),
            BindGroupEntry.SamplerEntry(m_sampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = layout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        return bindGroup;
    }

    private RenderPipelineHandle MakeFullscreenPipeline(ShaderModuleHandle vertex,
        ShaderModuleHandle fragment, PipelineLayoutHandle layout, string label)
    {
        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = CubeFormat,
            },
        ];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = layout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            Label = label,
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        return pipeline;
    }

    private void DestroyResources()
    {
        for (int i = 0; i < FaceSlotCount; i++)
        {
            if (m_blitFaceBindGroups[i].IsValid)
            {
                m_device.DestroyBindGroup(ref m_blitFaceBindGroups[i]);
            }

            if (m_capturedFaceViews[i].IsValid)
            {
                m_device.DestroyTextureView(ref m_capturedFaceViews[i]);
            }
        }

        for (int i = 0; i < SlotCount; i++)
        {
            if (m_prefilterSourceBindGroups[i].IsValid)
            {
                m_device.DestroyBindGroup(ref m_prefilterSourceBindGroups[i]);
            }

            if (m_prefilterSourceViews[i].IsValid)
            {
                m_device.DestroyTextureView(ref m_prefilterSourceViews[i]);
            }
        }

        if (m_prefilterPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_prefilterPipeline);
        }

        if (m_prefilterPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_prefilterPipelineLayout);
        }

        if (m_prefilterLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_prefilterLayout);
        }

        if (m_blitPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_blitPipeline);
        }

        if (m_blitPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_blitPipelineLayout);
        }

        if (m_blitLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_blitLayout);
        }

        if (m_prefilterArrayView.IsValid)
        {
            m_device.DestroyTextureView(ref m_prefilterArrayView);
        }

        if (m_prefilterCube.IsValid)
        {
            m_device.DestroyTexture(ref m_prefilterCube);
        }

        if (m_capturedArrayView.IsValid)
        {
            m_device.DestroyTextureView(ref m_capturedArrayView);
        }

        if (m_capturedCube.IsValid)
        {
            m_device.DestroyTexture(ref m_capturedCube);
        }

        if (m_probeBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_probeBuffer);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
        }
    }

    private struct SlotState
    {
        public ulong ProbeKey;
        public ulong Signature;

        /// A full cube has been captured and prefiltered at least once.
        public bool Captured;

        /// It needs capturing again this frame.
        public bool Dirty;

        /// The probe's capture request count when last seen.
        public uint CaptureRequest;

        /// The frame the probe was last assigned.
        public ulong LastSeen;
    }

    /// One scene's run of records, appended in the order the scenes are assigned.
    private struct SceneRange
    {
        public ExtractedScene? Scene;
        public uint Base;
        public uint Count;
    }

    [InlineArray(FaceSlotCount)]
    private struct FaceViewArray
    {
        private TextureViewHandle m_element;
    }

    [InlineArray(FaceSlotCount)]
    private struct FaceGroupArray
    {
        private BindGroupHandle m_element;
    }

    [InlineArray(SlotCount)]
    private struct SlotViewArray
    {
        private TextureViewHandle m_element;
    }

    [InlineArray(SlotCount)]
    private struct SlotGroupArray
    {
        private BindGroupHandle m_element;
    }

    [InlineArray(SlotCount)]
    private struct SlotStateArray
    {
        private SlotState m_element;
    }

    [InlineArray(SlotCount)]
    private struct ProbeArray
    {
        private GpuProbe m_element;
    }
}
