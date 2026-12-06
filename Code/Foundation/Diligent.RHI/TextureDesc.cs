namespace Diligent.RHI;

public struct TextureDesc
{
    public TextureDimension Dimension = TextureDimension.Texture2D;
    public TextureFormat Format = TextureFormat.Undefined;
    public uint Width = 1;
    public uint Height = 1;
    public uint Depth = 1;
    public uint ArrayLayerCount = 1;
    public uint MipLevelCount = 1;
    public uint SampleCount = 1;
    public TextureUsage Usage = TextureUsage.None;

    /// The one other format a view of this texture may take: its sRGB or UNORM twin
    /// (TextureFormats.SrgbTwin), the only reinterpretation every backend allows. An sRGB target
    /// with a UNORM view lets a pass blend encoded values, as browsers composite UI; Undefined
    /// (the default) allows views of Format only.
    public TextureFormat AlternateViewFormat = TextureFormat.Undefined;

    public string? Label = null;

    public TextureDesc()
    {
    }

    /// A two dimensional colour target that is also sampled, which is what almost every
    /// intermediate render target is.
    public static TextureDesc RenderTarget(TextureFormat format, uint width, uint height,
        uint samples = 1, string? label = null)
    {
        TextureDesc d = new TextureDesc();
        d.Format = format;
        d.Width = width;
        d.Height = height;
        d.SampleCount = samples;
        d.Usage = TextureUsage.RenderTarget | TextureUsage.Sampled;
        d.Label = label;
        return d;
    }

    /// A depth buffer. NOT sampled: add the usage explicitly if it will be read, since declaring
    /// it costs on some backends.
    public static TextureDesc DepthBuffer(TextureFormat format, uint width, uint height,
        uint samples = 1, string? label = null)
    {
        TextureDesc d = new TextureDesc();
        d.Format = format;
        d.Width = width;
        d.Height = height;
        d.SampleCount = samples;
        d.Usage = TextureUsage.DepthStencil;
        d.Label = label;
        return d;
    }
}
