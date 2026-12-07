using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Models;

/// A texture a model refers to, either by URI or as embedded bytes.
///
/// The embedded data is the ENCODED file, a PNG or a JPEG, not decoded pixels: width, height and
/// format stay zero and Unknown until something decodes it.
public sealed class ModelTexture
{
    private readonly List<byte> m_data = [];

    public string Name = string.Empty;
    public string Uri = string.Empty;

    /// The resolved ON DISK file when the loader left the texture UNDECODED because it is a GPU
    /// ready container, which today means a DDS: block compressed levels a pipeline passes through
    /// rather than re-encodes.
    ///
    /// Empty when the loader decoded the pixels, or found nothing. A consumer that needs pixels
    /// loads this file through the generic image loader, which decodes level nought.
    public string SourceFile = string.Empty;

    /// The encoded form, such as "image/png".
    public string MimeType = string.Empty;

    /// Index into the model's samplers, or -1 for the default.
    public int SamplerIndex = -1;

    public int Width;
    public int Height;
    public TexturePixelFormat PixelFormat = TexturePixelFormat.Unknown;

    /// The embedded bytes, empty when the texture is referenced by URI instead.
    public ReadOnlySpan<byte> Data => CollectionsMarshal.AsSpan(m_data);

    public int DataSize => m_data.Count;

    public bool HasEmbeddedData => m_data.Count != 0;

    /// Copies the encoded bytes in. Passing nothing clears them.
    public void SetData(ReadOnlySpan<byte> data)
    {
        m_data.Clear();
        if (data.Length > 0)
        {
            m_data.AddRange(data);
        }
    }
}
