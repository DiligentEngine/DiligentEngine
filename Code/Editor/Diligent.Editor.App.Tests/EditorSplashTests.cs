namespace Diligent.Editor.App.Tests;

using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Shell;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

/// The splash the editor shows while it starts (drawn on the CPU: its logo, its status line and
/// its progress bar), the logo the Welcome page shows, and the window icon, all from the
/// repository's branding files.
public class EditorSplashTests
{
    /// The bar's line at 100%, in the drawn image.
    private const uint BarY = 255;

    [Fact]
    public void TheLogoTheStatusLineAndTheProgressBarAreDrawnOnTheCpu()
    {
        byte[] font = TestPaths.FontBytes();
        Assert.NotEmpty(font);

        // A small stand-in logo: an opaque red block.
        byte[] logo = SolidRed(20, 10);
        EditorSplash splash = new EditorSplash(null, null, logo, 20, 10, font, "Version 0.1.0",
            1.0f);
        Assert.Equal((int)EditorSplash.Width * (int)EditorSplash.Height * 4, splash.Pixels.Length);
        Pixel background = At(splash, EditorSplash.Width / 2, 20);

        // The logo, centred near the top.
        Pixel logoPixel = At(splash, EditorSplash.Width / 2, 89);
        Assert.Equal(255, logoPixel.R);
        Assert.Equal(0, logoPixel.G);

        splash.Step("Opening Level1", 0.5f);
        Assert.Equal("Opening Level1", splash.Status);
        Assert.Equal(0.5f, splash.Progress);

        // The bar: filled (the accent) up to half its width, the track after.
        Pixel filled = At(splash, 40 + 120, BarY);
        Pixel track = At(splash, 40 + 360, BarY);
        Assert.Equal(0xF5, filled.R);
        Assert.Equal(0x8F, filled.G);
        Assert.Equal(0x2E, track.R);

        // The status text drew something on its line (a lighter pixel than the background).
        bool inked = false;
        for (uint x = 40; (x < 200) && !inked; x++)
        {
            for (uint y = 222; (y < 240) && !inked; y++)
            {
                inked = At(splash, x, y).R > background.R + 40;
            }
        }

        Assert.True(inked);

        splash.Step("Ready", 2.0f);
        Assert.Equal(1.0f, splash.Progress);
        Assert.Equal(0xF5, At(splash, 40 + 470, BarY).R);
    }

    /// On a scaled display the splash is drawn at the scale (a 175% monitor showed it small):
    /// twice the size at 200%, its layout and its text with it.
    [Fact]
    public void AtADisplayScaleItIsThatMuchLargerItsLayoutAndTextWithIt()
    {
        byte[] font = TestPaths.FontBytes();
        Assert.NotEmpty(font);

        // The logo at the scale's size: an opaque red block, 40 x 20.
        byte[] logo = SolidRed(40, 20);
        EditorSplash splash = new EditorSplash(null, null, logo, 40, 20, font, "Version 0.1.0",
            2.0f);
        Assert.Equal(EditorSplash.Width * 2, splash.PixelWidth);
        Assert.Equal(EditorSplash.Height * 2, splash.PixelHeight);
        Assert.Equal((int)splash.PixelWidth * (int)splash.PixelHeight * 4, splash.Pixels.Length);

        Pixel background = At(splash, splash.PixelWidth / 2, 40);

        // The logo, at twice its 100% place (89).
        Assert.Equal(255, At(splash, splash.PixelWidth / 2, 178).R);

        splash.Step("Opening Level1", 0.5f);

        // Filled to half of the doubled bar, the track after.
        Assert.Equal(0xF5, At(splash, 80 + 240, BarY * 2).R);
        Assert.Equal(0x2E, At(splash, 80 + 720, BarY * 2).R);

        // The status text drew on its doubled line, and its glyphs are the larger face's: ink
        // reaches higher above the baseline than the 100% face's 15 px could.
        int top = -1;
        for (uint y = 440; (y < 480) && (top < 0); y++)
        {
            for (uint x = 80; (x < 400) && (top < 0); x++)
            {
                if (At(splash, x, y).R > background.R + 40)
                {
                    top = (int)y;
                }
            }
        }

        Assert.True(top >= 0);
        Assert.True(472 - top > 15);
    }

