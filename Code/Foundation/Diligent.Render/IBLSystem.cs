using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// Image based lighting: the split sum environment chain, PER SCENE.
///
/// Three products are built from each scene's sky. The environment cube is the source
/// radiance, written from whichever source the scene names. Nine spherical harmonic
/// coefficients carry the diffuse irradiance, which is cheaper, smoother and seamless where a
/// small irradiance cube is none of those. The prefiltered specular cube holds one importance
/// sampled level per roughness.
///
/// Shared across scenes: the integration lookup table, which the sky does not enter into, all
/// the pipelines, layouts and samplers, and the PROGRAMMATIC image and cubemap sources the
/// tools and samples set.
///
/// The rebuild only runs when a context's source has changed, but the products are imported
/// every frame, so the forward pass orders after them and samples them. A context's generation
/// comes from ONE system wide counter, so a value never collides across contexts and a
/// downstream bind group cache can key on it alone.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources. Both ShaderStage enums
/// are in scope here (the RHI's and the shader system's), so each use is qualified, as
/// PipelineStateCache does.
public sealed class IBLSystem : IDisposable
{
    public const uint EnvResolution = 256;

    /// The environment's level pyramid, which the prefilter samples according to its density.
    public const int EnvMips = 5;

    /// The roughness of a level is its index over the last.
    public const int PrefilterMips = 5;

    public const uint BrdfResolution = 256;
    public const int ShCoeffCount = 9;

    /// A sun-drawn sky bakes again once the sun has turned more than about half a degree (cos 0.5
    /// degrees) from the direction it was baked with.
    public const float SunRebakeCos = 0.99996f;

    /// A context whose scene has not rendered for this many frames is evicted, its page having
    /// been closed. Long enough that nothing in flight can still be referencing the products.
    public const ulong EvictAfterFrames = 600;

    private const TextureFormat CubeFormat = TextureFormat.RGBA16Float;
    private const TextureFormat BrdfFormat = TextureFormat.RG16Float;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly List<IblContext> m_contexts = [];

    private ulong m_frame;

    /// System wide, so context generations never collide.
    private ulong m_nextGeneration;

    /// Stable context identities, never reused.
    private ulong m_nextContextUid;

    /// The programmatic source's change tick. Contexts start at nought, so the first prepare
    /// of a textured sky sees a change.
    private ulong m_sourceStamp = 1;

    // The shared PROGRAMMATIC image source, uploaded once and sampled by the source pass.
    private TextureHandle m_equirectTexture = TextureHandle.Invalid;
    private TextureViewHandle m_equirectView = TextureViewHandle.Invalid;
    private BufferHandle m_equirectStaging = BufferHandle.Invalid;
    private SamplerHandle m_equirectSampler = SamplerHandle.Invalid;
    private BindGroupLayoutHandle m_equirectLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_equirectPipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_equirectPipeline = RenderPipelineHandle.Invalid;
    private BindGroupHandle m_equirectBindGroup = BindGroupHandle.Invalid;
    private uint m_equirectWidth;
    private uint m_equirectHeight;
    private bool m_equirectPending;

    // The shared PROGRAMMATIC cubemap source.
    private TextureHandle m_sourceCube = TextureHandle.Invalid;
    private TextureViewHandle m_sourceCubeView = TextureViewHandle.Invalid;
    private BufferHandle m_cubemapStaging = BufferHandle.Invalid;
    private RenderPipelineHandle m_cubemapPipeline = RenderPipelineHandle.Invalid;
    private BindGroupHandle m_cubemapBindGroup = BindGroupHandle.Invalid;
    private uint m_cubemapFaceSize;
    private bool m_cubemapPending;

    // The shared products and machinery.
    private TextureHandle m_brdfLut = TextureHandle.Invalid;
    private TextureViewHandle m_brdfView = TextureViewHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;

    private BindGroupLayoutHandle m_envLayout = BindGroupLayoutHandle.Invalid;

    /// A single pixel cube bound where a pipeline's layout declares the environment group but
    /// the mode has no environment source. Every declared group must be bound.
    private TextureHandle m_dummyEnvCube = TextureHandle.Invalid;
    private TextureViewHandle m_dummyEnvView = TextureViewHandle.Invalid;
    private BindGroupHandle m_dummyEnvBindGroup = BindGroupHandle.Invalid;

    private BindGroupLayoutHandle m_shLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_envOnlyLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_prefilterLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_brdfPipelineLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_shPipelineLayout = PipelineLayoutHandle.Invalid;

    private RenderPipelineHandle m_envPipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_analyticPipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_downsamplePipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_prefilterPipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_brdfPipeline = RenderPipelineHandle.Invalid;
    private ComputePipelineHandle m_shPipeline = ComputePipelineHandle.Invalid;

    private ResourceState m_brdfState = ResourceState.Undefined;
    private RGHandle m_brdfHandle = RGHandle.Invalid;

    private bool m_ready;

    /// The lookup table is constant, so it is generated once rather than per sky change.
    private bool m_brdfDone;
    private ulong m_pipelineShaderVersion;

    /// The prefiltered cube's face resolution from now on (SetPrefilterResolution).
    private uint m_prefilterResolution = 256;

