using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Geometry.Pipeline;
using Diligent.Pipeline.Importer;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;

namespace Diligent.ModelImporter.Tests;

/// The files a text model points at travel with it.
///
/// Importing only the document leaves a source set that cannot be read again: its buffers and its
/// images live in sibling files, so every relative reference is copied, keeping the relative path
/// the copied document still spells.
[Collection("ModelImporter")]
public sealed class GltfSidecarTests
{
    /// A document naming a buffer beside it and an image in a SUBFOLDER, which is the shape that
    /// once failed: the nested copy had no parent directory to land in.
    private const string Document = """
        {"asset":{"version":"2.0"},"buffers":[{"uri":"character.bin"}],"images":[{"uri":"textures/Texture.png"},{"uri":"data:application/octet-stream;base64,AAA"},{"uri":"../escapes/out.png"}]}
        """;

    [Fact]
    public void TheReferencedFilesLandInSourcesOnTheInlinePath()
    {
        using ImportFixture fixture = new ImportFixture("scratch_gltf_sidecars_inline");
        string dropped = WriteSource(fixture);

        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, prepared, null);
        Assert.True(imported.IsOk);
        CheckSourcesTree(fixture);
    }

    /// The worker path: the import QUEUES its bulk writes and the caller runs them while the
    /// prepared model stays alive, because the parked pixel writes read its decoded images.
    [Fact]
    public void TheDeferredWritesLandTheSameFilesWhenTheyRun()
    {
        using ImportFixture fixture = new ImportFixture("scratch_gltf_sidecars_deferred");
        string dropped = WriteSource(fixture);

        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);

        List<DeferredImportWrite> writes = [];

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, prepared, writes);
        Assert.True(imported.IsOk);
        Assert.NotEmpty(writes);

        // EVERY write has to succeed: a failed one skipped the steps after the import, so the
        // prefab and scene generators never ran.
        foreach (DeferredImportWrite write in writes)
        {
            Assert.True(write.Execute().IsOk, write.Label);
        }

        CheckSourcesTree(fixture);

        // The deferred envelopes wrote too: the mesh assets are readable, geometry sidecar and all.
        Group group = imported.Value.OwningGroup;
        Instance? prop = group.GetInstance("Prop");
        Assert.NotNull(prop);
        Assert.NotNull(prop.ReadObject());
    }

    /// The lazy geometry path must produce exactly what the eager one does.
    ///
    /// A prepared model outlives the flush, so its mesh conversion, level chain and serialization
    /// ride the deferred write and run on the worker; an inline model has that work done during the
    /// import call. Same model, same bytes, or the deferral changed the asset rather than only when
    /// it was built.
    [Fact]
    public void TheLazyGeometryMatchesTheEagerGeometryByteForByte()
    {
        List<byte> eager = [];
        List<byte> lazy = [];
        ImportAndRead("scratch_geometry_eager", false, eager);
        ImportAndRead("scratch_geometry_lazy", true, lazy);

        Assert.True(eager.Count != 0, "the eager import wrote geometry");
        Assert.True(eager.Count == lazy.Count,
            $"same size: eager {eager.Count}, lazy {lazy.Count}");
        Assert.True(
            CollectionsMarshal.AsSpan(eager).SequenceEqual(CollectionsMarshal.AsSpan(lazy)),
            "deferring WHEN the geometry is built must not change WHAT is built");
    }

    /// A .gltf's companions: the files its buffers and images name beside it, each once, in order;
    /// data URIs and paths leaving its folder are not among them. The model's manifest asset reports
    /// them for its file, so a move of the model takes them along; a .glb holds its own.
    [Fact]
    public void AGltfsSidecarsAreItsManifestsCompanionFiles()
    {
        const string Text = """
            {"buffers":[{"uri":"Crate.bin"},{"uri":"data:application/octet-stream;base64,AAAA"}],
            "images":[{"uri" : "textures/wood.png"},{"uri":"../outside.png"},{"uri":"/abs.png"},{"uri":"Crate.bin"}]}
            """;
        List<string> uris = [];
        GltfSidecars.Uris(Text, uris);
        Assert.True(uris.Count == 2, $"{uris.Count} uris");
        Assert.Equal("Crate.bin", uris[0]);
        Assert.Equal("textures/wood.png", uris[1]);

        const string Dir = "scratch_modelimporter_companions";
        _ = RemoveDirectoryRecursive(Dir);
        try
        {
            Assert.True(CreateDirectory(Dir));
            string gltf = Join(Dir, "Crate.gltf");
            Assert.True(WriteFile(gltf, Encoding.UTF8.GetBytes(Text)).IsOk);
            ModelManifestAsset manifest = new ModelManifestAsset();
            List<string> companions = [];
            manifest.CompanionFiles(gltf, companions);
            Assert.Equal(2, companions.Count);
            Assert.Equal("textures/wood.png", companions[1]);
            List<string> glb = [];
            manifest.CompanionFiles(Join(Dir, "Crate.glb"), glb);
            Assert.True(glb.Count == 0, "a .glb holds its own");
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Dir);
        }
    }

    private static string WriteSource(ImportFixture fixture)
    {
        string dropped = fixture.WriteDroppedFile("character.gltf", Document);
        fixture.WriteBeside("character.bin", "buffer bytes");
        fixture.WriteBeside("textures/Texture.png", "image bytes");
        return dropped;
    }

    private static void CheckSourcesTree(ImportFixture fixture)
    {
        // In the model's own folder (its group's), the relative paths kept.
        ReadOnlySpan<string> expected =
        [
            "Sources/character/character.gltf", "Sources/character/character.bin",
            "Sources/character/textures/Texture.png",
        ];
        foreach (string relative in expected)
        {
            Assert.True(FileExists(fixture.SubPath(relative)), relative);
        }

        // A data reference is already inside the copied document, and one climbing out of the
        // model's own directory would land outside the sources tree.
        Assert.False(FileExists(fixture.SubPath("Sources/escapes/out.png")));
        Assert.False(FileExists(fixture.SubPath("Sources/character/escapes/out.png")));
    }

    /// Imports once and returns the Prop mesh's geometry stream.
    private static void ImportAndRead(string scratch, bool deferred, List<byte> outBytes)
    {
        using ImportFixture fixture = new ImportFixture(scratch);
        string dropped = WriteSource(fixture);

        // The SAME prepared model both ways, so the only variable is when its geometry is built:
        // deferring parks the work, and no writes list does it during the call.
        LoadedModel payload = new LoadedModel();
        ModelFixture.Character(payload.Model);

        List<DeferredImportWrite> writes = [];

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, payload, deferred ? writes : null);
        Assert.True(imported.IsOk);
        foreach (DeferredImportWrite write in writes)
        {
            Assert.True(write.Execute().IsOk, write.Label);
        }

        Group group = imported.Value.OwningGroup;
        Instance? prop = group.GetInstance("Prop");
        Assert.NotNull(prop);
        Core.IO.IStream? stream = prop.ReadData(MeshAssetStorage.GeometryStreamName);
        Assert.NotNull(stream);
        try
        {
            int size = (int)stream.Size();
            CollectionsMarshal.SetCount(outBytes, size);
            if (size > 0)
            {
                Assert.Equal(size, stream.Read(CollectionsMarshal.AsSpan(outBytes)));
            }
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
