using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RenderGraph;

/// A transient texture the graph creates and destroys.
///
/// Its size is declared RELATIVE to the graph's output, so a half resolution chain follows the
/// window rather than needing every declaration rewritten when it resizes.
public struct RGTextureDesc
{
    public TextureFormat Format = TextureFormat.Undefined;
    public SizeMode SizeMode = SizeMode.FullSize;

    /// Meaningful only under the custom size mode; otherwise Resolve fills them in.
    public uint Width = 0;
    public uint Height = 0;
    public uint ArrayLayerCount = 1;
    public uint MipLevelCount = 1;
    public uint SampleCount = 1;
    public TextureUsage Usage = TextureUsage.None;

    /// The format's sRGB or UNORM twin (TextureFormats.SrgbTwin), when a pass draws into the
    /// texture through that view as well (PassBuilder.SetColorTarget's alternateView); Undefined
    /// for none.
    public TextureFormat AlternateViewFormat = TextureFormat.Undefined;

    public RGTextureDesc()
    {
    }

    public RGTextureDesc(TextureFormat format)
        : this(format, SizeMode.FullSize)
    {
    }

    public RGTextureDesc(TextureFormat format, SizeMode sizeMode)
    {
        Format = format;
        SizeMode = sizeMode;
    }

    public RGTextureDesc(TextureFormat format, uint width, uint height)
    {
        Format = format;
        SizeMode = SizeMode.Custom;
        Width = width;
        Height = height;
    }

    /// Works out the real dimensions from the graph's output size.
    ///
    /// Never zero in either axis: a target with no extent is not a target, and a division down to
    /// nothing at a deep mip level would otherwise produce one.
    public void Resolve(uint outputWidth, uint outputHeight)
    {
        switch (SizeMode)
        {
            case SizeMode.FullSize:
                Width = Base.Max(1u, outputWidth);
                Height = Base.Max(1u, outputHeight);
                break;

            case SizeMode.HalfSize:
                Width = Base.Max(1u, outputWidth / 2);
                Height = Base.Max(1u, outputHeight / 2);
                break;

            case SizeMode.QuarterSize:
                Width = Base.Max(1u, outputWidth / 4);
                Height = Base.Max(1u, outputHeight / 4);
                break;

            case SizeMode.Custom:
                Width = Base.Max(1u, Width);
                Height = Base.Max(1u, Height);
                break;

            default:
                break;
        }
    }

    public TextureDesc ToTextureDesc(string? label)
    {
        TextureDesc desc = new TextureDesc();
        desc.Format = Format;
        desc.Width = Width;
        desc.Height = Height;
        desc.ArrayLayerCount = ArrayLayerCount;
        desc.MipLevelCount = MipLevelCount;
        desc.SampleCount = SampleCount;
        desc.Usage = Usage;
        desc.AlternateViewFormat = AlternateViewFormat;
        desc.Label = label;
        return desc;
    }
}
