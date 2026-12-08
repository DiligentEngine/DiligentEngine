using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// The shadow maps: the directional cascades, and the atlas the local lights share.
///
/// The textures are created LAZILY, on the first shadowed frame, so a scene with no shadow
/// casters pays nothing for them.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources. The per slot arrays are
/// [InlineArray] structs, as the Beef's fixed arrays were.
public sealed class ShadowSystem : IDisposable
{
    /// The local light atlas: spot and point shadows pack into TWO LAYERS, while the cascades
    /// keep an array of their own. The first layer is redrawn every frame; the second holds
    /// the static casters, rendered only when that set changes and then cached. 4 x 4 tiles a
    /// layer, whatever the tile's size.
    public const uint AtlasTilesPerRow = 4;
    public const uint AtlasLayers = 2;
    public const uint AtlasLayerRealtime = 0;
    public const uint AtlasLayerStatic = 1;

    /// Cascades for this many views fit in the array before it has to grow.
    public const uint MaxShadowViews = 4;

    private const TextureFormat ShadowFormat = TextureFormat.Depth32Float;
    private const int MaxFramesInFlight = 8;

    private readonly IDevice m_device;
    private readonly uint m_framesInFlight = 2;

    /// BORROWED. The atlas tile clear's shaders; null means the static layer clears whole.
    private ShaderSystem? m_shaders;

    private PipelineLayoutHandle m_tileClearLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_tileClearPipeline = RenderPipelineHandle.Invalid;

    /// The shader version the tile clear was built (or failed) at.
    private ulong m_tileClearVersion = ulong.MaxValue;

    /// Bumped on every texture recreation, which is what a bind group cache over the sample
    /// view keys on: a reused address would otherwise alias a destroyed texture.
    private ulong m_generation;

    /// Each cascade's square resolution and the atlas's tile (SetResolutions).
    private uint m_resolution = 1024;
    private uint m_atlasTile = 512;

    /// Bumped whenever an atlas is (re)made: its static layer starts empty.
    private ulong m_atlasGeneration;

    private TextureArray m_textures;
    private ViewArray m_attachViews;
    private ViewArray m_sampleViews;
    private StateArray m_states;
    private CountArray m_layerCounts;

    /// The cascade resolution each slot was made at.
    private CountArray m_slotResolutions;

    private TextureArray m_atlasTextures;
    private ViewArray m_atlasAttachViews;
    private ViewArray m_atlasSampleViews;
    private StateArray m_atlasStates;

    /// The tile size each slot's atlas was made at.
    private CountArray m_atlasSlotTiles;

    public ShadowSystem(IDevice device, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_framesInFlight = System.Math.Max(framesInFlight, 1u);
    }

    /// STATIC where the Beef had them on the instance: none reads a field, and an instance
    /// member that could be static is a build error here.
    public static TextureFormat Format => ShadowFormat;

    public uint Resolution => m_resolution;

    public uint FramesInFlight => m_framesInFlight;

    public static uint CascadeCount => ShadowCascades.Count;

    public ulong Generation => m_generation;

    public uint AtlasResolution => m_atlasTile * AtlasTilesPerRow;

    public uint AtlasTileResolution => m_atlasTile;

    /// Tiles per LAYER.
    public static uint AtlasTileCapacity => AtlasTilesPerRow * AtlasTilesPerRow;

    /// Bumped whenever an atlas is (re)made: its static layer starts empty, so the cached
    /// static tiles must redraw.
    public ulong AtlasGeneration => m_atlasGeneration;

    /// The shaders the atlas tile clear builds from. Without them, or when the clear does not
    /// build, the static atlas layer clears whole and every static tile redraws when one is
    /// dirty.
    public void SetShaderSystem(ShaderSystem? shaders) => m_shaders = shaders;

    /// A depth only pipeline writing the far depth wherever it draws: a fullscreen triangle,
    /// compare Always, three vertices, no bindings. Drawn inside a tile's viewport and scissor
    /// it clears that tile, in a pass that loads the rest of the layer, which a partial clear of
    /// an attachment cannot do on the web. Built on first use and again when its shader reloads;
    /// a failed build is not retried until then. Invalid without a shader system or a build.
    public RenderPipelineHandle TileClearPipeline()
    {
        if (m_shaders == null)
        {
            return RenderPipelineHandle.Invalid;
        }

        ulong version = m_shaders.Version("shadow_tile_clear");
        if (version == m_tileClearVersion)
        {
            return m_tileClearPipeline;
        }

        // A reload: the device is idle then, as for every engine pass's pipeline rebuild.
        if (m_tileClearPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_tileClearPipeline);
        }

        m_tileClearVersion = version;

        if (!m_tileClearLayout.IsValid
            && !m_device.CreatePipelineLayout(new PipelineLayoutDesc())
                .TryGetValue(out m_tileClearLayout))
        {
            return RenderPipelineHandle.Invalid;
        }

