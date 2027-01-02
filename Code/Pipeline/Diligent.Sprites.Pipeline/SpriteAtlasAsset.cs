using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;

namespace Diligent.Sprites.Pipeline;

/// A sprite sheet: the texture its frames lie on, the frames themselves, the scale they draw at
/// and the clips that play them. The frames are the asset's own, in our format; an importer fills
/// them from a foreign sheet (FileName names it), and a reimport replaces them and keeps the rest.
/// A sheet with no FileName was made in the editor.
///
/// An atlas saved before atlases held their frames has a FileName and none (HasOwnFrames false):
/// a cook reads them from that file in memory, and a host that writes sources takes them into the
/// atlas when the project opens (IUpgradableAsset), its texture, clips and scale untouched.
[Category("Rendering")]
[DisplayName("Sprite Atlas")]
[Serialized]
public sealed partial class SpriteAtlasAsset : Asset, IUpgradableAsset
{
    /// The sheet's texture asset.
    public Guid Texture = Guid.Empty;

    /// How many of the sheet's pixels make one world unit.
    [DisplayName("Pixels per Unit")]
    public float PixelsPerUnit = 100.0f;

    public List<SpriteClip> Clips = [];

    /// Every frame, in order. Hidden from the generic property page, which would list hundreds of
    /// rows; sprite_atlas_read reports them.
    [Appended]
    [Hidden]
    public SpriteFrameList Frames = new SpriteFrameList();

    /// The sheet's size in pixels; nought when not known, which the runtime then takes from the
    /// texture.
    [Appended]
    [DisplayName("Sheet Width")]
    public int SheetWidth;

    [Appended]
    [DisplayName("Sheet Height")]
    public int SheetHeight;

    /// False for an atlas saved before atlases held their frames: it names a file and has none.
    public bool HasOwnFrames => (Frames.Items.Count != 0) || (FileName.Value.Length == 0);

    /// Takes a sheet's frames and size, keeping everything else.
    public void TakeSheet(PropertyListSpriteSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        Frames.Items = sheet.Frames;
        SheetWidth = sheet.Width;
        SheetHeight = sheet.Height;
    }

    public string UpgradeName => "sprite-atlas-frames";

    public bool NeedsUpgrade => !HasOwnFrames;

    /// Reads the frames and sheet size from the file the atlas names; nothing else changes.
    public Result Upgrade(IFileSystem sources)
    {
        Result<PropertyListSpriteSheet> sheet = SpriteAtlasAssetBuilder.ReadSheet(this,
            new AssetBuildContext { Sources = sources });
        if (!sheet.IsOk)
        {
            return Result.Fail(sheet.Error);
        }

        TakeSheet(sheet.Value);
        return Result.Ok;
    }
}
