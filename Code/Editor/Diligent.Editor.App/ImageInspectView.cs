namespace Diligent.Editor.App;

using System;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Image;

// The picture the image pages show (Texture, Image, Heightfield, Fonts), where they had a fitted
// image and nothing more (no zoom, pan, channels, checkerboard or pixel readout). The picture sits on
// a checkerboard so alpha shows; the wheel zooms about the pointer, a drag (left or middle) pans, a
// double click fits it again. It fits the view until the user zooms or pans, and again whenever the
// picture's size changes. A channel (red, green, blue or alpha) shows on its own as grey, and the
// colour channels without alpha as opaque. The pixel under the pointer is told, its position and its
// RGBA8 value, so a page can say it.
//
// It holds its own copy of the pixels (RGBA8; another format shows its picture but no readout or
// channels), so a page reading its asset again just gives it the new one.

public enum ImageChannel : byte
{
    /// As it is, alpha over the checkerboard.
    All,

    /// The colour channels, opaque.
    Rgb,
    Red,
    Green,
    Blue,
    Alpha,
}

/// A pixel's RGBA8 value.
public readonly struct ImagePixel
{
    public ImagePixel(byte r, byte g, byte b, byte a)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    public byte R { get; }

    public byte G { get; }

    public byte B { get; }

    public byte A { get; }
}

[GuiReflect]
public partial class ImageInspectView : UIWidget
{
    public const float MinZoom = 1.0f / 64.0f;

    public const float MaxZoom = 64.0f;

    /// A checkerboard square, in view pixels.
    private const float Cell = 10.0f;

    /// One wheel notch's zoom.
    private const float WheelStep = 1.25f;

    /// Null: no picture. Each picture a new object, never one written over: the renderer's texture
    /// cache keys on an image's identity, so a picture written into the last one's (a font rebaked, a
    /// channel picked) would draw the old texture.
    private Diligent.Image.Image? m_pixels;

    /// m_pixels as a channel shows it (not All).
    private Diligent.Image.Image? m_channelPixels;

    private bool m_channelStale = true;

    private ImageChannel m_channel = ImageChannel.All;

    private float m_zoom = 1.0f;

    private Float2 m_origin = Float2.Zero;

    /// The view's, at the last layout.
    private Float2 m_size = Float2.Zero;

    private bool m_panning;

    private Float2 m_panFrom = Float2.Zero;

    private Float2 m_panOrigin = Float2.Zero;

    private int m_hoverX = -1;

    private int m_hoverY = -1;

    public ImageInspectView() => AddClass("image-inspect");

    /// Told the pixel under the pointer as it moves (x &lt; 0: none).
    public System.Action<int, int>? OnHover { get; set; }

    /// Told when the zoom changed.
    public System.Action? OnZoomChanged { get; set; }

    public bool HasImage => (m_pixels != null) && (m_pixels.Width > 0) && (m_pixels.Height > 0);

    public Diligent.Image.Image? Pixels => m_pixels;

    public ImageChannel Channel => m_channel;

    public float Zoom => m_zoom;

    public bool Fitting { get; private set; } = true;

    /// Where the picture's top left corner is, in the view's space.
    public Float2 Origin => m_origin;

    public override Cursor CursorNow => m_panning ? Cursor.Grabbing : base.CursorNow;

    /// Shows `pixels` (taken: its own from now on); fitted again when its size differs from the last
    /// one's.
    public void SetImage(Diligent.Image.Image pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        bool resized = (m_pixels == null) || (pixels.Width != m_pixels.Width)
            || (pixels.Height != m_pixels.Height);
        m_pixels = pixels;
        m_channelStale = true;
        if (resized)
        {
            Fitting = true;
        }

        if (Fitting)
        {
            Fit();
        }

        Invalidate();
    }

    /// Shows nothing (an asset with no picture yet).
    public void ClearImage()
    {
        m_pixels = null;
        m_channelPixels = null;
        m_channelStale = true;
        Fitting = true;
        Invalidate();
    }

    public void SetChannel(ImageChannel channel)
    {
        if (channel == m_channel)
        {
            return;
        }

        m_channel = channel;
        m_channelStale = true;
        Invalidate();
    }

