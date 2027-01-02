using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Pipeline.Core;
using Diligent.Sprites.Resource;

namespace Diligent.Sprites.Pipeline;

/// Cooks an atlas from the asset alone: its frames, texture, scale and clips. It reads no file, so a
/// sheet made in the editor cooks as an imported one does. The one exception is an atlas saved
/// before atlases held their frames, whose frames are read from the file it names, in memory: a
/// cook never writes a source.
public sealed class SpriteAtlasAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(SpriteAtlasAsset);

    public Type ProductType => typeof(SpriteAtlasSource);

    /// No texture, two clips of one name, a clip with no frames, or a clip naming a frame the sheet
    /// lacks: each cooks, and each is almost always a slip.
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

        // An atlas whose frames are still in its file is checked once it holds them.
        if (!atlas.HasOwnFrames)
        {
            return;
        }

        HashSet<string> frames = new HashSet<string>(StringComparer.Ordinal);
        foreach (SpriteFrame frame in atlas.Frames.Items)
        {
            _ = frames.Add(frame.Name);
        }

        foreach (SpriteClip clip in atlas.Clips)
        {
            foreach (string frame in clip.Frames)
            {
                if (!frames.Contains(frame))
                {
                    outWarnings.Add(string.Create(CultureInfo.InvariantCulture,
                        $"sprite clip '{clip.Name}' names frame '{frame}', which the sheet lacks"));
                    break;
                }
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
            SheetWidth = atlas.SheetWidth,
            SheetHeight = atlas.SheetHeight,
            Frames = atlas.Frames.Items,
        };

        if (!atlas.HasOwnFrames)
        {
            Result<PropertyListSpriteSheet> sheet = ReadSheet(atlas, context);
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

    /// The sheet the file an atlas names holds, read through the build's sources.
    public static Result<PropertyListSpriteSheet> ReadSheet(SpriteAtlasAsset atlas,
        AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        Result<string> text = AssetSource.ReadText(context, atlas.FileName.Value);
        return text.IsOk
            ? PropertyListSpriteSheet.Read(text.Value)
            : Result<PropertyListSpriteSheet>.Fail(text.Error);
    }
}
