using Diligent.RHI;

namespace Diligent.RenderGraph;

/// One access a pass declared: what it touches, how, and which part of it.
public struct RGResourceAccess
{
    public RGHandle Handle = RGHandle.Invalid;
    public RGAccessType Type = RGAccessType.ReadTexture;
    public RGSubresourceRange Subresource = RGSubresourceRange.All;

    public RGResourceAccess()
    {
    }

    public RGResourceAccess(RGHandle handle, RGAccessType type)
        : this(handle, type, RGSubresourceRange.All)
    {
    }

    public RGResourceAccess(RGHandle handle, RGAccessType type, RGSubresourceRange subresource)
    {
        Handle = handle;
        Type = type;
        Subresource = subresource;
    }

    public bool IsRead => RGAccess.IsRead(Type);

    public bool IsWrite => RGAccess.IsWrite(Type);

    public ResourceState ToResourceState() => RGAccess.ToResourceState(Type);
}
