using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

namespace Diligent.Sprites;

/// One named picture on a sheet. Its rectangle is where it lies on the sheet in pixels, top left
/// origin, and its width and height are the picture's own; a rotated frame is stored turned a
/// quarter clockwise, so it covers height by width on the sheet. A trimmed frame lost its
/// transparent border: its source size is the picture before trimming, and its offset is how far
/// the kept rectangle's centre lies from the source's centre, in pixels with y up.
[Serialized]
[Reflect]
public sealed partial class SpriteFrame
{
    public string Name = string.Empty;

    [DisplayName("X")]
    public int X;

    [DisplayName("Y")]
    public int Y;

    public int Width;

    public int Height;

    /// The kept rectangle's centre from the untrimmed picture's centre, y up.
    [DisplayName("Trim Offset")]
    public Float2 Offset = new Float2(0.0f, 0.0f);

    [DisplayName("Source Width")]
    public int SourceWidth;

    [DisplayName("Source Height")]
    public int SourceHeight;

    /// Stored turned a quarter clockwise on the sheet.
    public bool Rotated;

    public SpriteFrame()
    {
    }

    public SpriteFrame(string name, int x, int y, int width, int height)
    {
        Name = name;
        X = x;
        Y = y;
        Width = width;
        Height = height;
        SourceWidth = width;
        SourceHeight = height;
    }
}