    /// The whole picture in the view, centred, as large as fits.
    public void Fit()
    {
        Fitting = true;
        if (!HasImage || (m_size.X <= 0.0f) || (m_size.Y <= 0.0f))
        {
            return;
        }

        float w = m_pixels!.Width;
        float h = m_pixels.Height;
        m_zoom = System.Math.Clamp(System.Math.Min(m_size.X / w, m_size.Y / h), MinZoom,
            MaxZoom);
        m_origin = new Float2(0.5f * (m_size.X - (w * m_zoom)),
            0.5f * (m_size.Y - (h * m_zoom)));
        ZoomChanged();
    }

    /// One picture pixel to one view pixel, about the view's middle.
    public void ActualSize() =>
        ZoomAbout(1.0f, new Float2(0.5f * m_size.X, 0.5f * m_size.Y));

    /// `zoom` (clamped), keeping the picture's point under `local` where it is.
    public void ZoomAbout(float zoom, Float2 local)
    {
        float clamped = System.Math.Clamp(zoom, MinZoom, MaxZoom);

        // The picture's point under `local` stays under it.
        Float2 at = new Float2((local.X - m_origin.X) / m_zoom,
            (local.Y - m_origin.Y) / m_zoom);
        m_zoom = clamped;
        m_origin = new Float2(local.X - (at.X * m_zoom), local.Y - (at.Y * m_zoom));
        Fitting = false;
        ZoomChanged();
    }

    /// The picture's pixel at `local` (the view's space); false off the picture.
    public bool PixelAt(Float2 local, out int x, out int y)
    {
        x = -1;
        y = -1;
        if (!HasImage || (m_zoom <= 0.0f))
        {
            return false;
        }

        float px = (local.X - m_origin.X) / m_zoom;
        float py = (local.Y - m_origin.Y) / m_zoom;
        if ((px < 0.0f) || (py < 0.0f) || (px >= m_pixels!.Width) || (py >= m_pixels.Height))
        {
            return false;
        }

        x = (int)px;
        y = (int)py;
        return true;
    }

    /// Its RGBA8 value; false when there is none (off the picture, not RGBA8).
    public bool ValueAt(int x, int y, out ImagePixel outValue)
    {
        outValue = default;
        if (!HasImage || (m_pixels!.Format != PixelFormat.RGBA8) || (x < 0) || (y < 0)
            || ((uint)x >= m_pixels.Width) || ((uint)y >= m_pixels.Height))
        {
            return false;
        }

        Span<byte> data = m_pixels.PixelData;
        int at = (((y * (int)m_pixels.Width) + x) * 4);
        if ((at + 3) >= data.Length)
        {
            return false;
        }

        outValue = new ImagePixel(data[at], data[at + 1], data[at + 2], data[at + 3]);
        return true;
    }

    public void WheelAt(Float2 local, float steps)
    {
        ZoomAbout(m_zoom * MathF.Pow(WheelStep, steps), local);
        Hover(local);
    }

    public void DragBy(Float2 from, Float2 to)
    {
        m_origin = new Float2(m_origin.X + to.X - from.X, m_origin.Y + to.Y - from.Y);
        Fitting = false;
        Invalidate();
    }

    public override Float2 MeasureContent(Float2 available) => new Float2(64.0f, 64.0f);

