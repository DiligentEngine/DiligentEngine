using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Fonts;
using Diligent.Fonts.DistanceField.Baker;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App.Tests;

/// The editor's startup MSDF bake cache: a real Roboto bake round-trips byte-identically through
/// Store and TryLoad, any option change misses, a corrupt file fails closed.
public class FontAtlasDiskCacheTests
{
    [Fact]
    public void DfBakesRoundTripByteIdenticallyThroughTheDiskCache()
    {
        string dir = CacheDir(".fontcache_roundtrip");
        try
        {
            IFont? font = TestPaths.LoadFont();
            Assert.NotNull(font);
            FontLoadOptions options = TestPaths.SmallDistanceField();

            DistanceFieldFontAtlasBaker baker = new DistanceFieldFontAtlasBaker();
            Result<IFontAtlas, FontLoadResult> baked = baker.Bake(font, options);
            Assert.True(baked.IsOk);
            IFontAtlas atlas = baked.Value;

            FontAtlasDiskCache cache = new FontAtlasDiskCache(dir);

            // Cold: a miss.
            Assert.Null(cache.TryLoad(font, options));
            cache.Store(font, options, atlas);

            IFontAtlas? loaded = cache.TryLoad(font, options);
            Assert.NotNull(loaded);
            Assert.Equal(AtlasMode.DistanceField, loaded.Mode);
            Assert.Equal(atlas.Width, loaded.Width);
            Assert.Equal(atlas.Height, loaded.Height);
            Assert.Equal(atlas.DistanceFieldRange, loaded.DistanceFieldRange);
            Assert.Equal(atlas.WhitePixelUV.X, loaded.WhitePixelUV.X);
            Assert.Equal(atlas.WhitePixelUV.Y, loaded.WhitePixelUV.Y);

            for (int cp = options.FirstCodepoint; cp <= options.LastCodepoint; cp++)
            {
                // The codepoint map round-trips too.
                Assert.Equal(atlas.GlyphFor(cp), loaded.GlyphFor(cp));

                bool hasA = atlas.TryGetRegion(atlas.GlyphFor(cp), out AtlasRegion a);
                bool hasB = loaded.TryGetRegion(loaded.GlyphFor(cp), out AtlasRegion b);
                Assert.Equal(hasA, hasB);
                if (hasA && hasB)
                {
                    Assert.Equal(a.X, b.X);
                    Assert.Equal(a.Y, b.Y);
                    Assert.Equal(a.Width, b.Width);
                    Assert.Equal(a.Height, b.Height);
                    Assert.Equal(a.AdvanceX, b.AdvanceX);
                }
            }

            Assert.True(atlas.PixelData.SequenceEqual(loaded.PixelData));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void AnyOptionChangeMissesAndCoverageBakesAreDeclined()
    {
        string dir = CacheDir(".fontcache_keys");
        try
        {
            IFont? font = TestPaths.LoadFont();
            Assert.NotNull(font);
            FontLoadOptions options = TestPaths.SmallDistanceField();

            DistanceFieldFontAtlasBaker baker = new DistanceFieldFontAtlasBaker();
            Result<IFontAtlas, FontLoadResult> baked = baker.Bake(font, options);
            Assert.True(baked.IsOk);

            FontAtlasDiskCache cache = new FontAtlasDiskCache(dir);
            cache.Store(font, options, baked.Value);

            FontLoadOptions differentSize = options;
            differentSize.PixelHeight = 48.0f;
            Assert.Null(cache.TryLoad(font, differentSize));

            FontLoadOptions differentRange = options;
            differentRange.LastCodepoint = 255;
            Assert.Null(cache.TryLoad(font, differentRange));

            // Declined.
            FontLoadOptions coverage = options;
            coverage.AtlasMode = AtlasMode.Coverage;
            Assert.Null(cache.TryLoad(font, coverage));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void ATruncatedCacheFileFailsClosed()
    {
        string dir = CacheDir(".fontcache_corrupt");
        try
        {
            IFont? font = TestPaths.LoadFont();
            Assert.NotNull(font);
            FontLoadOptions options = TestPaths.SmallDistanceField();

            DistanceFieldFontAtlasBaker baker = new DistanceFieldFontAtlasBaker();
            Result<IFontAtlas, FontLoadResult> baked = baker.Bake(font, options);
            Assert.True(baked.IsOk);

            FontAtlasDiskCache cache = new FontAtlasDiskCache(dir);
            cache.Store(font, options, baked.Value);

            // Truncate the stored file to half: the header parses but the pixel read must fail.
            NativeFileSystem fs = new NativeFileSystem(dir);
            List<DirEntry> entries = [];
            Assert.True(fs.Enumerate(string.Empty, entries).IsOk);
            Assert.Single(entries);

            // Scoped and disposed through the interface, as the VFS suite does: the file must
            // be closed before it is written over, Windows refusing to write an open one.
            byte[] half;
            {
                IStream? stream = fs.Open(entries[0].Name, FileMode.Read);
                Assert.NotNull(stream);
                half = new byte[stream.Size() / 2];
                Assert.Equal(half.Length, stream.Read(half));
                (stream as IDisposable)?.Dispose();
            }

            Assert.True(fs.Save(entries[0].Name, half).IsOk);

            // A miss, never a bad atlas.
            Assert.Null(cache.TryLoad(font, options));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A scratch folder of its own beside the working directory, empty before the case runs.
    private static string CacheDir(string name)
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        return dir;
    }
}
