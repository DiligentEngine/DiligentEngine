using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.RHI;

namespace Diligent.Textures.Resource;

/// Builds a cooked texture record into a live GPU texture.
///
/// DEVICE BACKED, which makes it the one factory here that cannot run headless without a backend:
/// the null backend is what the tests stand it up on.
public sealed class TextureFactory : IResourceFactory
{
    private readonly IDevice m_device;

    /// The device is BORROWED and must outlive both this and every product it built.
    public TextureFactory(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        m_device = device;
    }

    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<Texture>();

    public Type CookedType => typeof(TextureResource);

    /// Reading the record and the pixel stream is a pure function of the stored bytes, so it moves
    /// to a worker. Creating the texture and uploading does NOT: the RHI is the main thread's.
    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance)
    {
        DecodedTexture? decoded = Decode(instance);
        return (decoded == null) ? null : Build(decoded);
    }

    public object? DecodeStage(Instance instance) => Decode(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) =>
        (decoded is DecodedTexture intermediate) ? Build(intermediate) : null;

    /// The worker half: the record and the heavy bytes, and nothing that touches a device.
    private static DecodedTexture? Decode(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        ISerializable? stored = instance.ReadObject();
        if (stored == null)
        {
            return null;
        }

        if (stored is RenderTextureResource target)
        {
            // No pixels: the camera that targets it draws them.
            return new DecodedTexture { RenderTarget = target };
        }

        if (stored is not TextureResource record)
        {
            // Something else was stored under this type name. Not a texture, so not a decode
            // failure to paper over.
            return null;
        }

        DecodedTexture decoded = new DecodedTexture { Record = record };
        ReadCookedPixels(instance, decoded.Pixels);
        return decoded;
    }

    /// The cooked "data" stream. An absent one is not fatal: the record still describes a texture,
    /// and an empty payload simply uploads nothing.
    private static void ReadCookedPixels(Instance instance, List<byte> outPixels)
    {
        IStream? stream = instance.ReadData("data");
        if (stream == null)
        {
            return;
        }

        // IStream is not IDisposable; an implementation that holds a handle is, which is how the
        // rest of the tree releases one.
        try
        {
            long size = stream.Size();
            if (size <= 0)
            {
                return;
            }

            byte[] buffer = new byte[(int)size];

            // A short read means the stream lied about its size. Nothing partial is uploaded,
            // because a half filled buffer is worse than an empty one: it looks like data.
            if (stream.Read(buffer) != (int)size)
            {
                return;
            }

            outPixels.AddRange(buffer);
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// The one Texture factory (the manager keys factories by product type) dispatches on the
    /// record it read.
    private Texture? Build(DecodedTexture decoded) =>
        (decoded.RenderTarget != null)
            ? BuildRenderTexture(decoded.RenderTarget)
            : BuildTexture(decoded.Record!, decoded.Pixels);

    /// MAIN THREAD ONLY: creates the texture, its view and its sampler, and uploads.
    private Texture? BuildTexture(TextureResource record, List<byte> pixels)
    {
        bool isCube = record.Shape == TextureShape.Cubemap;
        uint layers = isCube ? 6u : record.DepthOrArrayLayers;

        TextureDesc desc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = record.Format,
            Width = record.Width,
            Height = record.Height,
            Depth = 1,
            ArrayLayerCount = layers,
            MipLevelCount = record.MipLevels,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
        };

        if (!m_device.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return null;
        }

        // The default sampled view spans every mip and layer: that is the currency a material
        // binds. A cube shaped asset gets a real cube view, so a skybox can be sampled as one
        // rather than as six unrelated layers.
        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = record.Format,
            Dimension = isCube ? TextureViewDimension.TextureCube : TextureViewDimension.Texture2D,
            MipLevelCount = record.MipLevels,
            ArrayLayerCount = layers,
        };

        if (!m_device.CreateTextureView(texture, viewDesc).TryGetValue(out TextureViewHandle view))
        {
            TextureHandle doomed = texture;
            m_device.DestroyTexture(ref doomed);
            return null;
        }

        Upload(texture, record, pixels);

        // A sampler is not worth failing the whole texture over: a bound texture with no sampler
        // is diagnosable, a missing texture is not.
        SamplerHandle sampler = SamplerHandle.Invalid;
        if (m_device.CreateSampler(TextureSamplers.Describe(record)).TryGetValue(
            out SamplerHandle created))
        {
            sampler = created;
        }

        Texture product = new Texture();
        product.Adopt(m_device, texture, view, sampler, record.Width, record.Height, record.Format,
            isCube);
        return product;
    }

    /// A texture a camera renders into and anything samples: a render target and sampled, plus
    /// CopySrc so a capture can read it out. It starts cleared to transparent black through an
    /// upload, which also leaves it in the shader read state, so a texture sampled before its
    /// camera has drawn (an inactive camera, the first frame) is defined. MAIN THREAD ONLY.
    private Texture? BuildRenderTexture(RenderTextureResource record)
    {
        if (!record.IsValid)
        {
            return null;
        }

        TextureDesc desc = TextureDesc.RenderTarget(record.Format, record.Width, record.Height, 1,
            "RenderTexture");
        desc.Usage |= TextureUsage.CopySrc | TextureUsage.CopyDst;
        if (!m_device.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return null;
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = record.Format,
            Dimension = TextureViewDimension.Texture2D,
        };

        if (!m_device.CreateTextureView(texture, viewDesc).TryGetValue(out TextureViewHandle view))
        {
            TextureHandle doomed = texture;
            m_device.DestroyTexture(ref doomed);
            return null;
        }

        uint bytesPerPixel = TextureFormats.BytesPerPixel(record.Format);

        // The Beef resized a list and memset it. A new C# array is already zeroed, which is the
        // transparent black this is for.
        byte[] clear = new byte[(int)record.Width * (int)record.Height * (int)bytesPerPixel];
        IQueue? queue = m_device.GetQueue(QueueType.Graphics, 0);
        if ((queue != null) && queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = record.Width * bytesPerPixel,
                RowsPerImage = record.Height,
            };

            batch.WriteTexture(texture, clear, layout,
                new Extent3D(record.Width, record.Height, 1), 0, 0);
            _ = batch.Submit();
            ITransferBatch? doomedBatch = batch;
            queue.DestroyTransferBatch(ref doomedBatch);
        }

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
        };

        SamplerHandle sampler = SamplerHandle.Invalid;
        if (m_device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle created))
        {
            sampler = created;
        }

        Texture product = new Texture();
        product.Adopt(m_device, texture, view, sampler, record.Width, record.Height, record.Format,
            false);
        return product;
    }

    private void Upload(TextureHandle texture, TextureResource record, List<byte> pixels)
    {
        if (pixels.Count == 0)
        {
            return;
        }

        List<TextureUploadWrite> writes = [];
        TextureUpload.EnumerateWrites(record, pixels.Count, writes);
        if (writes.Count == 0)
        {
            return;
        }

        IQueue? queue = m_device.GetQueue(QueueType.Graphics, 0);
        if (queue == null)
        {
            return;
        }

        if (!queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return;
        }

        // A span over the held buffer, sliced per write, where the Beef offset the list pointer.
        Span<byte> payload = CollectionsMarshal.AsSpan(pixels);
        foreach (TextureUploadWrite write in writes)
        {
            batch.WriteTexture(texture, payload.Slice(write.Offset, write.ByteCount),
                write.Layout, write.Extent, write.MipLevel, write.ArrayLayer);
        }

        _ = batch.Submit();
        ITransferBatch? doomedBatch = batch;
        queue.DestroyTransferBatch(ref doomedBatch);
    }
}