    public override void OnLayout()
    {
        base.OnLayout();
        Float2 size = new Float2(Width, Height);
        if ((size.X != m_size.X) || (size.Y != m_size.Y))
        {
            // Resized: a fitted picture fits again; else it keeps its middle where it was.
            Float2 shift = new Float2(0.5f * (size.X - m_size.X), 0.5f * (size.Y - m_size.Y));
            m_size = size;
            if (Fitting)
            {
                Fit();
            }
            else
            {
                m_origin = new Float2(m_origin.X + shift.X, m_origin.Y + shift.Y);
            }
        }
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        base.OnDraw(ctx, localBounds);
        ImageData? shown = Shown();
        if (shown == null)
        {
            return;
        }

        ctx.PushClip(localBounds);
        try
        {
            float w = m_pixels!.Width * m_zoom;
            float h = m_pixels.Height * m_zoom;
            Rect picture = new Rect(localBounds.X + m_origin.X, localBounds.Y + m_origin.Y, w,
                h);

            // The checkerboard under it, where alpha can show through: the view's own background
            // with every other square in the text's colour, faint, so it follows the theme.
            if (m_channel == ImageChannel.All)
            {
                float left = System.Math.Max(picture.X, localBounds.X);
                float top = System.Math.Max(picture.Y, localBounds.Y);
                float right = System.Math.Min(picture.X + w,
                    localBounds.X + localBounds.Width);
                float bottom = System.Math.Min(picture.Y + h,
                    localBounds.Y + localBounds.Height);
                Color ink = TextColor;
                ink.A *= 0.08f;
                int firstColumn = (int)MathF.Floor((left - picture.X) / Cell);
                int firstRow = (int)MathF.Floor((top - picture.Y) / Cell);
                for (int row = firstRow; (picture.Y + (row * Cell)) < bottom; row++)
                {
                    for (int column = firstColumn; (picture.X + (column * Cell)) < right;
                        column++)
                    {
                        if (((row + column) & 1) == 0)
                        {
                            continue;
                        }

                        float x0 = System.Math.Max(picture.X + (column * Cell), left);
                        float y0 = System.Math.Max(picture.Y + (row * Cell), top);
                        float x1 = System.Math.Min(picture.X + ((column + 1) * Cell), right);
                        float y1 = System.Math.Min(picture.Y + ((row + 1) * Cell), bottom);
                        ctx.VG.FillRect(new Rectangle(x0, y0, x1 - x0, y1 - y0), ink);
                    }
                }
            }

            ctx.VG.DrawImage(shown, picture.ToRectangle(),
                new Rectangle(0.0f, 0.0f, shown.Width, shown.Height), Color.White);
        }
        finally
        {
            ctx.PopClip();
        }
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if ((e.Button != MouseButton.Left) && (e.Button != MouseButton.Middle))
        {
            return;
        }

        e.Handled = true;
        if ((e.Button == MouseButton.Left) && (e.ClickCount == 2))
        {
            Fit();
            return;
        }

        m_panning = true;
        m_panFrom = ConvertToNodeSpace(e.Position);
        m_panOrigin = m_origin;
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        Float2 local = ConvertToNodeSpace(e.Position);
        if (m_panning)
        {
            m_origin = new Float2(m_panOrigin.X + local.X - m_panFrom.X,
                m_panOrigin.Y + local.Y - m_panFrom.Y);
            Fitting = false;
            Invalidate();
        }

        Hover(local);
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (m_panning && ((e.Button == MouseButton.Left) || (e.Button == MouseButton.Middle)))
        {
            m_panning = false;
            e.Handled = true;
        }
    }

    protected override void OnMouseLeave(MouseEvent e)
    {
        if ((m_hoverX >= 0) && !m_panning)
        {
            m_hoverX = -1;
            m_hoverY = -1;
            OnHover?.Invoke(-1, -1);
        }
    }

    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        float steps = (e.Delta.Y != 0.0f) ? e.Delta.Y : e.Delta.X;
        if ((steps == 0.0f) || !HasImage)
        {
            return;
        }

        e.Handled = true;
        WheelAt(ConvertToNodeSpace(e.Position), steps);
    }

    protected override void OnPointerCancel(MouseEvent e) => m_panning = false;

    /// The picture as the channel shows it, made again when the channel or the pixels change.
    private Diligent.Image.Image? Shown()
    {
        if (!HasImage)
        {
            return null;
        }

        if ((m_channel == ImageChannel.All) || (m_pixels!.Format != PixelFormat.RGBA8))
        {
            return m_pixels;
        }

        if (m_channelStale)
        {
            m_channelPixels = new Diligent.Image.Image(m_pixels.Width, m_pixels.Height,
                PixelFormat.RGBA8, m_pixels.PixelData);
            Span<byte> data = m_channelPixels.PixelData;
            for (int i = 0; (i + 3) < data.Length; i += 4)
            {
                if (m_channel == ImageChannel.Rgb)
                {
                    data[i + 3] = 255;
                    continue;
                }

                int from = (m_channel == ImageChannel.Red)
                    ? 0
                    : ((m_channel == ImageChannel.Green)
                        ? 1
                        : ((m_channel == ImageChannel.Blue) ? 2 : 3));
                byte value = data[i + from];
                data[i] = value;
                data[i + 1] = value;
                data[i + 2] = value;
                data[i + 3] = 255;
            }

            m_channelStale = false;
        }

        return m_channelPixels;
    }

    private void Hover(Float2 local)
    {
        if (!PixelAt(local, out int x, out int y))
        {
            x = -1;
            y = -1;
        }

        if ((x == m_hoverX) && (y == m_hoverY))
        {
            return;
        }

        m_hoverX = x;
        m_hoverY = y;
        OnHover?.Invoke(x, y);
    }

    private void ZoomChanged()
    {
        Invalidate();
        OnZoomChanged?.Invoke();
    }
}

