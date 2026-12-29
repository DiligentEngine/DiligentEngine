using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Fonts.Resource;
using Diligent.GUI.Resources;
using Diligent.Resource;
using Diligent.RHI.Null;
using Diligent.Sprites;
using Diligent.Sprites.Resource;
using Diligent.Textures.Resource;
using Diligent.VFS;
using Diligent.VG.Resource;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.GUI.Tests;

/// A content database of cooked GUI assets in a scratch folder, and a resource manager over it with
/// their factories: documents, sheets, vector images and textures (on the Null device).
public sealed class GuiTestProject : IDisposable
{
    private readonly string m_folder;
    private readonly NullDevice m_device;
    private readonly ContentDatabase m_database;

    public GuiTestProject(string folder)
    {
        m_folder = folder;
        _ = RemoveDirectoryRecursive(m_folder);
        _ = CreateDirectory(m_folder);
        m_device = new NullDevice();
        SerializableRegistry serializables = new SerializableRegistry();
        GuiResources.RegisterAll(serializables);
        VGResources.RegisterAll(serializables);
        TextureResources.RegisterAll(serializables);
        FontResources.RegisterAll(serializables);
        SpriteTypes.RegisterAll(serializables);
        SpriteResources.RegisterAll(serializables);
        NativeFileSystem mount = new NativeFileSystem(m_folder);
        SerializerFactory serializers =
            (stream, mode) => new BinarySerializerContext(stream, mode);
        m_database = new ContentDatabase(mount, serializers, "asset", serializables);
        Resources = new ResourceManager(m_database);
        Resources.AddFactory(new GuiDocumentFactory());
        Resources.AddFactory(new GuiStyleSheetFactory());
        Resources.AddFactory(new VectorImageFactory());
        Resources.AddFactory(new TextureFactory(m_device));
        Resources.AddFactory(new FontFactory());
        Resources.AddFactory(new SpriteAtlasFactory());
    }

    public ResourceManager Resources { get; }

    /// `id` as "{guid}".
    public static string Braced(Guid id) => "{" + id.ToString() + "}";

    public Guid Document(string name, string markup)
    {
        Instance instance = m_database.RootGroup.CreateInstance(name,
            "Diligent.GUI.Resources.GuiDocumentSource")!;
        GuiDocumentSource source = new GuiDocumentSource
        {
            Markup = markup,
        };
        Assert.True(instance.WriteObject(source).IsOk);
        return instance.Id;
    }

    public Guid Sheet(string name, string css)
    {
        Instance instance = m_database.RootGroup.CreateInstance(name,
            "Diligent.GUI.Resources.GuiStyleSheetSource")!;
        RewriteSheet(instance.Id, css);
        return instance.Id;
    }

    /// The sheet cooked again with `css`, and reloaded as the editor's re-cook does.
    public void RewriteSheet(Guid id, string css)
    {
        GuiStyleSheetSource source = new GuiStyleSheetSource
        {
            Css = css,
        };
        Assert.True(m_database.GetInstance(id)!.WriteObject(source).IsOk);
        Resources.Reload(id);
    }

