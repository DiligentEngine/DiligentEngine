using System;
using Diligent.Core;
using Diligent.Imaging;

namespace Diligent.GUI;

// ImageDrawable: draws an image stretched to fill the destination rect, with a tint; maps to VG's
// DrawImage. The image is owned elsewhere, by a theme, an atlas or a resource provider, and
// borrowed here.

public sealed class ImageDrawable : Drawable
{
    public ImageDrawable()
    {
    }

    public ImageDrawable(ImageData? image)
    {
        Image = image;
    }

    public ImageDrawable(ImageData? image, Color tint)
    {
        Image = image;
        Tint = tint;
    }

    /// Borrowed; it must outlive the drawable.
    public ImageData? Image { get; set; }

    public Color Tint { get; set; } = Color.White;

    public override Float2? IntrinsicSize =>
        (Image == null) ? null : new Float2(Image.Width, Image.Height);

    public override void Draw(DrawContext ctx, Rect dest)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (Image == null)
        {
            return;
        }

        ctx.VG.DrawImage(Image, dest.ToRectangle(),
            new Rectangle(0.0f, 0.0f, Image.Width, Image.Height), Tint);
    }

    public override void DrawTinted(DrawContext ctx, Rect dest, Color tint)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (Image == null)
        {
            return;
        }

        Color t = new Color(Tint.R * tint.R, Tint.G * tint.G, Tint.B * tint.B, Tint.A * tint.A);
        ctx.VG.DrawImage(Image, dest.ToRectangle(),
            new Rectangle(0.0f, 0.0f, Image.Width, Image.Height), t);
    }
}
