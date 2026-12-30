using System;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RenderGraph;

/// One resource the graph manages: what it is, what backs it, and what is known about its state.
///
/// These are public and settable because this is the graph's own bookkeeping rather than an
/// encapsulated object: the compile pass rewrites most of it every frame.
public sealed class RenderGraphResource
{
    public RenderGraphResource(string name, RGResourceType type, RGResourceLifetime lifetime)
    {
        Name = name;
        ResourceType = type;
        Lifetime = lifetime;
    }

    /// Makes this record a new resource, as a fresh one would be: the graph keeps the records of
    /// the resources it lets go at a reset and uses them for the next frame's.
    internal void Begin(string name, RGResourceType type, RGResourceLifetime lifetime)
    {
        Name = name;
        ResourceType = type;
        Lifetime = lifetime;
        Handle = RGHandle.Invalid;
        ResetTracking();
        TextureDesc = new RGTextureDesc();
        Texture = TextureHandle.Invalid;
        TextureView = TextureViewHandle.Invalid;
        DepthOnlyView = TextureViewHandle.Invalid;
        AlternateView = TextureViewHandle.Invalid;
        TextureGeneration = 0;
        TextureMipCount = 1;
        TextureLayerCount = 1;
        BufferDesc = new RGBufferDesc();
        Buffer = BufferHandle.Invalid;
        LastKnownState = ResourceState.Undefined;
        FinalState = null;
        ReadableAfterWrite = false;
        PersistentData = null;
    }

    // ---- identity ----

    public string Name { get; set; }

    public RGResourceType ResourceType { get; set; }

    public RGResourceLifetime Lifetime { get; set; }

    /// The graph's handle to it, set when the graph adds it.
    public RGHandle Handle { get; set; } = RGHandle.Invalid;

    // ---- reference tracking, worked out during compile ----

    public int RefCount { get; set; }

    public PassHandle FirstWriter { get; set; } = PassHandle.Invalid;

    public PassHandle LastReader { get; set; } = PassHandle.Invalid;

    /// The execution range this resource is live over. Transients are pooled, not aliased: the
    /// range is worked out but nothing places two resources in one allocation by it.
    public int FirstUsePass { get; set; } = -1;

    public int LastUsePass { get; set; } = -1;

    // ---- texture ----

    public RGTextureDesc TextureDesc { get; set; } = new RGTextureDesc();

    public TextureHandle Texture { get; set; } = TextureHandle.Invalid;

    public TextureViewHandle TextureView { get; set; } = TextureViewHandle.Invalid;

    /// The depth ONLY view of a combined depth stencil format, which is what a sampler binds: a
    /// view spanning both aspects cannot be sampled.
    public TextureViewHandle DepthOnlyView { get; set; } = TextureViewHandle.Invalid;

    /// The texture viewed in its sRGB or UNORM twin: an imported target's, from its owner
    /// (RenderGraph.SetAlternateView), or a transient's, made for the frame the first time a pass
    /// asks.
    public TextureViewHandle AlternateView { get; set; } = TextureViewHandle.Invalid;

    /// The identity of whatever physically backs this now. It changes when a transient is
    /// allocated a DIFFERENT texture, on a resize say, so a consumer caching a bind group over the
    /// view keys on this rather than on the view's address: a reused address would otherwise alias
    /// a destroyed texture.
    public ulong TextureGeneration { get; set; }

    /// The mip and layer counts of Texture, taken when it is set (TakeExtent): a texture is named
    /// by handle, and the solver reads these where it has no device to ask.
    public uint TextureMipCount { get; set; } = 1;

    public uint TextureLayerCount { get; set; } = 1;

    // ---- buffer ----

    public RGBufferDesc BufferDesc { get; set; } = new RGBufferDesc();

    public BufferHandle Buffer { get; set; } = BufferHandle.Invalid;

    // ---- state ----

    public ResourceState LastKnownState { get; set; } = ResourceState.Undefined;

    /// What to transition to after the last use, for an imported resource whose owner expects it
    /// in a particular state.
    public ResourceState? FinalState { get; set; }

    /// Whether to transition to a shader read after the last writer, so a later frame, or a
    /// consumer outside the graph, can sample it.
    public bool ReadableAfterWrite { get; set; }

    /// Null unless the lifetime is persistent. What it points AT is external, which is the whole
    /// contract of a persistent resource; the tracking object itself is the graph's, which in C#
    /// means only that nothing else holds it.
    public PersistentResource? PersistentData { get; set; }

    /// What the ALLOCATED texture has, falling back to what was asked for: a subresource range's
    /// open ended counts resolve against these.
    public uint TotalMipLevels
    {
        get
        {
            if (Texture.IsValid)
            {
                return TextureMipCount;
            }

            return (ResourceType == RGResourceType.Texture) ? TextureDesc.MipLevelCount : 1;
        }
    }

