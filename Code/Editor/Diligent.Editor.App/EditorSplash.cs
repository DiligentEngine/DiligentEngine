using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.Fonts.TrueType;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Shell;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

/// What the editor shows from launch until its main window is ready. Startup runs on the main thread
/// with nothing drawn (the graphics device, the shader compiles, the fonts, the project and its
/// pages), and the editor's own interface cannot draw until its shaders exist, so the splash is drawn
/// on the CPU into a software window (WindowSettings.SoftwareSurface, IWindow.PresentPixels), opened
/// before there is a graphics device: the engine's logo, a line saying what startup is doing, a
/// progress bar and the version. Each Step redraws it and pumps the window events so the window stays
/// responsive. Closed when the main window shows. It draws at the display's scale (a 175% display
/// gets a splash 1.75 times the size, its text rasterized at that size and its logo from a picture
/// big enough), so it is sharp and not small.
///
/// The drawing is a plain RGBA buffer (Pixels), so a test checks it without a window.
public sealed class EditorSplash
{
    public const uint Width = 560;

    public const uint Height = 300;

    /// The engine's logo (mark and wordmark, for a dark background), relative to the data root: what
    /// a page's markup shows (`&lt;Image src="..."&gt;`, through the editor's resources). Its aspect is
    /// EditorLogoAspect. The branding files keep the names the data tree has.
    public const string EditorLogoPath = "Branding/diligent-logo.svg";

    /// The aspect of the logo at EditorLogoPath (width over height).
    public const float EditorLogoAspect = 885.0f / 200.0f;

    // The layout at 100%; Scaled takes each to the splash's scale.
    private const int Margin = 40;

    private const int LogoY = 84;

    private const int StatusBaseline = 236;

    private const int BarY = 254;

    private const int BarHeight = 4;

    private const int VersionFromBottom = 18;

    private const float FontSize = 15.0f;

    /// The 1x picture's width. The mark's wordmark sets it: 390 by 95 is the logo's own
    /// 822 by 200 at the splash's height, and a picture of another width is RESAMPLED to this,
    /// so a number that does not match the artwork stretches it.
    private const uint LogoWidth = 390;

    private const uint LogoHeight = 95;

    private static readonly Color Background =
        new Color(0x1F / 255.0f, 0x22 / 255.0f, 0x27 / 255.0f, 1.0f);

    private static readonly Color Border =
        new Color(0x3A / 255.0f, 0x3D / 255.0f, 0x42 / 255.0f, 1.0f);

    private static readonly Color Track =
        new Color(0x2E / 255.0f, 0x32 / 255.0f, 0x38 / 255.0f, 1.0f);

    private static readonly Color Accent =
        new Color(0xF5 / 255.0f, 0x8F / 255.0f, 0x42 / 255.0f, 1.0f);

    private static readonly Color TextInk = new Color(0.78f, 0.79f, 0.81f, 1.0f);

    private static readonly Color DimInk = new Color(0.50f, 0.51f, 0.53f, 1.0f);

    /// Borrowed; either may be null (a test draws without showing).
    private readonly IShell? m_shell;

    private readonly byte[] m_logo;

    private readonly uint m_logoWidth;

    private readonly uint m_logoHeight;

    private readonly TrueTypeFont? m_font;

    private readonly string m_version;

    private readonly byte[] m_pixels;

    private IWindow? m_window;

    private string m_status = string.Empty;

    private float m_progress;

    /// `scale` is the display's (1 at 100%): the splash is Width x Height times it. `logoRgba` is the
    /// logo at the size to draw (LoadLogo at `scale`, tightly packed RGBA), copied; `fontData` a
    /// TrueType face for the text. Either may be empty: the splash draws without it.
    public EditorSplash(IShell? shell, IWindow? window, ReadOnlySpan<byte> logoRgba,
        uint logoWidth, uint logoHeight, ReadOnlySpan<byte> fontData, string version, float scale)
    {
        m_shell = shell;
        m_window = window;
        m_version = version;
        Scale = System.Math.Max(scale, 1.0f);
        PixelWidth = (uint)((Width * Scale) + 0.5f);
        PixelHeight = (uint)((Height * Scale) + 0.5f);
        if ((logoWidth > 0) && (logoHeight > 0)
            && (logoRgba.Length >= (int)logoWidth * (int)logoHeight * 4))
        {
            m_logo = logoRgba[..((int)logoWidth * (int)logoHeight * 4)].ToArray();
            m_logoWidth = logoWidth;
            m_logoHeight = logoHeight;
        }
        else
        {
            m_logo = [];
        }

        if (!fontData.IsEmpty)
        {
            TrueTypeFont font = new TrueTypeFont();
            if (font.Initialize(fontData, FontSize * Scale) == Fonts.FontLoadResult.Success)
            {
                m_font = font;
            }
        }

        m_pixels = new byte[(int)PixelWidth * (int)PixelHeight * 4];
        Render();
    }

