using System;
using Diligent.Core;

namespace Diligent.Sprites;

/// What a frame draws as: a quad of `Size` world units whose centre lies `Offset` from the
/// entity along the quad's right and up, and the part of the sheet it samples, as an origin and
/// an extent in nought to one with v down. `Rotated` says the sheet holds the picture turned a
/// quarter clockwise, which the sampling turns back.
public struct SpriteFrameQuad
{
    public Float2 Size;
    public Float2 Offset;
    public Float4 UvRect;
    public bool Rotated;

    /// A frame of a `sheetWidth` by `sheetHeight` sheet at `pixelsPerUnit`, scaled by `scale`,
    /// with the entity at `pivot` of the untrimmed picture: (0, 0) its bottom left, (0.5, 0) its
    /// bottom centre. A trimmed frame's quad covers only what was kept, placed where it lay in the
    /// picture, so the entity stays at the same point of every frame of a clip.
    public static SpriteFrameQuad Of(SpriteFrame frame, int sheetWidth, int sheetHeight,
        float pixelsPerUnit, Float2 pivot, Float2 scale)
    {
        ArgumentNullException.ThrowIfNull(frame);

        float unit = (pixelsPerUnit > 0.0f) ? 1.0f / pixelsPerUnit : 1.0f;
        float sourceWidth = (frame.SourceWidth > 0) ? frame.SourceWidth : frame.Width;
        float sourceHeight = (frame.SourceHeight > 0) ? frame.SourceHeight : frame.Height;

        // The kept rectangle's centre from the pivot, in pixels: from the picture's bottom left
        // it is half the picture and the trim offset.
        float centreX = (0.5f * sourceWidth) + frame.Offset.X - (pivot.X * sourceWidth);
        float centreY = (0.5f * sourceHeight) + frame.Offset.Y - (pivot.Y * sourceHeight);

        int sheetSpanX = frame.Rotated ? frame.Height : frame.Width;
        int sheetSpanY = frame.Rotated ? frame.Width : frame.Height;
        float inverseWidth = (sheetWidth > 0) ? 1.0f / sheetWidth : 0.0f;
        float inverseHeight = (sheetHeight > 0) ? 1.0f / sheetHeight : 0.0f;
        return new SpriteFrameQuad
        {
            Size = new Float2(frame.Width * unit * scale.X, frame.Height * unit * scale.Y),
            Offset = new Float2(centreX * unit * scale.X, centreY * unit * scale.Y),
            UvRect = new Float4(frame.X * inverseWidth, frame.Y * inverseHeight,
                sheetSpanX * inverseWidth, sheetSpanY * inverseHeight),
            Rotated = frame.Rotated,
        };
    }

    /// A whole picture of `size` world units, with the entity at `pivot` of it.
    public static Float2 PivotOffset(Float2 size, Float2 pivot) =>
        new Float2((0.5f - pivot.X) * size.X, (0.5f - pivot.Y) * size.Y);
}
