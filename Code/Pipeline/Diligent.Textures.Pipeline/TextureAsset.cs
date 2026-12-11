using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Imaging;
using Diligent.Pipeline.Core;
using Diligent.Textures.Compression;
using static Diligent.Core.Math;

namespace Diligent.Textures.Pipeline;

/// An image file and how it should become a GPU texture.
///
/// The compression fields are AUTHORING data: the builder feeds them to the policy table to pick the
/// cooked format, and the runtime never sees them.
[Category("Textures")]
[DisplayName("Texture")]
[Serialized]
public sealed partial class TextureAsset : Asset
{
    [DisplayName("Color Space")]
    public ImageColorSpace ColorSpace = ImageColorSpace.Srgb;

    /// Embedded mode, which a model import produces: no file name, these two set, and the pixels in
    /// the source instance's own stream rather than an external file.
    [DisplayName("Embedded Width")]
    public uint EmbeddedWidth;

    [DisplayName("Embedded Height")]
    public uint EmbeddedHeight;

    [DisplayName("Shape")]
    public TextureShape Shape = TextureShape.Texture2D;

    [DisplayName("Min Filter")]
    public TextureFilter MinFilter = TextureFilter.Linear;

    [DisplayName("Mag Filter")]
    public TextureFilter MagFilter = TextureFilter.Linear;

    [DisplayName("Wrap U")]
    public TextureWrap WrapU = TextureWrap.Repeat;

    [DisplayName("Wrap V")]
    public TextureWrap WrapV = TextureWrap.Repeat;

    [DisplayName("Wrap W")]
    public TextureWrap WrapW = TextureWrap.Repeat;

    [DisplayName("Generate Mipmaps")]
    public bool GenerateMipmaps = true;

    [DisplayName("Anisotropy")]
    public float Anisotropy = 1.0f;

    [DisplayName("Usage")]
    public TextureUsage Usage = TextureUsage.Color;

    [DisplayName("Compression")]
    public CompressionChoice Compression = CompressionChoice.Default;

    /// DISPLAY ONLY provenance: where an embedded texture came from, being the model's own image
    /// reference. It never drives loading, which keys on the file name and the embedded size, and it
    /// must stay out of that decision.
    public string SourceHint = string.Empty;

    /// An alpha tested material's texture: each mip level keeps as much of the texture at or above
    /// AlphaCoverageReference (the material's cutoff) as the full size image has. A plain chain
    /// averages a leaf with the gaps round it below the cutoff, and foliage thins out, then
    /// vanishes, with distance. The model importer sets both for a masked material's base colour.
    /// Appended: an asset saved before them keeps the defaults (off).
    [Appended]
    [DisplayName("Preserve Alpha Coverage")]
    [Description("Keep the share of texels at or above the reference in every mipmap, so an alpha-tested material (leaves, grass) does not thin out with distance")]
    public bool PreserveAlphaCoverage;

    [Appended]
    [DisplayName("Alpha Coverage Reference")]
    [Description("The alpha whose coverage is kept: the material's alpha cutoff")]
    [Range(0.0f, 1.0f, 0.01f)]
    public float AlphaCoverageReference = 0.5f;

    /// The reference the asset's chain keeps the coverage of, or 0 when it keeps none.
    public float CoverageReference =>
        PreserveAlphaCoverage ? Clamp(AlphaCoverageReference, 0.0f, 1.0f) : 0.0f;

    // ==================== profiles ====================
    // Each configures the WHOLE story coherently: sampler, shape, usage, and the colour space the
    // usage implies. The editor's profile buttons and the importer share these definitions rather
    // than each setting a subset of the fields.

    public void SetupForUI()
    {
        Usage = TextureUsage.Color;
        ColorSpace = ImageColorSpace.Srgb;
        Shape = TextureShape.Texture2D;
        MinFilter = TextureFilter.Linear;
        MagFilter = TextureFilter.Linear;
        WrapU = TextureWrap.ClampToEdge;
        WrapV = TextureWrap.ClampToEdge;
        GenerateMipmaps = false;
        Anisotropy = 1.0f;
    }

    public void SetupForSprite()
    {
        SetupForUI();
        MinFilter = TextureFilter.Nearest;
        MagFilter = TextureFilter.Nearest;
    }

    public void SetupFor3D()
    {
        Usage = TextureUsage.Color;
        ColorSpace = ImageColorSpace.Srgb;
        Shape = TextureShape.Texture2D;
        MinFilter = TextureFilter.MipmapLinear;
        MagFilter = TextureFilter.Linear;
        WrapU = TextureWrap.Repeat;
        WrapV = TextureWrap.Repeat;
        GenerateMipmaps = true;
        Anisotropy = 16.0f;
    }

    /// A tangent space normal map: the surface sampler with linear data semantics.
    public void SetupForNormalMap()
    {
        SetupFor3D();
        Usage = TextureUsage.Normal;
        ColorSpace = ImageColorSpace.Linear;
    }

    /// A data mask, being roughness, occlusion, height or coverage.
    public void SetupForDataMask()
    {
        SetupFor3D();
        Usage = TextureUsage.Mask;
        ColorSpace = ImageColorSpace.Linear;
    }

    public void SetupForEquirectangularSkybox()
    {
        Usage = TextureUsage.HDR;
        ColorSpace = ImageColorSpace.Linear;
        Shape = TextureShape.Texture2D;
        MinFilter = TextureFilter.Linear;
        MagFilter = TextureFilter.Linear;
        WrapU = TextureWrap.ClampToEdge;
        WrapV = TextureWrap.ClampToEdge;
        WrapW = TextureWrap.ClampToEdge;
        GenerateMipmaps = false;
        Anisotropy = 1.0f;
    }

    public void SetupForCubemapSkybox()
    {
        SetupForEquirectangularSkybox();
        Shape = TextureShape.Cubemap;
    }

    /// A cubemap's other five faces, beside the +X face it names: the cook finds them there by name,
    /// so they move with it.
    public override void CompanionFiles(string fileOnDisk, List<string> outFiles)
    {
        ArgumentNullException.ThrowIfNull(outFiles);

        if (Shape != TextureShape.Cubemap)
        {
            return;
        }

        string name = Path.Filename(fileOnDisk).ToString();
        List<string> faces = [];
        if (!CubemapFaces.Detect(name, faces).IsOk)
        {
            return;
        }

        foreach (string face in faces)
        {
            if (face != name)
            {
                outFiles.Add(face);
            }
        }
    }
}
