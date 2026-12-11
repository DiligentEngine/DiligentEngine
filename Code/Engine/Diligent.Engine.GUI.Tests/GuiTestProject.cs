using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.GUI.Resources;
using Diligent.Resource;
using Diligent.RHI.Null;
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
        NativeFileSystem mount = new NativeFileSystem(m_folder);
        SerializerFactory serializers =
            (stream, mode) => new BinarySerializerContext(stream, mode);
        m_database = new ContentDatabase(mount, serializers, "asset", serializables);
        Resources = new ResourceManager(m_database);
        Resources.AddFactory(new GuiDocumentFactory());
        Resources.AddFactory(new GuiStyleSheetFactory());
        Resources.AddFactory(new VectorImageFactory());
        Resources.AddFactory(new TextureFactory(m_device));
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
