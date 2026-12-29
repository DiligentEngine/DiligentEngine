using System;
using Diligent.Core;
using Diligent.Imaging;
using static Diligent.Core.Math;

namespace Diligent.GUI;

// ImageDrawable: draws an image, or a region of one (a sprite), stretched to fill the destination
// rect, with a tint; maps to VG's DrawImage. SpriteClipDrawable plays a sprite atlas's clip. The
// image is owned elsewhere, by a theme, an atlas or a resource provider, and borrowed here.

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

    public ImageDrawable(SpriteImage sprite)
    {
        Image = sprite.Sheet;
        Region = sprite.Region;
        FrameSize = sprite.FrameSize;
        FrameOffset = sprite.FrameOffset;
    }

    /// Borrowed; it must outlive the drawable.
    public ImageData? Image { get; set; }

    public Color Tint { get; set; } = Color.White;

    /// The part of Image to draw, and the frame it sits in (a sprite); empty: all of Image.
    public Rectangle Region { get; set; }

    public Float2 FrameSize { get; set; }

    public Float2 FrameOffset { get; set; }

    public override Float2? IntrinsicSize => (Image == null) ? null : Sprite.Size;

    private SpriteImage Sprite => new SpriteImage
    {
        Sheet = Image,
        Region = Region,
        FrameSize = FrameSize,
        FrameOffset = FrameOffset,
    };

    public override void Draw(DrawContext ctx, Rect dest)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        DrawSprite(ctx, Sprite, dest, Tint);
    }

    public override void DrawTinted(DrawContext ctx, Rect dest, Color tint)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        DrawSprite(ctx, Sprite, dest,
            new Color(Tint.R * tint.R, Tint.G * tint.G, Tint.B * tint.B, Tint.A * tint.A));
    }

    /// Draws `sprite` into `dest`, the whole frame stretched to it (a trimmed frame's region placed
    /// in it as it was cut), multiplied by `tint`.
    public static void DrawSprite(DrawContext ctx, SpriteImage sprite, Rect dest, Color tint)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if (sprite.Sheet == null)
        {
            return;
        }

        Rectangle region = ((sprite.Region.Width > 0.0f) && (sprite.Region.Height > 0.0f))
            ? sprite.Region
            : new Rectangle(0.0f, 0.0f, sprite.Sheet.Width, sprite.Sheet.Height);
        Float2 frame = sprite.Size;
        if ((frame.X <= 0.0f) || (frame.Y <= 0.0f))
        {
            return;
        }

        float sx = dest.Width / frame.X;
        float sy = dest.Height / frame.Y;
        bool trimmed = (sprite.FrameSize.X > 0.0f) && (sprite.FrameSize.Y > 0.0f);
        Rectangle at = trimmed
            ? new Rectangle(dest.X + (sprite.FrameOffset.X * sx), dest.Y + (sprite.FrameOffset.Y * sy),
                region.Width * sx, region.Height * sy)
            : dest.ToRectangle();
        ctx.VG.DrawImage(sprite.Sheet, at, region, tint);
    }
}

/// A sprite atlas's clip, played on the GUI's clock: its frames in turn, each held its time, round
/// and round or once, ending on the last. Advance moves it on; the widget that shows it calls that
/// each frame while IsAnimated.
public sealed class SpriteClipDrawable : Drawable
{
    private readonly SpriteClipImage m_clip;
    private float m_time;
    private int m_frame;
    private bool m_finished;

    public SpriteClipDrawable(SpriteClipImage clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        m_clip = clip;
    }

    public int CurrentFrame => m_frame;

    /// The first frame's size: a clip whose frames differ in size keeps one box.
    public override Float2? IntrinsicSize => (m_clip.Frames.Count == 0) ? null : m_clip.Frames[0].Size;

    public override bool IsAnimated => (m_clip.Frames.Count > 1) && !m_finished;

    public override void Draw(DrawContext ctx, Rect dest) => DrawTinted(ctx, dest, Color.White);

    public override void DrawTinted(DrawContext ctx, Rect dest, Color tint)
    {
        if (m_clip.Frames.Count != 0)
        {
            ImageDrawable.DrawSprite(ctx, m_clip.Frames[m_frame], dest, tint);
        }
    }

    public override bool Advance(TimeSpan elapsed)
    {
        if (!IsAnimated)
        {
            return false;
        }

        float hold = Max(m_clip.SecondsPerFrame, 0.001f);
        m_time += (float)elapsed.TotalSeconds;
        int count = m_clip.Frames.Count;
        int frame = (int)(m_time / hold);
        if (frame >= count)
        {
            if (m_clip.Loop)
            {
                float length = hold * count;
                m_time -= length * Floor(m_time / length);
                frame = System.Math.Min((int)(m_time / hold), count - 1);
            }
            else
            {
                frame = count - 1;
                m_finished = true;
            }
        }

        bool changed = frame != m_frame;
        m_frame = frame;
        return changed;
    }
}