/// The picture of an image page's markup, bound: the view in `image-stage`, Fit (`image-fit`), 1:1
/// (`image-actual`), the zoom (`image-zoom`), the channel (`image-channel`, in ImageChannel's order),
/// the pixel under the pointer (`image-readout`), and what shows when there is no picture
/// (`image-empty`, its words `image-empty-text`).
public sealed class ImagePreview
{
    // The markup's: the tree holds them.
    private readonly Node? m_stage;
    private readonly Node? m_empty;
    private readonly Label? m_emptyText;
    private readonly Label? m_zoom;
    private readonly Label? m_readout;
    private readonly ComboBox? m_channel;

    /// What the readout says of a pixel in place of its RGBA8 value; null: the value.
    private System.Action<int, int, StringBuilder>? m_describe;

    /// The picture bound to `root`'s parts; `root` is borrowed.
    public ImagePreview(Node root)
    {
        ArgumentNullException.ThrowIfNull(root);
        View = new ImageInspectView();
        m_stage = root.FindElement("image-stage");
        m_stage?.AddChild(View);
        m_empty = root.FindElement("image-empty");
        m_emptyText = root.FindElement("image-empty-text") as Label;
        m_zoom = root.FindElement("image-zoom") as Label;
        m_readout = root.FindElement("image-readout") as Label;
        m_channel = root.FindElement("image-channel") as ComboBox;
        if (root.FindElement("image-fit") is ButtonBase fit)
        {
            fit.SetOnClick(View.Fit);
        }

        if (root.FindElement("image-actual") is ButtonBase actual)
        {
            actual.SetOnClick(View.ActualSize);
        }

        m_channel?.SetOnSelectionChanged(index =>
        {
            if ((index >= 0) && (index <= (int)ImageChannel.Alpha))
            {
                View.SetChannel((ImageChannel)index);
            }
        });

        View.OnZoomChanged = ShowZoom;
        View.OnHover = ShowPixel;
        ShowNone();
    }

    public ImageInspectView View { get; }

    public string ZoomText => (m_zoom != null) ? m_zoom.Text : string.Empty;

    public string Readout => (m_readout != null) ? m_readout.Text : string.Empty;

    /// A picture's pixel value as a readout says it, "x 12  y 40  ·  R 255 G 128 B 0 A 255",
    /// appended; nothing for x &lt; 0.
    public static void DescribePixel(int x, int y, ImagePixel? value, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);
        if ((x < 0) || (y < 0))
        {
            return;
        }

        if (value == null)
        {
            _ = outText.Append(CultureInfo.InvariantCulture, $"x {x}  y {y}");
        }
        else
        {
            ImagePixel pixel = value.Value;
            _ = outText.Append(CultureInfo.InvariantCulture,
                $"x {x}  y {y}  ·  R {pixel.R} G {pixel.G} B {pixel.B} A {pixel.A}");
        }
    }

    /// Shows `pixels` (taken).
    public void Show(Diligent.Image.Image pixels)
    {
        View.SetImage(pixels);
        if (m_stage != null)
        {
            m_stage.Displayed = true;
        }

        if (m_empty != null)
        {
            m_empty.Displayed = false;
        }

        ShowZoom();
    }

    /// Shows no picture, `why` in its place (empty: the markup's words).
    public void ShowNone(string why = "")
    {
        View.ClearImage();
        if (m_stage != null)
        {
            m_stage.Displayed = false;
        }

        if (m_empty != null)
        {
            m_empty.Displayed = true;
        }

        if ((m_emptyText != null) && (why.Length > 0))
        {
            m_emptyText.Text = why;
        }

        ShowPixel(-1, -1);
    }

    /// What the readout says of pixel (x, y), in place of its RGBA8 value: a page whose picture
    /// stands for something else (a heightfield's heights) says that.
    public void SetDescribe(System.Action<int, int, StringBuilder>? describe) =>
        m_describe = describe;

    private void ShowZoom()
    {
        if (m_zoom != null)
        {
            m_zoom.Text = string.Create(CultureInfo.InvariantCulture,
                $"{(int)((View.Zoom * 100.0f) + 0.5f)}%");
        }
    }

    private void ShowPixel(int x, int y)
    {
        if (m_readout == null)
        {
            return;
        }

        StringBuilder text = new StringBuilder();
        if (m_describe != null)
        {
            if (x >= 0)
            {
                m_describe(x, y, text);
            }
        }
        else
        {
            bool known = View.ValueAt(x, y, out ImagePixel value);
            DescribePixel(x, y, known ? value : null, text);
        }

        m_readout.Text = text.ToString();
    }
}