        ShaderModuleHandle vertex = m_shaders.GetVariant("shadow_tile_clear",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        if (!vertex.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        DepthStencilState depthStencil = new DepthStencilState
        {
            Format = ShadowFormat,

            // A backend writes depth only with the test on.
            DepthTestEnabled = true,
            DepthWriteEnabled = true,
            DepthCompare = CompareFunction.Always,
        };

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_tileClearLayout,
            DepthStencil = depthStencil,
            Label = "shadow.tile-clear",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;
        if (m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            m_tileClearPipeline = pipeline;
        }

        return m_tileClearPipeline;
    }

    /// Nothing to do up front: the textures appear on first use, and the comparison sampler
    /// that reads them belongs to whoever owns the set they are bound in.
    public static Result Initialize() => Result.Ok;

    /// The sizes the shadow textures take from now on (a quality level's shadows tier): each
    /// cascade's square resolution, and the local light atlas's tile. A frame slot whose
    /// textures are another size remakes them when it next prepares, destroying the old (the
    /// device keeps them while frames in flight sample them); the cached static atlas tiles
    /// redraw (AtlasGeneration).
    public void SetResolutions(uint cascade, uint atlasTile)
    {
        m_resolution = System.Math.Clamp(cascade, 256u, 4096u);
        m_atlasTile = System.Math.Clamp(atlasTile, 128u, 1024u);
    }

    /// Makes sure this frame's cascade array has layers for every view, and answers the view
    /// the forward pass samples. Invalid when it could not be made.
    public TextureViewHandle PrepareFrame(uint frameIndex, uint viewCount)
    {
        int slot = (int)(frameIndex % m_framesInFlight);
        uint layers = System.Math.Max(viewCount, 1u) * ShadowCascades.Count;

        if (!EnsureTexture(slot, layers))
        {
            return TextureViewHandle.Invalid;
        }

        return m_sampleViews[slot];
    }

    public TextureViewHandle SampleView(uint frameIndex) =>
        m_sampleViews[(int)(frameIndex % m_framesInFlight)];

    /// Imports this frame's cascade array into the graph: the depth pass writes it, and it
    /// then barriers to a readable state for the forward sample.
    public RGHandle ImportTarget(Diligent.RenderGraph.RenderGraph graph, uint frameIndex)
    {
        ArgumentNullException.ThrowIfNull(graph);

        int slot = (int)(frameIndex % m_framesInFlight);
        if (!m_textures[slot].IsValid)
        {
            return RGHandle.Invalid;
        }

        RGHandle handle = graph.ImportTarget("shadow.cascades", m_textures[slot],
            m_attachViews[slot], ResourceState.DepthStencilRead, m_states[slot]);
        m_states[slot] = ResourceState.DepthStencilRead;
        return handle;
    }

    /// Makes sure this frame's local atlas exists at the current tile size: built once per
    /// slot, and again only when the tile size changes.
    public TextureViewHandle PrepareAtlas(uint frameIndex)
    {
        int slot = (int)(frameIndex % m_framesInFlight);
        if (!EnsureAtlas(slot))
        {
            return TextureViewHandle.Invalid;
        }

        return m_atlasSampleViews[slot];
    }

    public RGHandle ImportAtlas(Diligent.RenderGraph.RenderGraph graph, uint frameIndex)
    {
        ArgumentNullException.ThrowIfNull(graph);

        int slot = (int)(frameIndex % m_framesInFlight);
        if (!m_atlasTextures[slot].IsValid)
        {
            return RGHandle.Invalid;
        }

        RGHandle handle = graph.ImportTarget("shadow.atlas", m_atlasTextures[slot],
            m_atlasAttachViews[slot], ResourceState.DepthStencilRead, m_atlasStates[slot]);
        m_atlasStates[slot] = ResourceState.DepthStencilRead;
        return handle;
    }

    public void Dispose() => Shutdown();

    /// The cascade array for one frame slot, one layer per view cascade.
    ///
    /// Recreated when the layer count GROWS, which is a frame rendering more views than the
    /// last one did, or the resolution changes. The per layer attachment views are derived by
    /// the graph at pass time.
    private bool EnsureTexture(int slot, uint layerCount)
    {
        if (m_textures[slot].IsValid && (m_layerCounts[slot] >= layerCount)
            && (m_slotResolutions[slot] == m_resolution))
        {
            return true;
        }

        RetireTexture(ref m_textures[slot], ref m_attachViews[slot], ref m_sampleViews[slot]);

        TextureDesc desc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = ShadowFormat,
            Width = m_resolution,
            Height = m_resolution,
            Depth = 1,
            ArrayLayerCount = layerCount,
            Usage = TextureUsage.DepthStencil | TextureUsage.Sampled,
            Label = "shadow.cascades",
        };

        if (!m_device.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return false;
        }

        TextureViewDesc attachDesc = new TextureViewDesc
        {
            Dimension = TextureViewDimension.Texture2DArray,
            Format = ShadowFormat,
            ArrayLayerCount = layerCount,
            Label = "shadow.cascades.attach",
        };

        TextureViewDesc sampleDesc = attachDesc;
        sampleDesc.Aspect = TextureAspect.DepthOnly;
        sampleDesc.Label = "shadow.cascades.sample";

        if (!m_device.CreateTextureView(texture, attachDesc)
            .TryGetValue(out TextureViewHandle attachView))
        {
            m_device.DestroyTexture(ref texture);
            return false;
        }

        if (!m_device.CreateTextureView(texture, sampleDesc)
            .TryGetValue(out TextureViewHandle sampleView))
        {
            m_device.DestroyTextureView(ref attachView);
            m_device.DestroyTexture(ref texture);
            return false;
        }

        m_textures[slot] = texture;
        m_attachViews[slot] = attachView;
        m_sampleViews[slot] = sampleView;
        m_layerCounts[slot] = layerCount;
        m_slotResolutions[slot] = m_resolution;
        m_states[slot] = ResourceState.Undefined;
        m_generation++;
        return true;
    }

