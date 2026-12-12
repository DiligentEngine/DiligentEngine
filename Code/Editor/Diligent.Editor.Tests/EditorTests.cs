using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;

namespace Diligent.Editor.Tests;

/// The asset pipeline base the editor stands on: an asset round trips its source path and
/// settings, source files read through the VFS mount, and the builder registry routes by asset
/// type with the dependency hooks surfacing.
public class EditorTests
{
    [Fact]
    public void AnAssetCarriesASourceFilePathAndSettingsThatRoundTrip()
    {
        WidgetAsset a = new WidgetAsset
        {
            Quality = 7,
        };

        a.FileName.Set("art/widget.png");

        MemoryStream buffer = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        ((ISerializable)a).Serialize(writer);
        Assert.True(writer.IsOk);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        WidgetAsset b = new WidgetAsset();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        ((ISerializable)b).Serialize(reader);
        Assert.True(reader.IsOk);

        Assert.Equal("art/widget.png", b.FileName.Value);
        Assert.Equal(7, b.Quality);
    }

    [Fact]
    public void SourceFilesReadThroughTheVfsMount()
    {
        NativeFileSystem mount = new NativeFileSystem(".");
        byte[] payload = [(byte)'a', (byte)'b', (byte)'c'];
        Assert.True(mount.Save("editor_vfs_src.txt", payload).IsOk);
        try
        {
            AssetBuildContext ctx = new AssetBuildContext
            {
                Sources = mount,
            };

            List<byte> bytes = [];
            Assert.True(AssetSource.ReadBytes(ctx, "editor_vfs_src.txt", bytes).IsOk);
            Assert.Equal(3, bytes.Count);
            Result<string> text = AssetSource.ReadText(ctx, "editor_vfs_src.txt");
            Assert.True(text.IsOk);
            Assert.Equal("abc", text.Value);

            // A missing file and a missing mount are clean failures.
            Assert.True(AssetSource.ReadBytes(ctx, "editor_vfs_missing.txt", []).IsError);
            Assert.True(AssetSource.ReadBytes(new AssetBuildContext(), "editor_vfs_src.txt", [])
                .IsError);
        }
        finally
        {
            _ = mount.Delete("editor_vfs_src.txt");
        }
    }

    [Fact]
    public void TheBuilderRegistryRoutesByAssetTypeAndTheHooksSurface()
    {
        BuilderRegistry registry = new BuilderRegistry();
        Assert.Null(registry.Find(typeof(WidgetAsset)));
        registry.Register(new WidgetBuilder());
        Assert.Equal(1, registry.Count);

        IAssetBuilder? builder = registry.Find(typeof(WidgetAsset));
        Assert.NotNull(builder);
        Assert.Equal(3, builder.Version);
        Assert.Same(builder, registry.FindByTypeName(typeof(WidgetAsset).FullName!));
        Assert.Null(registry.Find(typeof(float)));

        // ScanDependencies collects the declared extras and nothing else.
        AssetDependencies deps = new AssetDependencies();
        builder.ScanDependencies(new WidgetAsset(), new AssetBuildContext(), deps);
        Assert.Equal("extra.bin", Assert.Single(deps.Files).Value);
        Assert.Empty(deps.Reads);
        Assert.Empty(deps.References);
    }
}