    /// The drawn image, PixelWidth x PixelHeight RGBA.
    public ReadOnlySpan<byte> Pixels => m_pixels;

    /// The drawn image's size: Width x Height at the scale, in pixels.
    public uint PixelWidth { get; }

    public uint PixelHeight { get; }

    public float Scale { get; }

    public string Status => m_status;

    public float Progress => m_progress;

    /// Opens the splash over a new software window of `shell` (after the main window: the shell's
    /// first window is its main one), with the logo from &lt;dataRoot&gt;/Branding and the text in the
    /// font at `fontPath`, else `embeddedFont` (the face built into the editor). Null when the window
    /// cannot open: the editor then starts without one.
    public static EditorSplash? Open(IShell shell, string dataRoot, string fontPath,
        ReadOnlySpan<byte> embeddedFont, string version)
    {
        ArgumentNullException.ThrowIfNull(shell);
        IWindowManager? windows = shell.WindowManager;
        if (windows == null)
        {
            return null;
        }

        WindowSettings settings = new WindowSettings
        {
            Title = EngineVersion.ProductName,
            Width = Width,
            Height = Height,
            Resizable = false,
            Borderless = true,
            SoftwareSurface = true,
        };
        if (!windows.CreateWindow(settings).TryGetValue(out IWindow? window)
            || (window == null))
        {
            return null;
        }

        _ = ApplyWindowIcon(window, dataRoot);

        // The display's scale (1.75 at 175%): the splash draws at it, and the window takes the size
        // that shows it pixel for pixel. A window already counted in units larger than its pixels
        // (macOS, Wayland) grows by the rest of the scale only; one that cannot say draws at 100%.
        float scale = System.Math.Max(window.ContentScale, 1.0f);
        if ((scale > 1.0f) && (window.Width > 0))
        {
            float density = (float)window.PixelWidth / window.Width;
            float units = scale / System.Math.Max(density, 1.0f);
            if (units > 1.0f)
            {
                uint width = (uint)((Width * units) + 0.5f);
                uint height = (uint)((Height * units) + 0.5f);

                // Grown about its middle, so it stays where the shell centred it.
                window.SetPosition(window.X - ((int)(width - window.Width) / 2),
                    window.Y - ((int)(height - window.Height) / 2));
                window.SetSize(width, height);
            }
        }

        Imaging.Image logo = new Imaging.Image();
        bool hasLogo = LoadLogo(dataRoot, scale, logo);
        List<byte> font = [];
        if (FileSystem.ReadFile(fontPath, font).IsError)
        {
            font.Clear();
            font.AddRange(embeddedFont);
        }

        return new EditorSplash(shell, window,
            hasLogo ? logo.PixelData : default,
            hasLogo ? logo.Width : 0,
            hasLogo ? logo.Height : 0,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(font), version, scale);
    }

    /// The splash's logo at `scale` (1 at 100%), from &lt;dataRoot&gt;/Branding: the 1x picture
    /// (diligent-logo-splash.png, 390 x 95) at 100%, else the 2x one
    /// (diligent-logo-splash@2x.png) resampled to the size the scale asks for, into `outImage`.
    /// False when the picture does not load.
    public static bool LoadLogo(string dataRoot, float scale, Imaging.Image outImage)
    {
        ArgumentNullException.ThrowIfNull(outImage);
        float s = System.Math.Max(scale, 1.0f);
        bool large = s > 1.0f;
        Imaging.Image picture = new Imaging.Image();
        string path = CorePath.Join(dataRoot, large
            ? "Branding/diligent-logo-splash@2x.png"
            : "Branding/diligent-logo-splash.png");
        if (ImageIO.LoadImage(path, picture).IsError
            || (picture.Format != PixelFormat.RGBA8))
        {
            return false;
        }

        uint width = (uint)((LogoWidth * s) + 0.5f);
        uint height = (uint)((LogoHeight * s) + 0.5f);
        if ((picture.Width == width) && (picture.Height == height))
        {
            outImage.ReplaceData(picture.Width, picture.Height, PixelFormat.RGBA8,
                picture.PixelData);
        }
        else
        {
            Resample(picture.PixelData.ToArray(), picture.Width, picture.Height, width,
                height, outImage);
        }

        return true;
    }

