using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.VFS;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.Geometry.Pipeline.Tests;

/// The level of detail chain from the stored record to the runtime mesh.
public sealed class MeshLodWireTests
{
    private const string Root = "scratch_geometry_lod";
    private const string AssetType = "Diligent.Geometry.Pipeline.StaticMeshAsset";

    /// The chain survives the sidecar, and the fill SLICES it: level one draws its own range and
    /// inherits the material and primitive of the submesh it refines.
    [Fact]
    public void TheSidecarCarriesTheChainAndTheFillSlicesIt()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            GeometryPipeline.RegisterAll();
            GeometryResources.RegisterAll();

            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new XmlSerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(mount, serializers, "xasset");
                Instance? instance = database.RootGroup.CreateInstance("fan", AssetType);
                Assert.NotNull(instance);
                id = instance.Id;

                StaticMeshAsset asset = new StaticMeshAsset();
                MeshSourceFixture.TwoLevelFan(asset.Source);
                Assert.True(MeshAssetStorage.WriteStatic(instance, asset).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(mount, serializers, "xasset");
            Instance? stored = reopened.GetInstance(id);
            Assert.NotNull(stored);

            StaticMeshAsset? asset2 = stored.ReadObject() as StaticMeshAsset;
            Assert.NotNull(asset2);
            Assert.True(MeshAssetStorage.EnsureStaticLoaded(stored, asset2).IsOk);

            Assert.Equal(2u, asset2.Source.LodCount);
            Assert.Single(asset2.Source.LodStart);
            Assert.Equal(9, asset2.Source.LodStart[0]);
            Assert.Equal(3, asset2.Source.LodIndexCount[0]);
            Assert.Equal(2, asset2.Source.LodCoverage.Count);
            Assert.True(Abs(asset2.Source.LodCoverage[1] - 0.25f) < 0.001f);

            StaticMesh mesh = new StaticMesh();
            asset2.Source.FillStatic(mesh);
            Assert.Equal(2u, mesh.LodCount);
            Assert.Equal(1, mesh.SubMeshesForLod(0).Length);
            Assert.Equal(9, mesh.SubMeshesForLod(0)[0].IndexCount);
            Assert.Equal(1, mesh.SubMeshesForLod(1).Length);
            Assert.Equal(9, mesh.SubMeshesForLod(1)[0].StartIndex);
            Assert.Equal(3, mesh.SubMeshesForLod(1)[0].IndexCount);
            Assert.Equal(7, mesh.SubMeshesForLod(1)[0].MaterialIndex);

            // A level past the end CLAMPS to the coarsest rather than reading off the end.
            Assert.Equal(9, mesh.SubMeshesForLod(9)[0].StartIndex);

            // And capturing the mesh back yields the same chain, so an edit round trip is
            // lossless.
            StaticMeshSource recaptured = new StaticMeshSource();
            StaticMeshSource.FromMesh(mesh, recaptured);
            Assert.Equal(2u, recaptured.LodCount);
            Assert.Single(recaptured.LodStart);
            Assert.Equal(9, recaptured.LodStart[0]);
            Assert.Equal(2, recaptured.LodCoverage.Count);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// A malformed chain COLLAPSES to one level rather than indexing off the end: the mesh still
    /// renders, at its base level, which is what a player needs from broken data.
    [Fact]
    public void AMalformedChainCollapsesToOneLevel()
    {
        StaticMeshSource pastTheEnd = new StaticMeshSource();
        MeshSourceFixture.TwoLevelFan(pastTheEnd);
        pastTheEnd.LodIndexCount[0] = 99;
        StaticMesh mesh = new StaticMesh();
        pastTheEnd.FillStatic(mesh);
        Assert.Equal(1u, mesh.LodCount);
        Assert.Empty(mesh.LodSubMeshes);

        // The base, as a fallback.
        Assert.Equal(9, mesh.SubMeshesForLod(1)[0].IndexCount);

        StaticMeshSource shortCoverage = new StaticMeshSource();
        MeshSourceFixture.TwoLevelFan(shortCoverage);
        shortCoverage.LodCoverage.RemoveAt(shortCoverage.LodCoverage.Count - 1);
        StaticMesh second = new StaticMesh();
        shortCoverage.FillStatic(second);
        Assert.Equal(1u, second.LodCount);

        StaticMeshSource chainless = new StaticMeshSource();
        MeshSourceFixture.TwoLevelFan(chainless);
        chainless.LodCount = 1;
        chainless.LodStart.Clear();
        chainless.LodIndexCount.Clear();
        chainless.LodCoverage.Clear();
        StaticMesh third = new StaticMesh();
        chainless.FillStatic(third);
        Assert.Equal(1u, third.LodCount);

        // The base level's view.
        Assert.Equal(1, third.SubMeshesForLod(1).Length);
    }

    [Fact]
    public void TheRecordRoundTripsTheWholeChain()
    {
        StaticMeshSource authored = new StaticMeshSource();
        MeshSourceFixture.TwoLevelFan(authored);

        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
            VersionedPayload.Begin(writer, StaticMeshSource.StableTypeId,
                StaticMeshSource.DataVersion);
            ((ISerializable)authored).Serialize(writer);
            VersionedPayload.End(writer);
            Assert.True(writer.IsPayloadOk);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        StaticMeshSource loaded = new StaticMeshSource();
        {
            BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
            VersionedPayload.Begin(reader, StaticMeshSource.StableTypeId,
                StaticMeshSource.DataVersion);
            ((ISerializable)loaded).Serialize(reader);
            VersionedPayload.End(reader);
            Assert.True(reader.IsPayloadOk);
        }

        Assert.Equal(2u, loaded.LodCount);
        Assert.Single(loaded.LodStart);
        Assert.Equal(9, loaded.LodStart[0]);
        Assert.Equal(3, loaded.LodIndexCount[0]);
        Assert.Equal(2, loaded.LodCoverage.Count);
    }

    /// The optimiser reorders the BASE without disturbing the levels that follow it in the same
    /// buffer.
    [Fact]
    public void TheOptimiserPreservesEveryLevelOfAChain()
    {
        StaticMeshSource source = new StaticMeshSource();
        MeshSourceFixture.TwoLevelFan(source);

        List<Float3> levelBefore = [];
        for (int i = 0; i < 3; i++)
        {
            levelBefore.Add(MeshSourceFixture.PositionOf(source, source.IndexData[9 + i]));
        }

        MeshOptimize.OptimizeStaticMeshSource(source);

        Assert.Equal(9, source.LodStart[0]);
        Assert.Equal(3, source.LodIndexCount[0]);
        foreach (uint index in source.IndexData)
        {
            Assert.True(index < 5);
        }

        // The level is ONE triangle, which the cache pass may rotate, so it is compared as a set of
        // corners rather than a sequence.
        List<Float3> levelAfter = [];
        for (int i = 0; i < 3; i++)
        {
            levelAfter.Add(MeshSourceFixture.PositionOf(source, source.IndexData[9 + i]));
        }

        foreach (Float3 position in levelBefore)
        {
            Assert.Contains(position, levelAfter);
        }
    }
}