    public uint TotalArrayLayers
    {
        get
        {
            if (Texture.IsValid)
            {
                return TextureLayerCount;
            }

            return (ResourceType == RGResourceType.Texture) ? TextureDesc.ArrayLayerCount : 1;
        }
    }

    /// Creates the GPU texture and its views.
    ///
    /// ALL OR NOTHING: the fields are assigned only once every view exists. Leaving the texture
    /// set beside a null view poisons the transient pool and desynchronises the render pass
    /// attachments, which is a resize turning the frame to corruption rather than to an error.
    public Result AllocateTexture(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        TextureDesc desc = TextureDesc.ToTextureDesc(Name);

        // It may be sampled, whatever else it is.
        desc.Usage |= TextureUsage.Sampled;
        desc.Usage |= TextureFormats.IsDepthFormat(TextureDesc.Format)
            ? TextureUsage.DepthStencil
            : TextureUsage.RenderTarget;

        if (!device.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        if (!device.CreateTextureView(texture, new TextureViewDesc())
            .TryGetValue(out TextureViewHandle view))
        {
            TextureHandle doomed = texture;
            device.DestroyTexture(ref doomed);
            return ErrorCode.Unknown;
        }

        TextureViewHandle depthOnly = TextureViewHandle.Invalid;
        if (TextureFormats.IsDepthFormat(TextureDesc.Format)
            && TextureFormats.HasStencil(TextureDesc.Format))
        {
            TextureViewDesc depthDesc = new TextureViewDesc();
            depthDesc.Aspect = TextureAspect.DepthOnly;
            depthDesc.Label = "RGDepthOnlyView";

            if (!device.CreateTextureView(texture, depthDesc)
                .TryGetValue(out TextureViewHandle created))
            {
                TextureViewHandle doomedView = view;
                TextureHandle doomed = texture;
                device.DestroyTextureView(ref doomedView);
                device.DestroyTexture(ref doomed);
                return ErrorCode.Unknown;
            }

            depthOnly = created;
        }

        Texture = texture;
        TextureView = view;
        DepthOnlyView = depthOnly;
        TakeExtent(device);
        LastKnownState = ResourceState.Undefined;
        return Result.Ok;
    }

    public Result AllocateBuffer(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        Diligent.RHI.BufferDesc rhiDesc = new Diligent.RHI.BufferDesc();
        rhiDesc.Size = BufferDesc.Size;
        rhiDesc.Usage = BufferDesc.Usage;
        rhiDesc.Label = Name;

        if (!device.CreateBuffer(rhiDesc).TryGetValue(out BufferHandle buffer))
        {
            return ErrorCode.Unknown;
        }

        Buffer = buffer;
        LastKnownState = ResourceState.Undefined;
        return Result.Ok;
    }

    /// Frees what the graph created. A persistent or imported resource is the caller's, so this
    /// does nothing for those.
    /// The device is NULLABLE, as the Beef's effectively was: a resource the graph does not own
    /// returns before it looks at either, which is what lets a caller with no device ask.
    public void ReleaseTransient(IDevice? device)
    {
        if ((Lifetime != RGResourceLifetime.Transient) || (device == null))
        {
            return;
        }

        TextureViewHandle depthOnlyView = DepthOnlyView;
        TextureViewHandle textureView = TextureView;
        TextureHandle texture = Texture;
        BufferHandle buffer = Buffer;

        if (depthOnlyView.IsValid)
        {
            device.DestroyTextureView(ref depthOnlyView);
            DepthOnlyView = depthOnlyView;
        }

        if (textureView.IsValid)
        {
            device.DestroyTextureView(ref textureView);
            TextureView = textureView;
        }

        if (texture.IsValid)
        {
            device.DestroyTexture(ref texture);
            Texture = texture;
        }

        if (buffer.IsValid)
        {
            device.DestroyBuffer(ref buffer);
            Buffer = buffer;
        }
    }

    /// Takes Texture's mip and layer counts from device (1 each for a texture it does not know).
    public void TakeExtent(IDevice? device)
    {
        TextureDesc? desc = (Texture.IsValid && (device != null)) ? device.Describe(Texture) : null;
        TextureMipCount = (desc != null) ? Base.Max(desc.Value.MipLevelCount, 1u) : 1;
        TextureLayerCount = (desc != null) ? Base.Max(desc.Value.ArrayLayerCount, 1u) : 1;
    }

    /// Clears what the compile pass works out, which is rebuilt from the declarations every frame.
    public void ResetTracking()
    {
        RefCount = 0;
        FirstWriter = PassHandle.Invalid;
        LastReader = PassHandle.Invalid;
        FirstUsePass = -1;
        LastUsePass = -1;
    }
}
