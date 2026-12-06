using System;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.Samples.Framework;

/// A depth texture and its view, recreated on resize.
///
/// Its own type because nearly every sample needs one and none of them need it to be interesting:
/// without this each would repeat the same create, destroy and resize dance.
public sealed class DepthBuffer
{
    public TextureHandle Texture { get; private set; } = TextureHandle.Invalid;

    public TextureViewHandle View { get; private set; } = TextureViewHandle.Invalid;

    public TextureFormat Format { get; set; } = TextureFormat.Depth24PlusStencil8;

    /// Destroys whatever was there and builds a new one at this size.
    ///
    /// Destroy first, unconditionally, so a resize cannot leak the previous pair and a first call
    /// still works.
    public Result Recreate(IDevice device, uint width, uint height, uint sampleCount = 1)
    {
        ArgumentNullException.ThrowIfNull(device);

        Destroy(device);

        TextureDesc textureDesc =
            TextureDesc.DepthBuffer(Format, width, height, sampleCount, "Depth");
        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        Texture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = Format,
            Dimension = TextureViewDimension.Texture2D,
            BaseMipLevel = 0,
            MipLevelCount = 1,
            BaseArrayLayer = 0,
            ArrayLayerCount = 1,
            Label = "DepthView",
        };

        if (!device.CreateTextureView(Texture, viewDesc).TryGetValue(out TextureViewHandle view))
        {
            // The texture would otherwise be orphaned: nothing else holds it.
            TextureHandle orphan = Texture;
            device.DestroyTexture(ref orphan);
            Texture = orphan;
            return ErrorCode.Unknown;
        }

        View = view;
        return Result.Ok;
    }

    public void Destroy(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        if (View.IsValid)
        {
            TextureViewHandle view = View;
            device.DestroyTextureView(ref view);
            View = view;
        }

        if (Texture.IsValid)
        {
            TextureHandle texture = Texture;
            device.DestroyTexture(ref texture);
            Texture = texture;
        }
    }
}
