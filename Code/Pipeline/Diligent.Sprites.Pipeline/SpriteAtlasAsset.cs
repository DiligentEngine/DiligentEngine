using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Sprites.Pipeline;

/// A sprite sheet: its file is the cocos2d property list naming the frames, which the cook reads,
/// and what is authored here is the texture the frames lie on, the scale they draw at and the
/// clips that play them. A reimported list changes the frames and keeps the clips.
[Category("Rendering")]
[DisplayName("Sprite Atlas")]
[Serialized]
public sealed partial class SpriteAtlasAsset : Asset
{
    /// The sheet's texture asset.
    public Guid Texture = Guid.Empty;

    /// How many of the sheet's pixels make one world unit.
    [DisplayName("Pixels per Unit")]
    public float PixelsPerUnit = 100.0f;

    public List<SpriteClip> Clips = [];
}
