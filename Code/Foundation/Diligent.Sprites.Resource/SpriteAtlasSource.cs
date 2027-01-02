namespace Diligent.Sprites.Resource;

using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

/// The cooked atlas: the sheet's texture by id, its size and scale, its frames and its clips.
[Serialized(1)]
public sealed partial class SpriteAtlasSource
{
    public Guid TextureId = Guid.Empty;

    /// Nought when unknown, which the runtime atlas then takes from its texture.
    public int SheetWidth;
    public int SheetHeight;

    public float PixelsPerUnit = 100.0f;

    public List<SpriteFrame> Frames = [];

    public List<SpriteClip> Clips = [];
}