    /// A font asset of family `family`: one 24 pixel coverage bake of an 'A' over a 2x2 atlas,
    /// enough to be bound, chosen and laid out.
    public Guid Font(string name, string family)
    {
        Instance instance = m_database.RootGroup.CreateInstance(name,
            "Diligent.Fonts.Resource.FontResource")!;
        FontResource record = new FontResource
        {
            Family = family,
            Pixels = (uint)FontResourcePixels.Coverage,
        };

        record.EntryPixelHeight.Add(24.0f);
        record.EntryAscent.Add(19.2f);
        record.EntryDescent.Add(-4.8f);
        record.EntryLineGap.Add(1.0f);
        record.EntryScale.Add(1.0f);
        record.EntryAtlasWidth.Add(2);
        record.EntryAtlasHeight.Add(2);
        record.EntryWhitePixelU.Add(0.25f);
        record.EntryWhitePixelV.Add(0.25f);
        record.EntryDistanceFieldRange.Add(0.0f);
        record.EntryOversampleX.Add(1.0f);
        record.EntryOversampleY.Add(1.0f);
        record.EntryPixelOffset.Add(0);
        record.EntryPixelBytes.Add(4);
        record.GlyphCodepoint.Add('A');
        record.GlyphIndex.Add(1);
        record.GlyphAdvanceWidth.Add(12.0f);
        record.GlyphLeftSideBearing.Add(0);
        record.GlyphBoundsX.Add(0);
        record.GlyphBoundsY.Add(0);
        record.GlyphBoundsWidth.Add(2);
        record.GlyphBoundsHeight.Add(2);
        record.GlyphHasBitmap.Add(true);
        record.EntryGlyphCount.Add(1);
        record.EntryKerningCount.Add(0);
        record.RegionGlyph.Add(1);
        record.RegionX.Add(0);
        record.RegionY.Add(0);
        record.RegionWidth.Add(2);
        record.RegionHeight.Add(2);
        record.RegionOffsetX.Add(0);
        record.RegionOffsetY.Add(-19.2f);
        record.RegionAdvanceX.Add(12.0f);
        record.EntryRegionCount.Add(1);
        Assert.True(instance.WriteObject(record).IsOk);
        Assert.True(instance.WriteData("data", [0x40, 0x80, 0xC0, 0xFF]).IsOk);
        return instance.Id;
    }

    public Guid Vector(string name, string svg)
    {
        Instance instance = m_database.RootGroup.CreateInstance(name,
            "Diligent.VG.Resource.VectorImageResource")!;
        VectorImageResource source = new VectorImageResource
        {
            Svg = svg,
        };
        Assert.True(instance.WriteObject(source).IsOk);
        return instance.Id;
    }

    public Guid Texture(string name, uint width, uint height)
    {
        Instance instance = m_database.RootGroup.CreateInstance(name,
            "Diligent.Textures.Resource.RenderTextureResource")!;
        RenderTextureResource record = new RenderTextureResource
        {
            Width = width,
            Height = height,
        };
        Assert.True(instance.WriteObject(record).IsOk);
        return instance.Id;
    }

    /// A sprite atlas on `texture`: frames a and b side by side, a trimmed one (10 by 20 cut from
    /// a 32 by 32 frame, centred), a rotated one, and clips walk (a, b) and turned (a and the
    /// rotated frame).
    public Guid Atlas(string name, Guid texture)
    {
        Instance instance = m_database.RootGroup.CreateInstance(name,
            "Diligent.Sprites.Resource.SpriteAtlasSource")!;
        static SpriteFrame Frame(string frame, int x, int width, int height) =>
            new SpriteFrame(frame, x, 0, width, height) { SourceWidth = width, SourceHeight = height };
        SpriteAtlasSource source = new SpriteAtlasSource
        {
            TextureId = texture,
            Frames =
            [
                Frame("a", 0, 16, 16),
                Frame("b", 16, 16, 16),
                new SpriteFrame("trim", 32, 0, 10, 20) { SourceWidth = 32, SourceHeight = 32 },
                new SpriteFrame("turned", 48, 0, 16, 16)
                {
                    SourceWidth = 16,
                    SourceHeight = 16,
                    Rotated = true,
                },
            ],
            Clips =
            [
                new SpriteClip { Name = "walk", Frames = ["a", "b"], SecondsPerFrame = 0.2f, Loop = false },
                new SpriteClip { Name = "turned", Frames = ["a", "turned"] },
            ],
        };
        Assert.True(instance.WriteObject(source).IsOk);
        return instance.Id;
    }

    /// The manager first (it releases its products through the factories and the device), then the
    /// device.
    ///
    /// The Beef deleted the factories, the database, the serializer, the mount and the registry
    /// too, in order. None of those holds anything but memory here; the manager and the device do,
    /// and they go in the Beef's order.
    public void Dispose()
    {
        Resources.Dispose();
        m_device.Dispose();
        _ = RemoveDirectoryRecursive(m_folder);
    }
}
