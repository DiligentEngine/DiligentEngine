using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Pipeline.Core;
using Diligent.Sprites.Resource;

namespace Diligent.Sprites.Pipeline;

/// Cooks an atlas: the frames read from its sheet's property list, with the texture, the scale and
/// the clips the asset carries.
public sealed class SpriteAtlasAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(SpriteAtlasAsset);

    public Type ProductType => typeof(SpriteAtlasSource);

    /// No texture, two clips of one name, or a clip with no frames: each cooks, and each is almost
    /// always a slip.
    public void Warnings(Asset asset, List<string> outWarnings)
    {
        ArgumentNullException.ThrowIfNull(outWarnings);

        SpriteAtlasAsset atlas = (SpriteAtlasAsset)asset;
        if (atlas.Texture == Guid.Empty)
        {
            outWarnings.Add("sprite atlas has no texture");
        }

        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        foreach (SpriteClip clip in atlas.Clips)
        {
            if (!names.Add(clip.Name))
            {
                outWarnings.Add(string.Create(CultureInfo.InvariantCulture,
                    $"sprite atlas has two clips named '{clip.Name}'"));
            }

            if (clip.Frames.Count == 0)
            {
                outWarnings.Add(string.Create(CultureInfo.InvariantCulture,
                    $"sprite clip '{clip.Name}' has no frames"));
            }
        }
    }

    /// The texture is a runtime reference, ordering the cook; the sheet's list is the asset's own
    /// file, read and hashed as such.
    public void ScanDependencies(Asset asset, AssetBuildContext context, AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        SpriteAtlasAsset atlas = (SpriteAtlasAsset)asset;
        if (atlas.Texture != Guid.Empty)
        {
            outDeps.References.Add(atlas.Texture);
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        SpriteAtlasAsset atlas = (SpriteAtlasAsset)asset;
        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        SpriteAtlasSource cooked = new SpriteAtlasSource
        {
            TextureId = atlas.Texture,
            PixelsPerUnit = (atlas.PixelsPerUnit > 0.0f) ? atlas.PixelsPerUnit : 100.0f,
            Clips = atlas.Clips,
        };

        if (atlas.FileName.Value.Length != 0)
        {
            Result<string> text = AssetSource.ReadText(context, atlas.FileName.Value);
            if (!text.IsOk)
            {
                return Result.Fail(text.Error);
            }

            Result<CocosSpriteSheet> sheet = CocosSpriteSheet.Read(text.Value);
            if (!sheet.IsOk)
            {
                return Result.Fail(sheet.Error);
            }

            cooked.SheetWidth = sheet.Value.Width;
            cooked.SheetHeight = sheet.Value.Height;
            cooked.Frames = sheet.Value.Frames;
        }

        return context.Output.WriteObject(cooked);
    }
}
