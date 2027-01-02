namespace Diligent.GUI.VFS.Tests;

using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.Image;
using Diligent.Image.IO;
using Diligent.VFS;
using Diligent.VG.SVG;
using Xunit;

/// A minimal in-memory filesystem: serves stored byte blobs as MemoryStreams.
internal sealed class MemFS : IFileSystem
{
    public Dictionary<string, List<byte>> Files { get; } =
        new Dictionary<string, List<byte>>(StringComparer.Ordinal);

    public void Add(string path, ReadOnlySpan<byte> content)
    {
        if (Files.TryGetValue(path, out List<byte>? existing))
        {
            // The file replaced.
            existing.Clear();
            foreach (byte b in content)
            {
                existing.Add(b);
            }

            return;
        }

        List<byte> bytes = [];
        foreach (byte b in content)
        {
            bytes.Add(b);
        }

        Files[path] = bytes;
    }

    public void AddText(string path, string text) => Add(path, Encoding.UTF8.GetBytes(text));

    public IStream? Open(string path, FileMode mode)
    {
        if (!Files.TryGetValue(path, out List<byte>? content))
        {
            return null;
        }

        MemoryStream stream = new MemoryStream();
        if (content.Count != 0)
        {
            _ = stream.Write(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(content));
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        return stream;
    }

    public bool Exists(string path) => Files.ContainsKey(path);
}

/// VfsResourceProvider: loads and decodes background-image assets from a VFS. A mock in-memory
/// filesystem exercises the plumbing; a real BMP round trip (SaveImage, a NativeFileSystem,
/// LoadImage) exercises the decode path.
///
/// ALL EIGHT CASES OF THE BEEF SUITE.
public class VfsResourceProviderTests
{
    private const string Bar =
        "<svg width=\"24\" height=\"12\"><rect width=\"24\" height=\"12\" fill=\"#ff0000\"/></svg>";

    [Fact]
    public void NullFilesystemReturnsNull()
    {
        VfsResourceProvider provider = new VfsResourceProvider(null);
        Assert.Null(provider.LoadImage("anything.png"));
    }

    [Fact]
    public void AMissingFileReturnsNull()
    {
        MemFS fs = new MemFS();
        VfsResourceProvider provider = new VfsResourceProvider(fs);
        Assert.Null(provider.LoadImage("nope.png"));
    }

    [Fact]
    public void UndecodableBytesReturnNull()
    {
        MemFS fs = new MemFS();
        byte[] junk = new byte[16];
        for (int i = 0; i < 16; i++)
        {
            junk[i] = (byte)i;
        }

        fs.Add("bad.png", junk);
        VfsResourceProvider provider = new VfsResourceProvider(fs);
        Assert.Null(provider.LoadImage("bad.png"));
    }

    [Fact]
    public void LoadsAndDecodesARealImage()
    {
        // A 3 by 2 RGBA image written to disk, then loaded back through a NativeFileSystem and
        // the provider.
        byte[] pixels =
        [
            255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255,
            255, 255, 0, 255, 0, 255, 255, 255, 255, 0, 255, 255,
        ];

        Diligent.Image.Image src = new Diligent.Image.Image(3, 2, PixelFormat.RGBA8, pixels);
        string file = "scratch_gui_vfs_roundtrip.bmp";
        try
        {
            Assert.True(ImageIO.SaveImage(src, file, ImageFileFormat.BMP).IsOk);

            // Rooted at the test working directory.
            NativeFileSystem fs = new NativeFileSystem(".");
            VfsResourceProvider provider = new VfsResourceProvider(fs);

            ImageData? loaded = provider.LoadImage(file);
            Assert.NotNull(loaded);
            Assert.Equal(3u, loaded.Width);
            Assert.Equal(2u, loaded.Height);

            // The provider owns the image, one per path: a second load (a restyle asking again) is
            // the same one.
            ImageData? again = provider.LoadImage(file);
            Assert.NotNull(again);
            Assert.Same(loaded, again);
            Assert.Equal(3u, again.Width);
        }
        finally
        {
            if (System.IO.File.Exists(file))
            {
                System.IO.File.Delete(file);
            }
        }
    }

    [Fact]
    public void LoadTextAppendsTheWholeFileAndAnEmptyOneSucceedsEmpty()
    {
        MemFS fs = new MemFS();
        fs.AddText("a.css", "button { color: #fff; }");
        fs.AddText("empty.css", "");
        VfsResourceProvider provider = new VfsResourceProvider(fs);
        StringBuilder text = new StringBuilder("/* */ ");
        Assert.True(provider.LoadText("a.css", text));
        Assert.Equal("/* */ button { color: #fff; }", text.ToString());

        StringBuilder empty = new StringBuilder();
        Assert.True(provider.LoadText("empty.css", empty));
        Assert.Equal(0, empty.Length);
        Assert.False(provider.LoadText("missing.css", empty));

        VfsResourceProvider none = new VfsResourceProvider(null);
        Assert.False(none.LoadText("a.css", empty));
    }

    [Fact]
    public void AnEmptyFileIsNoImage()
    {
        MemFS fs = new MemFS();
        fs.AddText("empty.png", "");
        VfsResourceProvider provider = new VfsResourceProvider(fs);
        Assert.Null(provider.LoadImage("empty.png"));
    }

    [Fact]
    public void AnSvgIsParsedOnceAndKeptAFailureIsTriedAgain()
    {
        MemFS fs = new MemFS();
        fs.AddText("bar.svg", Bar);
        VfsResourceProvider provider = new VfsResourceProvider(fs);
        SVGDocument? first = provider.LoadSvg("bar.svg");
        Assert.NotNull(first);

        // Kept: the same document.
        Assert.Same(first, provider.LoadSvg("bar.svg"));

        // Not there yet.
        Assert.Null(provider.LoadSvg("late.svg"));

        fs.AddText("late.svg", Bar);

        // Asked again: it has arrived.
        SVGDocument? late = provider.LoadSvg("late.svg");
        Assert.NotNull(late);
        Assert.NotSame(first, late);
    }

    [Fact]
    public void AnImageThatFailedToDecodeIsTriedAgain()
    {
        MemFS fs = new MemFS();
        fs.Add("swap.bmp", [1, 2, 3, 4]);
        VfsResourceProvider provider = new VfsResourceProvider(fs);
        Assert.Null(provider.LoadImage("swap.bmp"));

        // A real image arrives under the same path: the provider decodes it now.
        byte[] pixel = [10, 20, 30, 255];
        Diligent.Image.Image src = new Diligent.Image.Image(1, 1, PixelFormat.RGBA8, pixel);
        string file = "scratch_gui_vfs_retry.bmp";
        try
        {
            Assert.True(ImageIO.SaveImage(src, file, ImageFileFormat.BMP).IsOk);
            NativeFileSystem disk = new NativeFileSystem(".");
            IStream? stream = disk.Open(file, FileMode.Read);
            Assert.NotNull(stream);
            byte[] bytes = new byte[stream.Size()];
            _ = stream.Read(bytes);
            (stream as IDisposable)?.Dispose();
            fs.Add("swap.bmp", bytes);

            ImageData? loaded = provider.LoadImage("swap.bmp");
            Assert.NotNull(loaded);
            Assert.Equal(1u, loaded.Width);
        }
        finally
        {
            if (System.IO.File.Exists(file))
            {
                System.IO.File.Delete(file);
            }
        }
    }
}
