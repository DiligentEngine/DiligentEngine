using System;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// The disclosure chevron: the triangle that says whether something is open, pointing right when
// closed and down when open. An expander's header and a tree's rows draw the same one.
//
// The Beef wrote this as one free function, DrawDisclosure, in a `static {}` block. C# has no
// free functions, so it is Disclosure.Draw, which is the same name said once instead of twice.

public static class Disclosure
{
    /// Draws the chevron centred in `area`, as large as fits up to 8 pixels across; closed, it
    /// points toward the inline end, which is the left in right to left.
    public static void Draw(DrawContext ctx, Rect area, bool open, Color color, bool rightToLeft)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        // Half its size.
        float s = MathF.Min(4.0f, MathF.Min(area.Width, area.Height) * 0.4f);
        float cx = area.X + (area.Width * 0.5f);
        float cy = area.Y + (area.Height * 0.5f);

        PathBuilder builder = new PathBuilder();
        if (open)
        {
            builder.MoveTo(cx - s, cy - (s * 0.5f));
            builder.LineTo(cx + s, cy - (s * 0.5f));
            builder.LineTo(cx, cy + (s * 0.75f));
        }
        else
        {
            float way = rightToLeft ? -1.0f : 1.0f;
            builder.MoveTo(cx - (way * s * 0.5f), cy - s);
            builder.LineTo(cx + (way * s * 0.75f), cy);
            builder.LineTo(cx - (way * s * 0.5f), cy + s);
        }

        builder.Close();
        ctx.VG.FillPath(builder.ToPath(), color);
    }
}
