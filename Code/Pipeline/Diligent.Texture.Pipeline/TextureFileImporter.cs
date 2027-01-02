namespace Diligent.Texture.Pipeline;

using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Reflection;
using Diligent.Image.DDS;
using Diligent.Pipeline.Importer;
using Diligent.Texture.Compression;

/// Imports an image file as a texture, preset by intent.
///
/// A radiance file becomes an equirectangular sky. A file whose name matches a cube face convention,
/// with all six siblings beside it, becomes ONE cube asset. A DDS names its own facts, its block
/// format saying what it holds. Anything else takes the surface preset, with its usage inferred from
/// the name.
public sealed class TextureFileImporter : IFileImporter
{
    private const string TextureAssetType = "Diligent.Texture.Pipeline.TextureAsset";

    public string Label => "Texture";

    /// The preset the file calls for, as an import with no settings makes it: an environment for an
    /// .hdr, what a DDS's header says, else the usage its name suggests.
    public static void SetupForFile(TextureAsset asset, string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(asset);

        string stem = ImportPaths.StemOf(ImportPaths.FileNameOf(sourcePath)).ToString();
        string suffix = ImportPaths.ExtensionLower(sourcePath);
        if (suffix == "hdr")
        {
            // Radiance is an environment, not a surface.
            asset.SetupForEquirectangularSkybox();
        }
        else if (suffix == "dds")
        {
            SetupForDds(asset, sourcePath, stem);
        }
        else
        {
            SetupForInferredUsage(asset, stem);
        }
    }

    /// A DDS names its OWN facts: BC5 is a normal map, BC4 a data mask, a float format an HDR
    /// environment, and a DX10 header settles the colour space for a colour map. The name tokens
    /// decide whatever the file does not.
    ///
    /// A DDS that cannot be read imports like any other file, and the cook is what says why.
    ///
    /// The HEADER is all this needs, so it reads a header rather than the file: an import of a few
    /// hundred DDS textures otherwise pulls gigabytes off the disk to learn a few hundred bytes'
    /// worth of formats, on whichever thread called Import.
    public static void SetupForDds(TextureAsset asset, string sourcePath, string stem)
    {
        ArgumentNullException.ThrowIfNull(asset);

        DdsHeader header = new DdsHeader();
        if (!Dds.ReadDdsHeader(sourcePath, header).IsOk)
        {
            SetupForInferredUsage(asset, stem);
            return;
        }

        if (DdsFormats.IsHdr(header.Format))
        {
            asset.SetupForEquirectangularSkybox();
        }
        else if ((header.Format == DdsFormat.BC5) || (header.Format == DdsFormat.BC5Snorm))
        {
            asset.SetupForNormalMap();
        }
        else if ((header.Format == DdsFormat.BC4) || (header.Format == DdsFormat.BC4Snorm))
        {
            asset.SetupForDataMask();
        }
        else
        {
            SetupForInferredUsage(asset, stem);
        }

        if (header.ColorSpaceKnown && (asset.Usage == TextureUsage.Color))
        {
            asset.ColorSpace = DdsFormats.IsSrgb(header.Format)
                ? Diligent.Image.ImageColorSpace.Srgb
                : Diligent.Image.ImageColorSpace.Linear;
        }
    }