    /// The engine's icon on `window` (its title bar, the taskbar), from
    /// &lt;dataRoot&gt;/Branding/diligent-icon-&lt;size&gt;.png: 32 px at the normal scale, the larger
    /// sizes for scaled displays. False when none of them loads.
    public static bool ApplyWindowIcon(IWindow window, string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(window);

        // The first at the normal scale.
        List<WindowIconImage> icon = [];
        foreach (uint size in (uint[])[32, 64, 128, 256])
        {
            string path = CorePath.Join(dataRoot, string.Create(CultureInfo.InvariantCulture,
                $"Branding/diligent-icon-{size}.png"));
            Imaging.Image image = new Imaging.Image();
            if (ImageIO.LoadImage(path, image).IsOk && (image.Format == PixelFormat.RGBA8)
                && (image.Width == size))
            {
                icon.Add(new WindowIconImage(image.PixelData.ToArray(), image.Width,
                    image.Height));
            }
        }

        if (icon.Count == 0)
        {
            return false;
        }

        window.SetIcon(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(icon));
        return true;
    }

    /// Says what startup is doing, `progress` in 0 to 1, and shows it.
    public void Step(string status, float progress)
    {
        m_status = status;
        m_progress = System.Math.Clamp(progress, 0.0f, 1.0f);
        Render();
        _ = m_window?.PresentPixels(Pixels, PixelWidth, PixelHeight);

        // Startup holds the main thread: pump the window events here so the desktop does not take
        // the editor for hung while it starts.
        m_shell?.ProcessEvents();
    }

    /// Closes the window (the main window is up): the shell frees it at its next flush.
    public void Close()
    {
        if (m_window == null)
        {
            return;
        }

        if (m_shell?.WindowManager != null)
        {
            m_shell.WindowManager.DestroyWindow(m_window);
        }
        else
        {
            m_window.Close();
        }

        m_window = null;
    }

    /// Draws the current state into Pixels (Step does, then shows it).
    public void Render()
    {
        int w = (int)PixelWidth;
        int h = (int)PixelHeight;
        int border = System.Math.Max(1, Scaled(1));
        Fill(0, 0, w, h, Border);
        Fill(border, border, w - (2 * border), h - (2 * border), Background);

        // The logo, centred in the upper part.
        if (m_logo.Length > 0)
        {
            int x0 = (w - (int)m_logoWidth) / 2;
            int y0 = Scaled(LogoY);
            for (uint y = 0; y < m_logoHeight; y++)
            {
                for (uint x = 0; x < m_logoWidth; x++)
                {
                    int p = (((int)y * (int)m_logoWidth) + (int)x) * 4;
                    if (m_logo[p + 3] != 0)
                    {
                        Blend(x0 + (int)x, y0 + (int)y,
                            new Color(m_logo[p] / 255.0f, m_logo[p + 1] / 255.0f,
                                m_logo[p + 2] / 255.0f, 1.0f), m_logo[p + 3] / 255.0f);
                    }
                }
            }
        }

        // What startup is doing, the bar under it, and the version.
        int margin = Scaled(Margin);
        int barY = Scaled(BarY);
        int barHeight = System.Math.Max(1, Scaled(BarHeight));
        DrawText(m_status, margin, Scaled(StatusBaseline), TextInk);
        int barWidth = w - (2 * margin);
        Fill(margin, barY, barWidth, barHeight, Track);
        Fill(margin, barY, (int)((barWidth * m_progress) + 0.5f), barHeight, Accent);
        DrawText(m_version, w - margin, h - Scaled(VersionFromBottom), DimInk, true);
    }

