using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Fonts.Resource.Tests;

/// A scratch mount, a content database over it, and a manager with the font factory registered.
/// The whole stack, so nothing here is measured against a stand-in.
///
/// DISPOSABLE where the Beef had a destructor: the scratch directory is removed on the way out,
/// and a finalizer is the wrong place for file work.
public sealed class FontFixture : IDisposable
{
    public const string RecordTypeName = "Diligent.Fonts.Resource.FontResource";

    private readonly string m_root;

    public FontFixture(string root, TaskPool? tasks = null)
    {
        FontResources.RegisterAll();

        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        Mount = new NativeFileSystem(m_root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "asset");
        Manager = new ResourceManager(Database, tasks);
        Manager.AddFactory(Fonts);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public FontFactory Fonts { get; } = new FontFactory();

    /// Authors a two entry record: one 'A' glyph with one kerning pair per entry, over 2x2
    /// atlases, baked at 12 and 24 pixels.
    ///
    /// Two entries and two sizes because that is the least that makes "closest" mean anything,
    /// and 2x2 atlases because what is under test is the plumbing of the tables and the pixel
    /// slices, not the pixels.
    public static void Author(FontResource record, FontResourcePixels mode,
        float oversample = 1.0f)
    {
        ArgumentNullException.ThrowIfNull(record);

        record.Family = "TestFamily";
        record.Pixels = (uint)mode;

        int bytesPerPixel = (mode == FontResourcePixels.DistanceField) ? 4 : 1;

        for (uint i = 0; i < 2; i++)
        {
            float pixelHeight = (i == 0) ? 12.0f : 24.0f;

            record.EntryPixelHeight.Add(pixelHeight);
            record.EntryAscent.Add(pixelHeight * 0.8f);
            record.EntryDescent.Add(-pixelHeight * 0.2f);
            record.EntryLineGap.Add(1.0f);
            record.EntryScale.Add(1.0f);

            record.EntryAtlasWidth.Add(2);
            record.EntryAtlasHeight.Add(2);
            record.EntryWhitePixelU.Add(0.25f);
            record.EntryWhitePixelV.Add(0.25f);
            record.EntryDistanceFieldRange.Add(3.0f);
            record.EntryOversampleX.Add(oversample);
            record.EntryOversampleY.Add(oversample);

            record.EntryPixelOffset.Add((ulong)i * 4 * (ulong)bytesPerPixel);
            record.EntryPixelBytes.Add(4 * (ulong)bytesPerPixel);

            float advance = pixelHeight * 0.5f;

            record.GlyphCodepoint.Add('A');
            record.GlyphIndex.Add(1);
            record.GlyphAdvanceWidth.Add(advance);
            record.GlyphLeftSideBearing.Add(0);
            record.GlyphBoundsX.Add(0);
            record.GlyphBoundsY.Add(0);
            record.GlyphBoundsWidth.Add(2);
            record.GlyphBoundsHeight.Add(2);
            record.GlyphHasBitmap.Add(true);
            record.EntryGlyphCount.Add(1);

            record.KerningFirst.Add('A');
            record.KerningSecond.Add('V');
            record.KerningAmount.Add(-1.5f);
            record.EntryKerningCount.Add(1);

            record.RegionGlyph.Add(1); // by glyph index; the glyph row maps 'A' to it
            record.RegionX.Add(0);
            record.RegionY.Add(0);
            record.RegionWidth.Add(2);
            record.RegionHeight.Add(2);
            record.RegionOffsetX.Add(0);
            record.RegionOffsetY.Add(-pixelHeight * 0.8f);
            record.RegionAdvanceX.Add(advance);
            record.EntryRegionCount.Add(1);
        }
    }

    /// The default coverage payload: two entries of four alpha texels, each texel a distinct
    /// value so a slice landing at the wrong offset is visible.
    public static byte[] CoveragePixels()
    {
        byte[] pixels = new byte[8];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(0x10 * (i + 1));
        }

        return pixels;
    }

    /// The default distance field payload: two entries of four RGBA texels, numbered so a slice
    /// landing at the wrong offset is visible.
    public static byte[] DistanceFieldPixels()
    {
        byte[] pixels = new byte[2 * 4 * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)i;
        }

        return pixels;
    }

    /// Writes an authored record plus its concatenated atlas payload, and returns the identity to
    /// bind by.
    public Guid Cook(string name, FontResourcePixels mode, ReadOnlySpan<byte> pixels,
        float oversample = 1.0f)
    {
        Instance instance = Database.RootGroup.CreateInstance(name, RecordTypeName)!;

        FontResource record = new FontResource();
        Author(record, mode, oversample);
        _ = instance.WriteObject(record);
        _ = instance.WriteData("data", pixels);

        return instance.Id;
    }

    public void Dispose() => RemoveDirectoryRecursive(m_root);
}