    public bool Accepts(string extension) => extension switch
    {
        "png" or "jpg" or "jpeg" or "tga" or "bmp" or "hdr" or "dds" => true,
        _ => false,
    };

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath, TextureAssetType, outPlan);

    public string AssetTypeName(string sourcePath) => TextureAssetType;

    public ImportOptions? CreateOptions() => new TextureImportOptions();

    /// A new usage brings the colour space, wrap and mipmaps its profile gives (a mask is linear, an
    /// HDR environment clamped and without mipmaps); they can be changed again after it.
    public void SettingChanged(ImportOptions options, FieldAccessor setting)
    {
        ArgumentNullException.ThrowIfNull(setting);

        if ((options is not TextureImportOptions texture) || (setting.Name != "Usage"))
        {
            return;
        }

        TextureAsset preset = new TextureAsset();
        TextureImportOptions.SetupForUsage(preset, texture.Usage);
        texture.ColorSpace = preset.ColorSpace;
        texture.Wrap = preset.WrapU;
        texture.GenerateMipmaps = preset.GenerateMipmaps;
    }

    public void InitializeOptions(string sourcePath, ImportOptions options)
    {
        if (options is TextureImportOptions texture)
        {
            TextureAsset preset = new TextureAsset();
            SetupForFile(preset, sourcePath);
            texture.From(preset);
        }
    }

    /// The usage's note: why it was guessed so (the token in the file's name, its .hdr or DDS
    /// header), or what its name suggests when another is chosen.
    public void DescribeSetting(string sourcePath, ImportOptions? options, object? prepared,
        FieldAccessor setting, out string outEffect, out string outReason)
    {
        ArgumentNullException.ThrowIfNull(setting);

        outEffect = string.Empty;
        outReason = string.Empty;
        if ((options is not TextureImportOptions texture) || (setting.Name != "Usage"))
        {
            return;
        }

        string stem = ImportPaths.StemOf(ImportPaths.FileNameOf(sourcePath)).ToString();
        string suffix = ImportPaths.ExtensionLower(sourcePath);
        TextureUsage guessed = TextureUsage.Color;
        string why = string.Empty;
        if (suffix == "hdr")
        {
            guessed = TextureUsage.HDR;
            why = "An .hdr is an environment";
        }
        else if (suffix == "dds")
        {
            TextureAsset preset = new TextureAsset();
            SetupForDds(preset, sourcePath, stem);
            guessed = preset.Usage;
            why = "From its DDS header";
        }
        else
        {
            guessed = TextureUsageInference.Infer(stem, out string token);
            if (token.Length != 0)
            {
                why = string.Create(CultureInfo.InvariantCulture, $"Its name has \"{token}\"");
            }
        }

        if (texture.Usage == guessed)
        {
            outEffect = why;
        }
        else if ((guessed != TextureUsage.Color) || (why.Length != 0))
        {
            outEffect = string.Create(CultureInfo.InvariantCulture,
                $"Its name suggests {guessed}");
        }
    }

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        // Cube intent: the dropped file's name matches a face convention AND all six siblings exist
        // beside it. ANY face can be dropped, and the asset stores the +X one.
        {
            List<string> facePaths = [];
            if (CubemapFaces.Detect(sourcePath, facePaths).IsOk)
            {
                bool allPresent = facePaths.Count == 6;
                foreach (string face in facePaths)
                {
                    if (!FileSystem.FileExists(face))
                    {
                        allPresent = false;
                        break;
                    }
                }

                if (allPresent)
                {
                    return ImportCube(facePaths, context, group);
                }
            }
        }

        // The name claimed by the clash rule, the file copied in beside any other's.
        Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, group, options,
            sourcePath, TextureAssetType, out string fileName);
        if (!claimed.IsOk)
        {
            return claimed;
        }

        Instance instance = claimed.Value;

        TextureAsset asset = new TextureAsset();
        asset.FileName.Set(fileName);

        // The window's settings when there are some (they start as the file's preset); the preset
        // itself when not (a headless import).
        if (options is TextureImportOptions texture)
        {
            texture.ApplyTo(asset);
        }
        else
        {
            SetupForFile(asset, sourcePath);
        }

        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }

    /// The usage the universal texture pack name tokens imply.
    ///
    /// The inference only sets the STORED fields: the page shows what it guessed and the author
    /// corrects it like any other edit. A name nobody recognises keeps the colour default.
    private static void SetupForInferredUsage(TextureAsset asset, string stem)
    {
        switch (TextureUsageInference.Infer(stem))
        {
            case TextureUsage.Normal:
                asset.SetupForNormalMap();
                break;
            case TextureUsage.Mask:
                asset.SetupForDataMask();
                break;
            default:
                asset.SetupFor3D();
                break;
        }
    }

    /// Copies all six faces into the group's folder under the sources tree and creates ONE cube
    /// asset naming the +X face; the builder re-derives the set at cook time.
    private static Result<Instance> ImportCube(List<string> facePaths, ImportContext context,
        Group group)
    {
        ImportContext inGroup = new ImportContext(context.Sources);
        inGroup.CopyFrom(context);
        inGroup.Folder = ImportPaths.GroupFolder(group, string.Empty);
        string posXName = string.Empty;
        for (int i = 0; i < facePaths.Count; i++)
        {
            Result<string> copied = ImportPaths.CopyIntoSources(inGroup, facePaths[i]);
            if (!copied.IsOk)
            {
                return Result<Instance>.Fail(copied.Error);
            }

            if (i == 0)
            {
                posXName = copied.Value;
            }
        }

        // "sky_px" names the cube "sky": the face suffix and any trailing separator come off, and the
        // full stem stands in when the convention leaves nothing behind.
        string name = string.Empty;
        List<string> derived = [];

        // By the file's name alone: the folder it went in is no part of the cube's name.
        if (CubemapFaces.Detect(ImportPaths.FileNameOf(posXName).ToString(), derived).IsOk)
        {
            int common = 0;
            string a = derived[0];
            string b = derived[1];
            while ((common < a.Length) && (common < b.Length) && (a[common] == b[common]))
            {
                common++;
            }

            ReadOnlySpan<char> sharedStem = ImportPaths.StemOf(a.AsSpan(0, common));
            int trimmed = sharedStem.Length;
            while ((trimmed > 0)
                && ((sharedStem[trimmed - 1] == '_') || (sharedStem[trimmed - 1] == '-')))
            {
                trimmed--;
            }

            name = sharedStem[..trimmed].ToString();
        }

        if (name.Length == 0)
        {
            name = ImportPaths.StemOf(ImportPaths.FileNameOf(posXName)).ToString();
        }

        Instance? instance = group.CreateInstance(name, TextureAssetType);
        if (instance == null)
        {
            return Result<Instance>.Fail(ErrorCode.Unknown);
        }

        TextureAsset asset = new TextureAsset();
        TextureImporter.ImportCubemap(posXName, asset);
        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}