    private bool EnsureAtlas(int slot)
    {
        if (m_atlasTextures[slot].IsValid && (m_atlasSlotTiles[slot] == m_atlasTile))
        {
            return true;
        }

        RetireTexture(ref m_atlasTextures[slot], ref m_atlasAttachViews[slot],
            ref m_atlasSampleViews[slot]);

        TextureDesc desc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = ShadowFormat,
            Width = AtlasResolution,
            Height = AtlasResolution,
            Depth = 1,
            ArrayLayerCount = AtlasLayers,
            Usage = TextureUsage.DepthStencil | TextureUsage.Sampled,
            Label = "shadow.atlas",
        };

        if (!m_device.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return false;
        }

        TextureViewDesc attachDesc = new TextureViewDesc
        {
            Dimension = TextureViewDimension.Texture2DArray,
            Format = ShadowFormat,
            ArrayLayerCount = AtlasLayers,
            Label = "shadow.atlas.attach",
        };

        TextureViewDesc sampleDesc = attachDesc;
        sampleDesc.Aspect = TextureAspect.DepthOnly;
        sampleDesc.Label = "shadow.atlas.sample";

        if (!m_device.CreateTextureView(texture, attachDesc)
            .TryGetValue(out TextureViewHandle attachView))
        {
            m_device.DestroyTexture(ref texture);
            return false;
        }

        if (!m_device.CreateTextureView(texture, sampleDesc)
            .TryGetValue(out TextureViewHandle sampleView))
        {
            m_device.DestroyTextureView(ref attachView);
            m_device.DestroyTexture(ref texture);
            return false;
        }

        m_atlasTextures[slot] = texture;
        m_atlasAttachViews[slot] = attachView;
        m_atlasSampleViews[slot] = sampleView;
        m_atlasSlotTiles[slot] = m_atlasTile;
        m_atlasGeneration++;
        m_atlasStates[slot] = ResourceState.Undefined;
        m_generation++;
        return true;
    }

    /// A frame in flight may still be sampling what is being replaced: the device keeps it
    /// until it is done.
    private void RetireTexture(ref TextureHandle texture, ref TextureViewHandle attachView,
        ref TextureViewHandle sampleView)
    {
        if (!texture.IsValid)
        {
            return;
        }

        if (sampleView.IsValid)
        {
            m_device.DestroyTextureView(ref sampleView);
        }

        if (attachView.IsValid)
        {
            m_device.DestroyTextureView(ref attachView);
        }

        m_device.DestroyTexture(ref texture);
    }

    private void Shutdown()
    {
        if (m_tileClearPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_tileClearPipeline);
        }

        if (m_tileClearLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_tileClearLayout);
        }

        for (int slot = 0; slot < MaxFramesInFlight; slot++)
        {
            if (m_sampleViews[slot].IsValid)
            {
                m_device.DestroyTextureView(ref m_sampleViews[slot]);
            }

            if (m_attachViews[slot].IsValid)
            {
                m_device.DestroyTextureView(ref m_attachViews[slot]);
            }

            if (m_textures[slot].IsValid)
            {
                m_device.DestroyTexture(ref m_textures[slot]);
            }

            if (m_atlasSampleViews[slot].IsValid)
            {
                m_device.DestroyTextureView(ref m_atlasSampleViews[slot]);
            }

            if (m_atlasAttachViews[slot].IsValid)
            {
                m_device.DestroyTextureView(ref m_atlasAttachViews[slot]);
            }

            if (m_atlasTextures[slot].IsValid)
            {
                m_device.DestroyTexture(ref m_atlasTextures[slot]);
            }
        }
    }

    [InlineArray(MaxFramesInFlight)]
    private struct TextureArray
    {
        private TextureHandle m_element;
    }

    [InlineArray(MaxFramesInFlight)]
    private struct ViewArray
    {
        private TextureViewHandle m_element;
    }

    [InlineArray(MaxFramesInFlight)]
    private struct StateArray
    {
        private ResourceState m_element;
    }

    [InlineArray(MaxFramesInFlight)]
    private struct CountArray
    {
        private uint m_element;
    }
}
