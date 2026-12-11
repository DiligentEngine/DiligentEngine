using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Pipeline.Importer.Tests;

/// An asset as a file importer writes one, counting its payload's reads.
///
/// `Serialized`, not the Beef's `Serializable`, and PARTIAL: the generator adds the body to
/// another part of the declaration.
[Serialized(0, afterRead: true)]
public sealed partial class SourcedAsset : Asset
{
    private static int s_reads;

    public static int Reads
    {
        get => s_reads;
        set => s_reads = value;
    }

    public static void AfterRead(uint readVersion) => s_reads++;
}

/// The registry for this project's serializable types, generated from the declarations.
[SerializableRegistry]
public static partial class ImporterTestTypes
{
}

/// A re-import asks whether another asset shares the copy under the sources tree it would
/// overwrite; the answer comes from the database's records, not from reading every asset.
[Collection(ImporterAssetCollection.Name)]
public sealed class SharedCopyTests
{
    private const string Root = "scratch_importer_shared_copy";

    [Fact]
    public void ASharedCopyIsFoundFromTheRecordsWithoutReadingThem()
    {
        ImporterTestTypes.RegisterAll();
        _ = RemoveDirectoryRecursive(Root);
        Assert.True(CreateDirectory(Root));
        try
        {
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory factory = (stream, mode) => new XmlSerializerContext(stream, mode);
            const string typeName = "Diligent.Pipeline.Importer.Tests.SourcedAsset";

            {
                ContentDatabase database = new ContentDatabase(mount, factory, "asset");
                Group textures = database.RootGroup.CreateGroup("textures")!;
                SourcedAsset asset = new SourcedAsset();
                asset.FileName.Set("stone.png");
                Assert.True(
                    textures.CreateInstance("stone", typeName)!.WriteObject(asset).IsOk);
                Assert.True(textures.CreateGroup("copies")!.CreateInstance("stone", typeName)!
                    .WriteObject(asset).IsOk);
                asset.FileName.Set("grass.png");
                Assert.True(database.RootGroup.CreateInstance("grass", typeName)!
                    .WriteObject(asset).IsOk);
            }

            // A fresh database: what it knows comes from the scan.
            SourcedAsset.Reads = 0;
            ContentDatabase reopened = new ContentDatabase(mount, factory, "asset");
            Instance? stone = reopened.GetInstanceByPath("textures/stone");
            Instance? copy = reopened.GetInstanceByPath("textures/copies/stone");
            Instance? grass = reopened.GetInstanceByPath("grass");
            Assert.NotNull(stone);
            Assert.NotNull(copy);
            Assert.NotNull(grass);
            Assert.Equal("stone.png", stone.SourceName);
            Assert.True(
                ImportPaths.SourcesCopyUsedByOther(grass.OwningGroup, "stone.png", stone),
                "another asset, in another group, shares the copy");
            Assert.True(
                ImportPaths.SourcesCopyUsedByOther(stone.OwningGroup, "stone.png", copy));
            Assert.False(
                ImportPaths.SourcesCopyUsedByOther(stone.OwningGroup, "grass.png", grass),
                "the only asset made from it");
            Assert.Equal(0, SourcedAsset.Reads);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }
}