    /// `src` (sw x sh straight RGBA) resampled to dw x dh into `outImage`: bilinear, in
    /// premultiplied alpha so the logo's edges do not take the colour of its transparent pixels.
    /// From the 2x picture to anything between 1x and 2x, so no step skips a source pixel.
    private static void Resample(byte[] src, uint sw, uint sh, uint dw, uint dh,
        Imaging.Image outImage)
    {
        byte[] output = new byte[(int)dw * (int)dh * 4];
        Span<float> value = stackalloc float[4];
        float Texel(int x, int y, int c)
        {
            int cx = System.Math.Clamp(x, 0, (int)sw - 1);
            int cy = System.Math.Clamp(y, 0, (int)sh - 1);
            int i = (((cy * (int)sw) + cx) * 4);
            float alpha = src[i + 3] / 255.0f;
            return (c == 3) ? alpha : (src[i + c] / 255.0f) * alpha;
        }

        for (uint y = 0; y < dh; y++)
        {
            float fy = (((y + 0.5f) * sh) / dh) - 0.5f;
            int y0 = (int)MathF.Floor(fy);
            float ty = fy - y0;
            for (uint x = 0; x < dw; x++)
            {
                float fx = (((x + 0.5f) * sw) / dw) - 0.5f;
                int x0 = (int)MathF.Floor(fx);
                float tx = fx - x0;
                for (int c = 0; c < 4; c++)
                {
                    float top = (Texel(x0, y0, c) * (1.0f - tx))
                        + (Texel(x0 + 1, y0, c) * tx);
                    float bottom = (Texel(x0, y0 + 1, c) * (1.0f - tx))
                        + (Texel(x0 + 1, y0 + 1, c) * tx);
                    value[c] = (top * (1.0f - ty)) + (bottom * ty);
                }

                int q = (((int)y * (int)dw) + (int)x) * 4;
                float alpha = value[3];
                for (int c = 0; c < 3; c++)
                {
                    output[q + c] = (byte)((System.Math.Clamp((alpha > 0.0f)
                        ? value[c] / alpha
                        : 0.0f, 0.0f, 1.0f) * 255.0f) + 0.5f);
                }

                output[q + 3] = (byte)((System.Math.Clamp(alpha, 0.0f, 1.0f) * 255.0f) + 0.5f);
            }
        }

        outImage.ReplaceData(dw, dh, PixelFormat.RGBA8, output);
    }

    private static byte Mix(byte under, float over, float alpha) =>
        (byte)((under * (1.0f - alpha)) + (over * 255.0f * alpha) + 0.5f);

    /// A length of the 100% layout at the splash's scale.
    private int Scaled(int length) => (int)((length * Scale) + 0.5f);

    private void Fill(int x, int y, int w, int h, Color color)
    {
        for (int row = System.Math.Max(0, y);
            row < System.Math.Min((int)PixelHeight, y + h); row++)
        {
            for (int col = System.Math.Max(0, x);
                col < System.Math.Min((int)PixelWidth, x + w); col++)
            {
                int p = (((row * (int)PixelWidth) + col) * 4);
                m_pixels[p] = (byte)((color.R * 255.0f) + 0.5f);
                m_pixels[p + 1] = (byte)((color.G * 255.0f) + 0.5f);
                m_pixels[p + 2] = (byte)((color.B * 255.0f) + 0.5f);
                m_pixels[p + 3] = 255;
            }
        }
    }

    private void Blend(int x, int y, Color color, float alpha)
    {
        if ((x < 0) || (y < 0) || (x >= (int)PixelWidth) || (y >= (int)PixelHeight))
        {
            return;
        }

        int p = (((y * (int)PixelWidth) + x) * 4);
        m_pixels[p] = Mix(m_pixels[p], color.R, alpha);
        m_pixels[p + 1] = Mix(m_pixels[p + 1], color.G, alpha);
        m_pixels[p + 2] = Mix(m_pixels[p + 2], color.B, alpha);
        m_pixels[p + 3] = 255;
    }

    private void DrawText(string text, int x, int baseline, Color color,
        bool alignRight = false)
    {
        if ((m_font == null) || (text.Length == 0))
        {
            return;
        }

        float pen = alignRight ? (x - (int)(m_font.MeasureString(text) + 0.5f)) : x;
        List<byte> coverage = [];
        int previous = 0;

        // The text's RUNES, as the Beef's DecodedChars gave: a surrogate pair is one codepoint.
        foreach (System.Text.Rune rune in text.EnumerateRunes())
        {
            int code = rune.Value;
            if (previous != 0)
            {
                pen += m_font.GetKerning(previous, code);
            }

            if (m_font.RasterizeGlyph(code, coverage, out int gw, out int gh, out int gx,
                out int gy))
            {
                int left = (int)(pen + 0.5f) + gx;
                for (int row = 0; row < gh; row++)
                {
                    for (int col = 0; col < gw; col++)
                    {
                        byte a = coverage[(row * gw) + col];
                        if (a != 0)
                        {
                            Blend(left + col, baseline + gy + row, color, a / 255.0f);
                        }
                    }
                }
            }

            pen += m_font.GetGlyphInfo(code).AdvanceWidth;
            previous = code;
        }
    }
}
