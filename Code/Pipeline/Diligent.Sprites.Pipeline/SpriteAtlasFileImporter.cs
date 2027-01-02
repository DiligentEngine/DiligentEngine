namespace Diligent.Sprites.Pipeline;

using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Pipeline.Importer;
using Diligent.Textures.Pipeline;

/// Imports a sprite sheet's property list as a sprite atlas holding its frames, and the texture the
/// list names (its own stem's .png when it names none) as a sprite texture beside it, named for the
/// texture with "_sheet" after. A re-import replaces the frames and keeps the atlas's clips and
/// scale, and both guids.
///
/// A property list that is not a sprite sheet (a particle system's) is refused with NotSupported, a
/// sheet whose texture is missing with NotFound.
public sealed class SpriteAtlasFileImporter : IFileImporter
{
    public const string AtlasAssetType = "Diligent.Sprites.Pipeline.SpriteAtlasAsset";

    private const string TextureAssetType = "Diligent.Textures.Pipeline.TextureAsset";

    public string Label => "Sprite Atlas";

    public bool Accepts(string extension) => extension == "plist";

    public string AssetTypeName(string sourcePath) => AtlasAssetType;

    /// The atlas, and its texture under the name it takes.
    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan)
    {
        ArgumentNullException.ThrowIfNull(outPlan);

        ImportPaths.SingleAssetPlan(sourcePath, outPlan);
        string named = string.Empty;
        if (ReadText(sourcePath, out string text))
        {
            Result<PropertyListSpriteSheet> sheet = PropertyListSpriteSheet.Read(text);
            named = sheet.IsOk ? sheet.Value.TextureFileName : string.Empty;
        }

        string sheetName = SheetName(TexturePath(sourcePath, named));
        outPlan.Add(new ImportPlanEntry(ImportResourceKind.Texture, sheetName, sheetName));
    }

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath, AtlasAssetType, outPlan);

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(group);

        if (!ReadText(sourcePath, out string text))
        {
            return Result<Instance>.Fail(ErrorCode.NotFound);
        }

        Result<PropertyListSpriteSheet> sheet = PropertyListSpriteSheet.Read(text);
        if (!sheet.IsOk)
        {
            return Result<Instance>.Fail(PropertyListSpriteSheet.IsSpriteSheet(text)
                ? sheet.Error
                : ErrorCode.NotSupported);
        }

        string texturePath = TexturePath(sourcePath, sheet.Value.TextureFileName);
        if (!FileSystem.FileExists(texturePath))
        {
            return Result<Instance>.Fail(ErrorCode.NotFound);
        }

        // The texture first, so the atlas names it.
        string sheetName = SheetName(texturePath);
        if (options != null)
        {
            sheetName = options.SelectionName(ImportResourceKind.Texture, sheetName);
        }

        ImportOptions textureNaming = new ImportOptions();
        string textureStem = ImportPaths.StemOf(ImportPaths.FileNameOf(texturePath)).ToString();
        textureNaming.Selection.Add(new ImportPlanEntry(ImportResourceKind.Asset, textureStem,
            sheetName));
        Result<Instance> textureClaim = ImportPaths.ClaimSingleAsset(context, group, textureNaming,
            texturePath, TextureAssetType, out string textureFile);
        if (!textureClaim.IsOk)
        {
            return textureClaim;
        }

        TextureAsset texture = (textureClaim.Value.ReadObject() as TextureAsset) ?? new TextureAsset();
        bool freshTexture = texture.FileName.Value.Length == 0;
        texture.FileName.Set(textureFile);
        if (freshTexture)
        {
            texture.SetupForSprite();
        }

        Result textureWritten = textureClaim.Value.WriteObject(texture);
        if (!textureWritten.IsOk)
        {
            return Result<Instance>.Fail(textureWritten.Error);
        }

        Result<Instance> atlasClaim = ImportPaths.ClaimSingleAsset(context, group, options,
            sourcePath, AtlasAssetType, out string atlasFile);
        if (!atlasClaim.IsOk)
        {
            return atlasClaim;
        }

        // A re-import replaces the frames and keeps what was authored on the atlas: its clips and
        // its scale.
        SpriteAtlasAsset atlas = (atlasClaim.Value.ReadObject() as SpriteAtlasAsset)
            ?? new SpriteAtlasAsset();
        atlas.FileName.Set(atlasFile);
        atlas.Texture = textureClaim.Value.Id;
        atlas.TakeSheet(sheet.Value);
        Result written = atlasClaim.Value.WriteObject(atlas);
        return written.IsOk
            ? Result<Instance>.Ok(atlasClaim.Value)
            : Result<Instance>.Fail(written.Error);
    }

    private static bool ReadText(string path, out string outText)
    {
        List<byte> bytes = [];
        outText = FileSystem.ReadFile(path, bytes).IsOk
            ? System.Text.Encoding.UTF8.GetString(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes))
            : string.Empty;
        return outText.Length != 0;
    }

    /// The texture a list names, beside the list; its own stem's .png when it names none.
    private static string TexturePath(string sourcePath, string named)
    {
        ReadOnlySpan<char> folder = Path.Parent(sourcePath);
        string file = (named.Length != 0)
            ? named
            : ImportPaths.StemOf(ImportPaths.FileNameOf(sourcePath)).ToString() + ".png";
        return folder.IsEmpty ? file : Path.Join(folder.ToString(), file);
    }

    private static string SheetName(string texturePath) =>
        ImportPaths.StemOf(ImportPaths.FileNameOf(texturePath)).ToString() + "_sheet";
}