    /// The logo for a scale: the 1x picture at 100%, the 2x one resampled above it.
    [Fact]
    public void ItsLogoLoadsAtTheSizeTheScaleAsksFor()
    {
        string data = TestPaths.DataRoot();
        Assert.NotEqual(string.Empty, data);

        Diligent.Image.Image one = new Diligent.Image.Image();
        Assert.True(EditorSplash.LoadLogo(data, 1.0f, one));
        Assert.Equal(390u, one.Width);
        Assert.Equal(95u, one.Height);

        Diligent.Image.Image two = new Diligent.Image.Image();
        Assert.True(EditorSplash.LoadLogo(data, 2.0f, two));
        Assert.Equal(780u, two.Width);
        Assert.Equal(190u, two.Height);

        Diligent.Image.Image between = new Diligent.Image.Image();
        Assert.True(EditorSplash.LoadLogo(data, 1.75f, between));
        Assert.Equal(683u, between.Width);
        Assert.Equal(166u, between.Height);

        // Resampled, not emptied: the mark's ink is still there, opaque somewhere.
        bool opaque = false;
        ReadOnlySpan<byte> pixels = between.PixelData;
        for (int i = 3; (i < pixels.Length) && !opaque; i += 4)
        {
            opaque = pixels[i] == 255;
        }

        Assert.True(opaque);

        Diligent.Image.Image none = new Diligent.Image.Image();
        Assert.False(EditorSplash.LoadLogo("/nowhere", 1.0f, none));
    }

    [Fact]
    public void TheLogoAndTheWindowIconLoadFromTheBrandingFiles()
    {
        string data = TestPaths.DataRoot();
        Assert.NotEqual(string.Empty, data);
        Assert.True(FileSystem.FileExists(CorePath.Join(data, EditorSplash.EditorLogoPath)));

        IconWindow window = new IconWindow();
        Assert.True(EditorSplash.ApplyWindowIcon(window, data));
        Assert.Equal(4, window.Sizes.Count);
        Assert.Equal(32u, window.Sizes[0]);
        Assert.Equal(256u, window.Sizes[3]);

        IconWindow none = new IconWindow();
        Assert.False(EditorSplash.ApplyWindowIcon(none, "/nowhere"));
        Assert.Empty(none.Sizes);
    }

    private static byte[] SolidRed(int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;
            pixels[i + 3] = 255;
        }

        return pixels;
    }

    private static Pixel At(EditorSplash splash, uint x, uint y)
    {
        int i = (((int)y * (int)splash.PixelWidth) + (int)x) * 4;
        return new Pixel(splash.Pixels[i], splash.Pixels[i + 1], splash.Pixels[i + 2]);
    }

    private readonly struct Pixel(byte r, byte g, byte b)
    {
        public byte R { get; } = r;

        public byte G { get; } = g;

        public byte B { get; } = b;
    }

    /// A window that keeps the icon it is given.
    private sealed class IconWindow : IWindow
    {
        public List<uint> Sizes { get; } = [];

        public uint Id => 1;

        public uint Width => 100;

        public uint Height => 100;

        public int X => 0;

        public int Y => 0;

        public float ContentScale => 1.0f;

        public bool IsOpen => true;

        public bool IsMaximized => false;

        public void Maximize()
        {
        }

        public bool IsMinimized => false;

        public NativeWindow Native => default;

        public bool IsTextInputActive => false;

        public TextInputKind ActiveTextInputKind => TextInputKind.Text;

        public void SetPosition(int x, int y)
        {
        }

        public void SetSize(uint width, uint height)
        {
        }

        public void Close()
        {
        }

        public void Raise()
        {
        }

        public void SetTitle(string title)
        {
        }

        public void StartTextInput(TextInputKind kind = TextInputKind.Text)
        {
        }

        public void StopTextInput()
        {
        }

        public void SetIcon(ReadOnlySpan<WindowIconImage> images)
        {
            Sizes.Clear();
            foreach (WindowIconImage image in images)
            {
                Assert.False(image.Rgba.IsEmpty);
                Assert.Equal(image.Width, image.Height);
                Sizes.Add(image.Width);
            }
        }
    }
}