    public IBLSystem(IDevice device, ShaderSystem shaders)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
    }

    /// The integration lookup table, which the sky does not enter into and every scene shares.
    public TextureViewHandle BrdfView => m_brdfView;

    public RGHandle BrdfHandle => m_brdfHandle;

    /// STATIC where the Beef had them on the instance: neither reads a field, and an instance
    /// member that could be static is a build error here.
    public static ulong ShBytes => sizeof(float) * 4 * ShCoeffCount;

    public static float MaxLod => PrefilterMips - 1;

    public bool Ready => m_ready;

    public int ContextCount => m_contexts.Count;

    public uint PrefilterResolution => m_prefilterResolution;

    public Result Initialize()
    {
        if (!CreateSharedResources())
        {
            return ErrorCode.Unknown;
        }

        if (!CreatePipelines())
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    /// The prefiltered specular cube's face resolution from now on (a quality level's
    /// environment tier). A context made at another size remakes its cube when next prepared
    /// and bakes once.
    public void SetPrefilterResolution(uint resolution) =>
        m_prefilterResolution = System.Math.Clamp(resolution, 32u, 1024u);

    /// Opens the frame: imports the shared table, declares its one time build, advances the
    /// clock, and evicts the contexts whose scenes have not rendered in a long while.
    public void BeginFrame(Diligent.RenderGraph.RenderGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);

        // A shader change rebuilds every pipeline and re runs the whole precompute, the cached
        // results being stale. Polled BEFORE the ready gate, so a broken shader turns the
        // system off and a later good one turns it back on.
        ulong shaderVersion = ShaderVersion();
        if (m_pipelineShaderVersion != shaderVersion)
        {
            m_pipelineShaderVersion = shaderVersion;

            // Only once the layouts are live, which is to say once initialised.
            if (m_envOnlyLayout.IsValid)
            {
                m_ready = RebuildPipelinesForReload();
                if (m_ready)
                {
                    foreach (IblContext context in m_contexts)
                    {
                        DestroyContext(context);
                    }

                    m_contexts.Clear();
                    m_brdfDone = false;
                }
            }
        }

        if (!m_ready)
        {
            return;
        }

        m_frame++;

        m_brdfHandle = graph.ImportTarget("ibl.brdf", m_brdfLut, m_brdfView,
            ResourceState.ShaderRead, m_brdfState);
        m_brdfState = ResourceState.ShaderRead;

        if (!m_brdfDone)
        {
            DeclareBrdf(graph, m_brdfHandle);
            m_brdfDone = true;
        }

        for (int i = m_contexts.Count - 1; i >= 0; i--)
        {
            if ((m_frame - m_contexts[i].LastUsedFrame) > EvictAfterFrames)
            {
                DestroyContext(m_contexts[i]);
                m_contexts.RemoveAt(i);
            }
        }
    }

    /// Finds or creates the SCENE's context, applies its authored sky and sun, imports its
    /// products into this frame's graph, and declares the rebuild when it is dirty. Null when
    /// the system is not available.
    public IblContext? Prepare(object scene, SkySnapshot sky, Float3 sunDir,
        Diligent.RenderGraph.RenderGraph graph)
    {
        if (!m_ready)
        {
            return null;
        }

        IblContext? context = null;
        foreach (IblContext candidate in m_contexts)
        {
            if (ReferenceEquals(candidate.Scene, scene))
            {
                context = candidate;
                break;
            }
        }

        if (context == null)
        {
            IblContext fresh = new IblContext();
            fresh.Scene = scene;
            fresh.Uid = ++m_nextContextUid;
            if (!CreateContextResources(fresh))
            {
                DestroyContext(fresh);
                return null;
            }

            m_contexts.Add(fresh);
            context = fresh;
        }

        context.LastUsedFrame = m_frame;

        // Another environment resolution (a quality level's): the prefiltered cube is remade at
        // it and the context bakes again, once.
        if (context.PrefilterResolution != m_prefilterResolution)
        {
            ReleasePrefilter(context);
            if (!CreatePrefilter(context))
            {
                return null;
            }

            context.Dirty = true;
        }

        // Only the fields BAKED INTO the cube re dirty it. The sun's angular size is drawn
        // live by the sky pass, so changing it rebuilds nothing.
        if (!PrecomputeEqual(sky, context.Sky))
        {
            context.Dirty = true;
        }

        // Only the procedural and analytic skies draw the sun into the environment; a coloured or
        // textured one bakes the same whatever the sun does. And a sun that moves a little each
        // frame (a day cycle) bakes again once it has moved past SunRebakeCos, not every frame: a
        // bake is a whole prefilter chain. The live direction is kept either way (the probe
        // capture's sky reads it).
        context.SunDir = sunDir;
        bool sunBaked = (sky.Mode == SkyMode.Procedural) || (sky.Mode == SkyMode.Analytic);
        if (sunBaked
            && (Dot(Normalized(sunDir), Normalized(context.BakedSunDir)) < SunRebakeCos))
        {
            context.Dirty = true;
        }

        if (context.Dirty)
        {
            context.BakedSunDir = sunDir;
        }

        // A programmatic source changed, so the textured modes rebake.
        if ((context.SourceStamp != m_sourceStamp)
            && ((sky.Mode == SkyMode.HDREquirect) || (sky.Mode == SkyMode.Cubemap)))
        {
            context.Dirty = true;
        }

        context.SourceStamp = m_sourceStamp;

        // The scene's OWN sky texture: rebuild the group when the PRODUCT changes, which is
        // detected by identity and never by the pointer, since a reload reuses freed addresses
        // and a deferred destruction keeps the old view alive for the frames in flight.
        if (sky.TextureUid != context.ExternalUid)
        {
            DestroyExternalBindGroups(context);
            context.ExternalUid = sky.TextureUid;

            if (sky.Texture.IsValid)
            {
                if (sky.TextureIsCube)
                {
                    if (EnsureCubemapPipeline())
                    {
                        context.ExternalCubeBindGroup = MakeSourceBindGroup(m_envLayout,
                            sky.Texture, m_sampler);
                    }
                }
                else if (EnsureEquirectPipeline())
                {
                    context.ExternalEquirectBindGroup = MakeSourceBindGroup(m_equirectLayout,
                        sky.Texture, m_equirectSampler);
                }
            }

            context.Dirty = true;
        }

        // Always store the latest: the sky pass reads the sun's size and intensity live.
        context.Sky = sky;

        ProcessContext(context, graph);
        return context;
    }

    /// Sets the shared PROGRAMMATIC image source, which is the tools' and samples' pixel path.
    /// A scene's own sky texture takes precedence over it.
    public unsafe void SetEquirect(uint width, uint height, ReadOnlySpan<float> rgba)
    {
        ulong floats = (ulong)width * height * 4;
        if (!m_ready || (width == 0) || (height == 0) || ((ulong)rgba.Length < floats))
        {
            return;
        }

        DestroyEquirect();

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA32Float,
            Width = width,
            Height = height,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "ibl.equirect",
        };

        if (!m_device.CreateTexture(textureDesc).TryGetValue(out m_equirectTexture))
        {
            return;
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA32Float,
            Dimension = TextureViewDimension.Texture2D,
        };

        if (!m_device.CreateTextureView(m_equirectTexture, viewDesc)
            .TryGetValue(out m_equirectView))
        {
            DestroyEquirect();
            return;
        }

        BufferDesc stagingDesc = new BufferDesc
        {
            Size = floats * sizeof(float),
            Usage = BufferUsage.CopySrc,
            Memory = MemoryLocation.CpuToGpu,
            Label = "ibl.equirectStaging",
        };

        if (!m_device.CreateBuffer(stagingDesc).TryGetValue(out m_equirectStaging))
        {
            DestroyEquirect();
            return;
        }

        void* mapped = m_device.Map(m_equirectStaging);
        if (mapped != null)
        {
            // Through a span of exactly the floats wanted, where the Beef memcpied the byte
            // count: the copy is then bounds checked at both ends.
            rgba[..(int)floats].CopyTo(new Span<float>(mapped, (int)floats));
            m_device.Unmap(m_equirectStaging);
        }

        if (!EnsureEquirectPipeline())
        {
            DestroyEquirect();
            return;
        }

        m_equirectBindGroup = MakeSourceBindGroup(m_equirectLayout, m_equirectView,
            m_equirectSampler);
        if (!m_equirectBindGroup.IsValid)
        {
            DestroyEquirect();
            return;
        }

        m_equirectWidth = width;
        m_equirectHeight = height;
        m_equirectPending = true;
        m_sourceStamp++;
    }

    /// Sets the shared PROGRAMMATIC cubemap source: six faces concatenated in the order right,
    /// left, up, down, forward, back, each of them the face size squared times four bytes.
    public unsafe void SetCubemap(uint faceSize, ReadOnlySpan<byte> sixFaces)
    {
        ulong faceBytes = (ulong)faceSize * faceSize * 4;
        if (!m_ready || (faceSize == 0) || ((ulong)sixFaces.Length < (faceBytes * 6)))
        {
            return;
        }

        DestroyCubemap();

        // An sRGB format, so the hardware decodes the encoded faces to linear on sampling: the
        // environment cube is a linear working space texture, and without this the sky reads
        // washed out.
        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Width = faceSize,
            Height = faceSize,
            ArrayLayerCount = 6,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "ibl.srcCube",
        };

        if (!m_device.CreateTexture(textureDesc).TryGetValue(out m_sourceCube))
        {
            return;
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Dimension = TextureViewDimension.TextureCube,
            ArrayLayerCount = 6,
        };

        if (!m_device.CreateTextureView(m_sourceCube, viewDesc).TryGetValue(out m_sourceCubeView))
        {
            DestroyCubemap();
            return;
        }

        BufferDesc stagingDesc = new BufferDesc
        {
            Size = faceBytes * 6,
            Usage = BufferUsage.CopySrc,
            Memory = MemoryLocation.CpuToGpu,
            Label = "ibl.srcCubeStaging",
        };

        if (!m_device.CreateBuffer(stagingDesc).TryGetValue(out m_cubemapStaging))
        {
            DestroyCubemap();
            return;
        }

        void* mapped = m_device.Map(m_cubemapStaging);
        if (mapped != null)
        {
            int bytes = (int)(faceBytes * 6);
            sixFaces[..bytes].CopyTo(new Span<byte>(mapped, bytes));
            m_device.Unmap(m_cubemapStaging);
        }

        if (!EnsureCubemapPipeline())
        {
            DestroyCubemap();
            return;
        }

        m_cubemapBindGroup = MakeSourceBindGroup(m_envLayout, m_sourceCubeView, m_sampler);
        if (!m_cubemapBindGroup.IsValid)
        {
            DestroyCubemap();
            return;
        }

        m_cubemapFaceSize = faceSize;
        m_cubemapPending = true;
        m_sourceStamp++;
    }

    /// Copies a pending source from its staging buffer BEFORE the graph executes, so the
    /// environment build samples an uploaded and readable source.
    public void Upload(ICommandEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (m_equirectPending && m_equirectTexture.IsValid && m_equirectStaging.IsValid)
        {
            encoder.TransitionTexture(m_equirectTexture, ResourceState.Undefined,
                ResourceState.CopyDst);

            BufferTextureCopyRegion region = new BufferTextureCopyRegion
            {
                BytesPerRow = m_equirectWidth * 4 * sizeof(float),
                RowsPerImage = m_equirectHeight,
                TextureExtent = new Extent3D(m_equirectWidth, m_equirectHeight, 1),
            };

            encoder.CopyBufferToTexture(m_equirectStaging, m_equirectTexture, region);

            encoder.TransitionTexture(m_equirectTexture, ResourceState.CopyDst,
                ResourceState.ShaderRead);
            m_equirectPending = false;
        }

        if (m_cubemapPending && m_sourceCube.IsValid && m_cubemapStaging.IsValid)
        {
            encoder.TransitionTexture(m_sourceCube, ResourceState.Undefined,
                ResourceState.CopyDst);

            ulong faceBytes = (ulong)m_cubemapFaceSize * m_cubemapFaceSize * 4;
            for (uint face = 0; face < 6; face++)
            {
                BufferTextureCopyRegion region = new BufferTextureCopyRegion
                {
                    BufferOffset = faceBytes * face,
                    BytesPerRow = m_cubemapFaceSize * 4,
                    RowsPerImage = m_cubemapFaceSize,
                    TextureArrayLayer = face,
                    TextureExtent = new Extent3D(m_cubemapFaceSize, m_cubemapFaceSize, 1),
                };

                encoder.CopyBufferToTexture(m_cubemapStaging, m_sourceCube, region);
            }

            encoder.TransitionTexture(m_sourceCube, ResourceState.CopyDst,
                ResourceState.ShaderRead);
            m_cubemapPending = false;
        }
    }

    public void Dispose() => Shutdown();

    private ulong ShaderVersion() =>
        m_shaders.Version("ibl_fs") + m_shaders.Version("ibl_procenv")
        + m_shaders.Version("ibl_analytic") + m_shaders.Version("ibl_equirect")
        + m_shaders.Version("ibl_cubemap") + m_shaders.Version("ibl_downsample")
        + m_shaders.Version("ibl_prefilter") + m_shaders.Version("ibl_brdf")
        + m_shaders.Version("ibl_sh");

    /// Equal as far as the fields BAKED INTO the cube go, which is what decides a rebuild. The
    /// sun's angular size is excluded: it only affects the disc the sky pass draws.
    private static bool PrecomputeEqual(SkySnapshot a, SkySnapshot b) =>
        (a.Mode == b.Mode) && (a.Intensity == b.Intensity) && (a.Rotation == b.Rotation)
        && (a.TextureUid == b.TextureUid)
        && (a.Horizon.X == b.Horizon.X) && (a.Horizon.Y == b.Horizon.Y)
        && (a.Horizon.Z == b.Horizon.Z)
        && (a.Zenith.X == b.Zenith.X) && (a.Zenith.Y == b.Zenith.Y)
        && (a.Zenith.Z == b.Zenith.Z)
        && (a.Ground.X == b.Ground.X) && (a.Ground.Y == b.Ground.Y)
        && (a.Ground.Z == b.Ground.Z)
        && (a.SunIntensity == b.SunIntensity) && (a.Turbidity == b.Turbidity);

    private static IblPush MakeSkyPush(IblContext context, int face)
    {
        IblPush push = new IblPush
        {
            FaceIndex = face,
            Mode = (int)context.Sky.Mode,
            SkyIntensity = context.Sky.Intensity,
            SunDirection = context.SunDir,
            SunAngularSize = context.Sky.SunAngularSize,
            Horizon = context.Sky.Horizon,
            SunIntensity = context.Sky.SunIntensity,
            Zenith = context.Sky.Zenith,
            SkyRotation = context.Sky.Rotation,
            Ground = context.Sky.Ground,
            Turbidity = context.Sky.Turbidity,
        };

        return push;
    }

    /// Imports one context's products and, when it is dirty, declares the whole rebuild.
    private unsafe void ProcessContext(IblContext context,
        Diligent.RenderGraph.RenderGraph graph)
    {
        context.PrefilterHandle = graph.ImportTarget("ibl.prefilter", context.PrefilterCube,
            context.PrefilterView, ResourceState.ShaderRead, context.PrefilterState);
        context.PrefilterState = ResourceState.ShaderRead;

        context.ShHandle = graph.ImportBuffer("ibl.sh", context.ShBuffer);

        // The environment is imported every frame too: the sky pass reads it for the visible
        // backdrop.
        context.EnvHandle = graph.ImportTarget("ibl.env", context.EnvCube, context.EnvView,
            ResourceState.ShaderRead, context.EnvState);
        context.EnvState = ResourceState.ShaderRead;

        // The products bake once, when their sky changed, and are read from then on.
        if (!context.Dirty)
        {
            return;
        }

        // The generation tracks PRODUCT IDENTITY, which consumers key their caches on.
        context.Generation = ++m_nextGeneration;
        context.Dirty = false;

        // The source into the environment's six faces. The scene's OWN texture wins over the
        // programmatic one when both are present.
        RGHandle envHandle = context.EnvHandle;
        BindGroupHandle equirectBindGroup = context.ExternalEquirectBindGroup.IsValid
            ? context.ExternalEquirectBindGroup
            : m_equirectBindGroup;
        BindGroupHandle cubemapBindGroup = context.ExternalCubeBindGroup.IsValid
            ? context.ExternalCubeBindGroup
            : m_cubemapBindGroup;

        bool useEquirect = (context.Sky.Mode == SkyMode.HDREquirect) && equirectBindGroup.IsValid;
        bool useCubemap = (context.Sky.Mode == SkyMode.Cubemap) && cubemapBindGroup.IsValid;
        bool useAnalytic = context.Sky.Mode == SkyMode.Analytic;

        RenderPipelineHandle envPipeline = useEquirect ? m_equirectPipeline
            : useCubemap ? m_cubemapPipeline
            : useAnalytic ? m_analyticPipeline
            : m_envPipeline;

        // The gradient and analytic skies have no source at all, so the dummy is bound to
        // satisfy the declared group.
        BindGroupHandle envBindGroup = useEquirect ? equirectBindGroup
            : useCubemap ? cubemapBindGroup
            : m_dummyEnvBindGroup;

        for (uint face = 0; face < 6; face++)
        {
            IblPush push = MakeSkyPush(context, (int)face);
            uint layer = face;
            _ = graph.AddRenderPass("ibl.env.face", builder =>
            {
                _ = builder.SetColorTarget(0, envHandle, LoadOp.Clear, StoreOp.Store,
                    ClearColor.Black, new RGSubresourceRange(0, 1, layer, 1));
                _ = builder.SetViewport(0, 0, EnvResolution, EnvResolution);
                _ = builder.NeverCull();

                _ = builder.SetExecute(encoder =>
                {
                    encoder.SetPipeline(envPipeline);
                    if (envBindGroup.IsValid)
                    {
                        encoder.SetBindGroup(0, envBindGroup);
                    }

                    IblPush constants = push;
                    encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                        (uint)sizeof(IblPush), &constants);
                    encoder.Draw(3, 1, 0, 0);
                });
            });
        }

        DeclareEnvMips(context, graph, envHandle);
        DeclareShProjection(context, graph, envHandle, context.ShHandle);
        DeclarePrefilter(context, graph, envHandle, context.PrefilterHandle);
    }

    private void DeclareShProjection(IblContext context,
        Diligent.RenderGraph.RenderGraph graph, RGHandle envHandle, RGHandle shHandle)
    {
        BindGroupHandle shBindGroup = context.ShBindGroup;
        _ = graph.AddComputePass("ibl.sh", builder =>
        {
            _ = builder.ReadTexture(envHandle);
            _ = builder.WriteStorage(shHandle);

            _ = builder.SetComputeExecute(encoder =>
            {
                if (!shBindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(m_shPipeline);
                encoder.SetBindGroup(0, shBindGroup);
                encoder.Dispatch(1, 1, 1);
            });
        });
    }

    /// Box downsamples the environment's level pyramid, each level from the one before it. A
    /// pass reads ONLY the finer level, through a single level view, and renders the coarser,
    /// so the read and the write never touch the same slice and the graph's own barriers
    /// serialise the chain.
    private unsafe void DeclareEnvMips(IblContext context,
        Diligent.RenderGraph.RenderGraph graph, RGHandle envHandle)
    {
        for (uint mip = 1; mip < EnvMips; mip++)
        {
            uint level = mip;
            uint resolution = EnvResolution >> (int)mip;
            BindGroupHandle sourceBindGroup = context.EnvMipBindGroups[(int)mip - 1];

            for (uint face = 0; face < 6; face++)
            {
                IblPush push = new IblPush
                {
                    FaceIndex = (int)face,
                };

                uint layer = face;
                _ = graph.AddRenderPass("ibl.env.mip", builder =>
                {
                    _ = builder.ReadTexture(envHandle,
                        new RGSubresourceRange(level - 1, 1, 0, 6));
                    _ = builder.SetColorTarget(0, envHandle, LoadOp.Clear, StoreOp.Store,
                        ClearColor.Black, new RGSubresourceRange(level, 1, layer, 1));
                    _ = builder.SetViewport(0, 0, resolution, resolution);
                    _ = builder.NeverCull();

                    _ = builder.SetExecute(encoder =>
                    {
                        encoder.SetPipeline(m_downsamplePipeline);
                        encoder.SetBindGroup(0, sourceBindGroup);

                        IblPush constants = push;
                        encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                            (uint)sizeof(IblPush), &constants);
                        encoder.Draw(3, 1, 0, 0);
                    });
                });
            }
        }
    }

    private unsafe void DeclarePrefilter(IblContext context,
        Diligent.RenderGraph.RenderGraph graph, RGHandle envHandle, RGHandle prefilterHandle)
    {
        BindGroupHandle envBindGroup = context.EnvBindGroup;

        for (uint mip = 0; mip < PrefilterMips; mip++)
        {
            uint level = mip;
            uint resolution = System.Math.Max(context.PrefilterResolution >> (int)mip, 1u);
            float roughness = (PrefilterMips > 1)
                ? mip / (float)(PrefilterMips - 1)
                : 0.0f;

            for (uint face = 0; face < 6; face++)
            {
                IblPush push = new IblPush
                {
                    FaceIndex = (int)face,
                    Roughness = roughness,
                };

                uint layer = face;
                _ = graph.AddRenderPass("ibl.prefilter", builder =>
                {
                    _ = builder.ReadTexture(envHandle);
                    _ = builder.SetColorTarget(0, prefilterHandle, LoadOp.Clear, StoreOp.Store,
                        ClearColor.Black, new RGSubresourceRange(level, 1, layer, 1));
                    _ = builder.SetViewport(0, 0, resolution, resolution);
                    _ = builder.NeverCull();

                    _ = builder.SetExecute(encoder =>
                    {
                        encoder.SetPipeline(m_prefilterPipeline);
                        encoder.SetBindGroup(0, envBindGroup);

                        IblPush constants = push;
                        encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                            (uint)sizeof(IblPush), &constants);
                        encoder.Draw(3, 1, 0, 0);
                    });
                });
            }
        }
    }

    private void DeclareBrdf(Diligent.RenderGraph.RenderGraph graph, RGHandle brdfHandle)
    {
        _ = graph.AddRenderPass("ibl.brdf", builder =>
        {
            _ = builder.SetColorTarget(0, brdfHandle, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.SetViewport(0, 0, BrdfResolution, BrdfResolution);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                encoder.SetPipeline(m_brdfPipeline);
                encoder.Draw(3, 1, 0, 0);
            });
        });
    }

    private BindGroupHandle MakeSourceBindGroup(BindGroupLayoutHandle layout,
        TextureViewHandle view, SamplerHandle sampler)
    {
        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(view),
            BindGroupEntry.SamplerEntry(sampler),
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

    private bool CreateSharedResources()
    {
        TextureDesc brdfDesc = new TextureDesc
        {
            Format = BrdfFormat,
            Width = BrdfResolution,
            Height = BrdfResolution,
            Usage = TextureUsage.RenderTarget | TextureUsage.Sampled,
            Label = "ibl.brdf",
        };

        if (!m_device.CreateTexture(brdfDesc).TryGetValue(out m_brdfLut))
        {
            return false;
        }

        TextureViewDesc brdfViewDesc = new TextureViewDesc
        {
            Format = BrdfFormat,
            Dimension = TextureViewDimension.Texture2D,
        };

        if (!m_device.CreateTextureView(m_brdfLut, brdfViewDesc).TryGetValue(out m_brdfView))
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
            Label = "ibl.sampler",
        };

        return m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler);
    }

    private bool CreateContextResources(IblContext context)
    {
        // The environment cube and its levels: the first holds the full resolution radiance,
        // and the rest are box downsampled so the prefilter can sample a pre averaged level
        // according to its density, which is what keeps the fireflies out.
        TextureDesc envDesc = new TextureDesc
        {
            Format = CubeFormat,
            Width = EnvResolution,
            Height = EnvResolution,
            ArrayLayerCount = 6,
            MipLevelCount = EnvMips,
            Usage = TextureUsage.RenderTarget | TextureUsage.Sampled,
            Label = "ibl.env",
        };

        if (!m_device.CreateTexture(envDesc).TryGetValue(out context.EnvCube))
        {
            return false;
        }

        TextureViewDesc envViewDesc = new TextureViewDesc
        {
            Format = CubeFormat,
            Dimension = TextureViewDimension.TextureCube,
            ArrayLayerCount = 6,
            MipLevelCount = EnvMips,
        };

        if (!m_device.CreateTextureView(context.EnvCube, envViewDesc)
            .TryGetValue(out context.EnvView))
        {
            return false;
        }

        for (int mip = 0; mip < EnvMips; mip++)
        {
            TextureViewDesc mipViewDesc = new TextureViewDesc
            {
                Format = CubeFormat,
                Dimension = TextureViewDimension.TextureCube,
                BaseMipLevel = (uint)mip,
                MipLevelCount = 1,
                ArrayLayerCount = 6,
            };

            if (!m_device.CreateTextureView(context.EnvCube, mipViewDesc)
                .TryGetValue(out context.EnvMipViews[mip]))
            {
                return false;
            }
        }

        if (!CreatePrefilter(context))
        {
            return false;
        }

        // The coefficients: written by the compute, read by the forward.
        BufferDesc shDesc = new BufferDesc
        {
            Size = ShBytes,
            Usage = BufferUsage.Storage,
            Memory = MemoryLocation.GpuOnly,
            Label = "ibl.sh",
        };

        if (!m_device.CreateBuffer(shDesc).TryGetValue(out context.ShBuffer))
        {
            return false;
        }

        // The whole chain, which the prefilter samples, and then each level as a source.
        context.EnvBindGroup = MakeSourceBindGroup(m_envLayout, context.EnvView, m_sampler);
        if (!context.EnvBindGroup.IsValid)
        {
            return false;
        }

        for (int mip = 0; mip < EnvMips; mip++)
        {
            context.EnvMipBindGroups[mip] = MakeSourceBindGroup(m_envLayout,
                context.EnvMipViews[mip], m_sampler);
            if (!context.EnvMipBindGroups[mip].IsValid)
            {
                return false;
            }
        }

        BindGroupEntry[] shEntries =
        [
            BindGroupEntry.TextureEntry(context.EnvView),
            BindGroupEntry.SamplerEntry(m_sampler),
            BindGroupEntry.BufferEntry(context.ShBuffer, 0, ShBytes),
        ];

        BindGroupDesc shBindGroupDesc = new BindGroupDesc
        {
            Layout = m_shLayout,
            Entries = shEntries,
        };

        if (!m_device.CreateBindGroup(shBindGroupDesc).TryGetValue(out context.ShBindGroup))
        {
            return false;
        }

        // Build the products on the first prepare.
        context.Dirty = true;
        return true;
    }

    /// The context's prefiltered cube and its view, at the current resolution.
    private bool CreatePrefilter(IblContext context)
    {
        TextureDesc prefilterDesc = new TextureDesc
        {
            Format = CubeFormat,
            Width = m_prefilterResolution,
            Height = m_prefilterResolution,
            ArrayLayerCount = 6,
            MipLevelCount = PrefilterMips,
            Usage = TextureUsage.RenderTarget | TextureUsage.Sampled,
            Label = "ibl.prefilter",
        };

        if (!m_device.CreateTexture(prefilterDesc).TryGetValue(out context.PrefilterCube))
        {
            return false;
        }

        TextureViewDesc prefilterViewDesc = new TextureViewDesc
        {
            Format = CubeFormat,
            Dimension = TextureViewDimension.TextureCube,
            ArrayLayerCount = 6,
            MipLevelCount = PrefilterMips,
        };

        if (!m_device.CreateTextureView(context.PrefilterCube, prefilterViewDesc)
            .TryGetValue(out context.PrefilterView))
        {
            return false;
        }

        context.PrefilterResolution = m_prefilterResolution;
        context.PrefilterState = ResourceState.Undefined;
        return true;
    }

    /// A frame in flight may still sample the cube being replaced: the device keeps it until it
    /// is done.
    private void ReleasePrefilter(IblContext context)
    {
        if (context.PrefilterView.IsValid)
        {
            m_device.DestroyTextureView(ref context.PrefilterView);
        }

        if (context.PrefilterCube.IsValid)
        {
            m_device.DestroyTexture(ref context.PrefilterCube);
        }
    }

    private void DestroyExternalBindGroups(IblContext context)
    {
        if (context.ExternalEquirectBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref context.ExternalEquirectBindGroup);
        }

        if (context.ExternalCubeBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref context.ExternalCubeBindGroup);
        }
    }

    private void DestroyContext(IblContext context)
    {
        DestroyExternalBindGroups(context);

        if (context.ShBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref context.ShBindGroup);
        }

        if (context.EnvBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref context.EnvBindGroup);
        }

        for (int mip = 0; mip < EnvMips; mip++)
        {
            if (context.EnvMipBindGroups[mip].IsValid)
            {
                m_device.DestroyBindGroup(ref context.EnvMipBindGroups[mip]);
            }
        }

        if (context.ShBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref context.ShBuffer);
        }

        if (context.PrefilterView.IsValid)
        {
            m_device.DestroyTextureView(ref context.PrefilterView);
        }

        if (context.PrefilterCube.IsValid)
        {
            m_device.DestroyTexture(ref context.PrefilterCube);
        }

        for (int mip = 0; mip < EnvMips; mip++)
        {
            if (context.EnvMipViews[mip].IsValid)
            {
                m_device.DestroyTextureView(ref context.EnvMipViews[mip]);
            }
        }

        if (context.EnvView.IsValid)
        {
            m_device.DestroyTextureView(ref context.EnvView);
        }

        if (context.EnvCube.IsValid)
        {
            m_device.DestroyTexture(ref context.EnvCube);
        }
    }

    private bool CreatePipelines()
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("ibl_fs", Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        if (!vertex.IsValid)
        {
            return false;
        }

        TextureDesc dummyDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = 1,
            Height = 1,
            ArrayLayerCount = 6,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "ibl.dummy_env",
        };

        if (!m_device.CreateTexture(dummyDesc).TryGetValue(out m_dummyEnvCube))
        {
            return false;
        }

        TextureViewDesc dummyViewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Dimension = TextureViewDimension.TextureCube,
            ArrayLayerCount = 6,
        };

        if (!m_device.CreateTextureView(m_dummyEnvCube, dummyViewDesc)
            .TryGetValue(out m_dummyEnvView))
        {
            return false;
        }

        // The environment sample layout, which the prefilter and the downsample share.
        BindGroupLayoutEntry[] envEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment,
                TextureViewDimension.TextureCube),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc envLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = envEntries,
        };

        if (!m_device.CreateBindGroupLayout(envLayoutDesc).TryGetValue(out m_envLayout))
        {
            return false;
        }

        m_dummyEnvBindGroup = MakeSourceBindGroup(m_envLayout, m_dummyEnvView, m_sampler);
        if (!m_dummyEnvBindGroup.IsValid)
        {
            return false;
        }

        // The gradient sky has no source, but its layout still declares the group, so its push
        // constants land in the same place as every other stage's.
        m_envOnlyLayout = MakePipelineLayout(m_envLayout);
        if (!m_envOnlyLayout.IsValid)
        {
            return false;
        }

        m_prefilterLayout = MakePipelineLayout(m_envLayout);
        if (!m_prefilterLayout.IsValid)
        {
            return false;
        }

        // The lookup table takes no inputs at all.
        PipelineLayoutDesc brdfLayoutDesc = new PipelineLayoutDesc();
        if (!m_device.CreatePipelineLayout(brdfLayoutDesc)
            .TryGetValue(out m_brdfPipelineLayout))
        {
            return false;
        }

        m_envPipeline = MakeFullscreenPipeline(vertex, "ibl_procenv", m_envOnlyLayout,
            CubeFormat);
        m_analyticPipeline = MakeFullscreenPipeline(vertex, "ibl_analytic", m_envOnlyLayout,
            CubeFormat);
        m_downsamplePipeline = MakeFullscreenPipeline(vertex, "ibl_downsample",
            m_prefilterLayout, CubeFormat);
        m_prefilterPipeline = MakeFullscreenPipeline(vertex, "ibl_prefilter", m_prefilterLayout,
            CubeFormat);
        m_brdfPipeline = MakeFullscreenPipeline(vertex, "ibl_brdf", m_brdfPipelineLayout,
            BrdfFormat);

        if (!m_envPipeline.IsValid || !m_analyticPipeline.IsValid || !m_downsamplePipeline.IsValid
            || !m_prefilterPipeline.IsValid || !m_brdfPipeline.IsValid)
        {
            return false;
        }

        // The projection is a compute, its groups being per context.
        ShaderModuleHandle compute = m_shaders.GetVariant("ibl_sh", Shaders.ShaderStage.Compute,
            ShaderFlags.None);
        if (!compute.IsValid)
        {
            return false;
        }

        BindGroupLayoutEntry[] shEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Compute,
                TextureViewDimension.TextureCube),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Compute),
            BindGroupLayoutEntry.StorageBuffer(0, RHI.ShaderStage.Compute, false, 16),
        ];

        BindGroupLayoutDesc shLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = shEntries,
        };

        if (!m_device.CreateBindGroupLayout(shLayoutDesc).TryGetValue(out m_shLayout))
        {
            return false;
        }

        BindGroupLayoutHandle[] shLayouts = [m_shLayout];
        PipelineLayoutDesc shPipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = shLayouts,
        };

        if (!m_device.CreatePipelineLayout(shPipelineLayoutDesc)
            .TryGetValue(out m_shPipelineLayout))
        {
            return false;
        }

        ComputePipelineDesc computeDesc = new ComputePipelineDesc
        {
            Layout = m_shPipelineLayout,
            Compute = new ProgrammableStage(compute, RHI.ShaderStage.Compute),
            Label = "ibl.sh",
        };

        if (!m_device.CreateComputePipeline(computeDesc).TryGetValue(out m_shPipeline))
        {
            return false;
        }

        m_ready = true;
        return true;
    }

    /// Rebuilds every pipeline against the reloaded shaders. The layouts survive. False when a
    /// shader no longer compiles.
    private bool RebuildPipelinesForReload()
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("ibl_fs", Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle compute = m_shaders.GetVariant("ibl_sh", Shaders.ShaderStage.Compute,
            ShaderFlags.None);
        if (!vertex.IsValid || !compute.IsValid)
        {
            return false;
        }

        if (m_envPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_envPipeline);
        }

        if (m_analyticPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_analyticPipeline);
        }

        if (m_downsamplePipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_downsamplePipeline);
        }

        if (m_prefilterPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_prefilterPipeline);
        }

        if (m_brdfPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_brdfPipeline);
        }

        if (m_equirectPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_equirectPipeline);
        }

        if (m_cubemapPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_cubemapPipeline);
        }

        if (m_shPipeline.IsValid)
        {
            m_device.DestroyComputePipeline(ref m_shPipeline);
        }

        m_envPipeline = MakeFullscreenPipeline(vertex, "ibl_procenv", m_envOnlyLayout,
            CubeFormat);
        m_analyticPipeline = MakeFullscreenPipeline(vertex, "ibl_analytic", m_envOnlyLayout,
            CubeFormat);
        m_downsamplePipeline = MakeFullscreenPipeline(vertex, "ibl_downsample",
            m_prefilterLayout, CubeFormat);
        m_prefilterPipeline = MakeFullscreenPipeline(vertex, "ibl_prefilter", m_prefilterLayout,
            CubeFormat);
        m_brdfPipeline = MakeFullscreenPipeline(vertex, "ibl_brdf", m_brdfPipelineLayout,
            BrdfFormat);

        ComputePipelineDesc computeDesc = new ComputePipelineDesc
        {
            Layout = m_shPipelineLayout,
            Compute = new ProgrammableStage(compute, RHI.ShaderStage.Compute),
            Label = "ibl.sh",
        };

        if (m_device.CreateComputePipeline(computeDesc)
            .TryGetValue(out ComputePipelineHandle shPipeline))
        {
            m_shPipeline = shPipeline;
        }

        // The image and cubemap pipelines rebuild lazily on their next use.
        return m_envPipeline.IsValid && m_analyticPipeline.IsValid
            && m_downsamplePipeline.IsValid && m_prefilterPipeline.IsValid
            && m_brdfPipeline.IsValid && m_shPipeline.IsValid;
    }

    private unsafe PipelineLayoutHandle MakePipelineLayout(BindGroupLayoutHandle bindGroupLayout)
    {
        BindGroupLayoutHandle[] layouts = [bindGroupLayout];
        PushConstantRange[] pushRanges =
        [
            new PushConstantRange
            {
                Stages = RHI.ShaderStage.Fragment,
                Offset = 0,
                Size = (uint)sizeof(IblPush),
            },
        ];

        PipelineLayoutDesc desc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
            PushConstantRanges = pushRanges,
        };

        if (!m_device.CreatePipelineLayout(desc).TryGetValue(out PipelineLayoutHandle layout))
        {
            return PipelineLayoutHandle.Invalid;
        }

        return layout;
    }

    private RenderPipelineHandle MakeFullscreenPipeline(ShaderModuleHandle vertex,
        string fragmentName, PipelineLayoutHandle layout, TextureFormat format)
    {
        ShaderModuleHandle fragment = m_shaders.GetVariant(fragmentName,
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = format,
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
            Label = fragmentName,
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

    /// The image source's pipeline is built the first time one is set, most scenes being
    /// procedural.
    private bool EnsureEquirectPipeline()
    {
        if (m_equirectPipeline.IsValid)
        {
            return true;
        }

        ShaderModuleHandle vertex = m_shaders.GetVariant("ibl_fs", Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        if (!vertex.IsValid)
        {
            return false;
        }

        // The layouts survive a shader reload.
        if (!m_equirectLayout.IsValid)
        {
            BindGroupLayoutEntry[] entries =
            [
                BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment,
                    TextureViewDimension.Texture2D),
                BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
            ];

            BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
            {
                Entries = entries,
            };

            if (!m_device.CreateBindGroupLayout(layoutDesc).TryGetValue(out m_equirectLayout))
            {
                return false;
            }

            m_equirectPipelineLayout = MakePipelineLayout(m_equirectLayout);
            if (!m_equirectPipelineLayout.IsValid)
            {
                return false;
            }
        }

        m_equirectPipeline = MakeFullscreenPipeline(vertex, "ibl_equirect",
            m_equirectPipelineLayout, CubeFormat);
        if (!m_equirectPipeline.IsValid)
        {
            return false;
        }

        if (!m_equirectSampler.IsValid)
        {
            SamplerDesc samplerDesc = new SamplerDesc
            {
                MinFilter = FilterMode.Linear,
                MagFilter = FilterMode.Linear,
                MipmapFilter = MipmapFilterMode.Linear,

                // Wrapping horizontally, since the image meets itself behind the camera.
                AddressU = AddressMode.Repeat,
                AddressV = AddressMode.ClampToEdge,
                AddressW = AddressMode.ClampToEdge,
                Label = "ibl.equirectSampler",
            };

            if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_equirectSampler))
            {
                return false;
            }
        }

        return true;
    }

    /// The cubemap source reuses the prefilter's layout, both sampling a cube through a push.
    private bool EnsureCubemapPipeline()
    {
        if (m_cubemapPipeline.IsValid)
        {
            return true;
        }

        if (!m_prefilterLayout.IsValid || !m_envLayout.IsValid)
        {
            return false;
        }

        ShaderModuleHandle vertex = m_shaders.GetVariant("ibl_fs", Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        if (!vertex.IsValid)
        {
            return false;
        }

        m_cubemapPipeline = MakeFullscreenPipeline(vertex, "ibl_cubemap", m_prefilterLayout,
            CubeFormat);
        return m_cubemapPipeline.IsValid;
    }

    private void DestroyCubemap()
    {
        if (m_cubemapBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_cubemapBindGroup);
        }

        if (m_cubemapStaging.IsValid)
        {
            m_device.DestroyBuffer(ref m_cubemapStaging);
        }

        if (m_sourceCubeView.IsValid)
        {
            m_device.DestroyTextureView(ref m_sourceCubeView);
        }

        if (m_sourceCube.IsValid)
        {
            m_device.DestroyTexture(ref m_sourceCube);
        }

        m_cubemapPending = false;
    }

    /// Frees the image source itself. The pipeline, layout and sampler persist, being built
    /// lazily once.
    private void DestroyEquirect()
    {
        if (m_equirectBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_equirectBindGroup);
        }

        if (m_equirectStaging.IsValid)
        {
            m_device.DestroyBuffer(ref m_equirectStaging);
        }

        if (m_equirectView.IsValid)
        {
            m_device.DestroyTextureView(ref m_equirectView);
        }

        if (m_equirectTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_equirectTexture);
        }

        m_equirectPending = false;
    }

    private void Shutdown()
    {
        foreach (IblContext context in m_contexts)
        {
            DestroyContext(context);
        }

        m_contexts.Clear();

        DestroyCubemap();
        if (m_cubemapPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_cubemapPipeline);
        }

        DestroyEquirect();
        if (m_equirectPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_equirectPipeline);
        }

        if (m_equirectPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_equirectPipelineLayout);
        }

        if (m_equirectLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_equirectLayout);
        }

        if (m_equirectSampler.IsValid)
        {
            m_device.DestroySampler(ref m_equirectSampler);
        }

        if (m_shPipeline.IsValid)
        {
            m_device.DestroyComputePipeline(ref m_shPipeline);
        }

        if (m_dummyEnvBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_dummyEnvBindGroup);
        }

        if (m_dummyEnvView.IsValid)
        {
            m_device.DestroyTextureView(ref m_dummyEnvView);
        }

        if (m_dummyEnvCube.IsValid)
        {
            m_device.DestroyTexture(ref m_dummyEnvCube);
        }

        if (m_envPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_envPipeline);
        }

        if (m_analyticPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_analyticPipeline);
        }

        if (m_downsamplePipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_downsamplePipeline);
        }

        if (m_prefilterPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_prefilterPipeline);
        }

        if (m_brdfPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_brdfPipeline);
        }

        if (m_shPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_shPipelineLayout);
        }

        if (m_envOnlyLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_envOnlyLayout);
        }

        if (m_prefilterLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_prefilterLayout);
        }

        if (m_brdfPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_brdfPipelineLayout);
        }

        if (m_shLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_shLayout);
        }

        if (m_envLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_envLayout);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
        }

        if (m_brdfView.IsValid)
        {
            m_device.DestroyTextureView(ref m_brdfView);
        }

        if (m_brdfLut.IsValid)
        {
            m_device.DestroyTexture(ref m_brdfLut);
        }
    }
}
