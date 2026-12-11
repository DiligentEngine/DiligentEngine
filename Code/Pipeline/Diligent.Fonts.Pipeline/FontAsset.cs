using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Fonts.Pipeline;

/// A font file and how it should become a cooked font.
[Category("Fonts")]
[DisplayName("Font")]
[Serialized]
public sealed partial class FontAsset : Asset
{
    /// The runtime family name. Empty means the bake takes the file's own.
    [DisplayName("Family")]
    public string Family = string.Empty;

    [DisplayName("Bake Mode")]
    public FontBakeMode Mode = FontBakeMode.RasterRamp;

    /// Raster ramp: one cooked entry per size. The font page shows it as one row of text, in its own
    /// section, so the asset's rows leave it out.
    [Hidden]
    public List<float> Sizes = [];

    /// Distance field: the single bake size.
    [DisplayName("Distance-Field Size")]
    [Range(8.0f, 128.0f, 1.0f)]
    [VisibleWhen("Mode=1")]
    public float DistanceFieldSize = 48.0f;

    [DisplayName("First Codepoint")]
    public int FirstCodepoint = 32;

    /// Extended Latin by default, matching the runtime rasteriser.
    [DisplayName("Last Codepoint")]
    public int LastCodepoint = 255;

    [DisplayName("Atlas Width")]
    public uint AtlasWidth = 1024;

    [DisplayName("Atlas Height")]
    public uint AtlasHeight = 1024;

    /// Distance field: the field's spread in texels of the bake; text effects reach half of it past
    /// an edge (FontLoadOptions.DistanceFieldRange). Appended: an asset saved before it takes the
    /// 4-texel default.
    [Appended]
    [DisplayName("Distance-Field Range")]
    [Description("The field's spread in texels of the bake; outlines and glows reach half of it")]
    [Range(1.0f, 32.0f, 0.5f)]
    [VisibleWhen("Mode=1")]
    public float DistanceFieldRange = 4.0f;

    public FontAsset()
    {
        SetupDefaultRamp();
    }

    /// The interface size ramp, from a field to a heading.
    public void SetupDefaultRamp()
    {
        Sizes.Clear();
        Sizes.AddRange([10.0f, 11.0f, 12.0f, 13.0f, 14.0f, 16.0f, 18.0f, 20.0f, 24.0f, 32.0f]);
    }
}
