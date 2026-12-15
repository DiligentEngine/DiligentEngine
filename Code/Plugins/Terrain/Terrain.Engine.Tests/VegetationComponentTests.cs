using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Core.IO;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Heightfield;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.Serialization.Serializing;

namespace Terrain.Tests;

/// The layer manager: one set per layer and chunk in range, the splat picking the chunks, the
/// fade prefix, region scoped regrow, the build budget, and what extracts nothing.
public class VegetationComponentTests
{
    /// Two by two chunks.
    private const int Grid = 129;

    /// A metre per quad, so the chunks are 64 by 64 metres, centred on the origin.
    private const float World = 128.0f;

    [Fact]
    public void OneSetPerLayerAndChunkInRangeAndTheSplatPicksTheChunks()
    {
        using Fixture f = new Fixture();
        f.Manager.SetBuildBudget(100);
        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];

        // Headless: every chunk is in range, and only the painted half grows, so the two
        // chunks on that side emit while the other two scatter to nothing.
        f.Extract(snapshot, null, sets);

        // All four chunks scattered.
        Assert.Equal(4u, f.Manager.BuildCount);
        Assert.Equal(2, sets.Count);
        Assert.Equal(2, f.Manager.BuiltSetCount);
        Assert.Equal(TotalInstances(sets), (uint)f.Manager.InstanceCount);
        foreach (MultiMeshRenderData s in sets)
        {
            Assert.NotEqual(0u, s.Key);

            // The layer's window, which the vertex shaders dissolve against per instance.
            Assert.Equal(40.0f, s.FadeStart, 0.01f);
            Assert.Equal(80.0f, s.FadeEnd, 0.01f);

            // The splat share is one on the painted half, so every candidate is kept.
            Assert.Equal(1024u, s.InstanceCount);
            Assert.False(s.Transforms.IsEmpty);
            Assert.Same(f.Mesh, s.Mesh);
            Assert.True(s.Version > 0);

            // The grass default.
            Assert.False(s.CastShadows);
            Assert.Equal(RenderCategories.Opaque, s.Category);

            // The painted chunks.
            Assert.True(s.WorldCenter.X < 0.0f);
            Assert.True(s.WorldRadius > 32.0f);
            Assert.Equal(f.Terrain.Index, EntityTag.Index(s.EntityId));

            ReadOnlySpan<Float4x4> transforms = s.Transforms.Span;
            for (uint i = 0; i < s.InstanceCount; i++)
            {
                Assert.True(transforms[(int)i][3, 0] < 0.0f);
                Assert.Equal(2.0f, transforms[(int)i][3, 1], 0.05f);
            }
        }

        Assert.NotEqual(sets[1].Key, sets[0].Key);

        // A rock layer casts.
        f.Layer.CastShadows = true;
        f.Extract(snapshot, null, sets);
        Assert.Equal(2, sets.Count);
        Assert.True(sets[0].CastShadows);

        // A fade or shadow change never rescatters.
        Assert.Equal(4u, f.Manager.BuildCount);

        // A second extraction re-emits the same sets: the same keys and versions, so the
        // renderer re-uploads nothing.
        ulong key0 = sets[0].Key;
        uint version0 = sets[0].Version;
        f.Extract(snapshot, null, sets);
        Assert.Equal(2, sets.Count);
        Assert.Equal(key0, sets[0].Key);
        Assert.Equal(version0, sets[0].Version);
    }

    [Fact]
    public void TheFadePrefixThinsByDistanceAndOutOfRangeChunksAreAbsent()
    {
        // Uniform, so all four chunks grow.
        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(100);
        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];

        // The view over one chunk's centre: that chunk is at no distance, the diagonal one is
        // inside the fade, so it draws a partial prefix while the near ones are full.
        Float3 near = new Float3(-32.0f, 12.0f, -32.0f);
        f.Extract(snapshot, near, sets);
        Assert.Equal(4, sets.Count);
        int full = 0;
        int partial = 0;
        foreach (MultiMeshRenderData s in sets)
        {
            Assert.True(s.InstanceCount > 0);
            Assert.True(s.InstanceCount <= 1024);
            if (s.InstanceCount == 1024)
            {
                full++;
            }
            else
            {
                partial++;
            }
        }

        Assert.True(full >= 1);
        Assert.True(partial >= 1);

        // Far away nothing is in range and nothing new is built: a hidden viewport never
        // grows anything.
        ulong builds = f.Manager.BuildCount;
        Float3 far = new Float3(2000.0f, 12.0f, 0.0f);
        f.Extract(snapshot, far, sets);
        Assert.Empty(sets);
        Assert.Equal(builds, f.Manager.BuildCount);

        // The sets stay cached for the return.
        Assert.Equal(4, f.Manager.BuiltSetCount);

        // Back in range: the cached sets return without a rebuild.
        f.Extract(snapshot, near, sets);
        Assert.Equal(4, sets.Count);
        Assert.Equal(builds, f.Manager.BuildCount);
    }

    [Fact]
    public void AVersionBumpRegrowsOnlyTheTouchedChunksWhenARegionSaysWhich()
    {
        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(100);
        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
        Assert.Equal(4u, f.Manager.BuildCount);

        List<uint> versions = [];
        List<ulong> keys = [];
        foreach (MultiMeshRenderData s in sets)
        {
            versions.Add(s.Version);
            keys.Add(s.Key);
        }

        // A sculpt inside ONE chunk: the bump plus the region rebuilds only it, so its
        // version moves and the other three keep theirs.
        f.Grid.BumpVersion();
        HeightfieldRegion region = new HeightfieldRegion
        {
            MinX = 10,
            MaxX = 20,
            MinZ = 10,
            MaxZ = 20,
        };

        f.Manager.InvalidateRegion(region);
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
        Assert.Equal(5u, f.Manager.BuildCount);
        int bumped = 0;
        foreach (MultiMeshRenderData s in sets)
        {
            for (int i = 0; i < keys.Count; i++)
            {
                if (keys[i] == s.Key)
                {
                    bumped += (s.Version != versions[i]) ? 1 : 0;
                }
            }
        }

        Assert.Equal(1, bumped);

        // A bump with NO region notice regrows everything, the conservative fallback.
        f.Grid.BumpVersion();
        f.Extract(snapshot, null, sets);
        Assert.Equal(9u, f.Manager.BuildCount);

        // A new splat identity regrows every chunk, and a scatter parameter change resets the
        // whole layer.
        SplatWeights splat = MakeHalfSplat();
        f.Resource.Weights.SetDirect(splat);
        f.Extract(snapshot, null, sets);
        Assert.Equal(13u, f.Manager.BuildCount);
        f.Layer.Density = 0.5f;
        f.Extract(snapshot, null, sets);
        Assert.Equal(17u, f.Manager.BuildCount);
        foreach (MultiMeshRenderData s in sets)
        {
            Assert.Equal(2048u, s.InstanceCount);
        }

        // Moving the terrain entity RECOMPOSES, so the versions move without a rescatter.
        f.Scene.SetLocalPosition(f.Terrain, new Float3(100.0f, 0.0f, 0.0f));
        f.Scene.UpdateTransforms();
        f.Extract(snapshot, null, sets);
        Assert.Equal(17u, f.Manager.BuildCount);
        Assert.Equal(4, sets.Count);
        foreach (MultiMeshRenderData s in sets)
        {
            // Shifted along.
            Assert.True(s.WorldCenter.X > 30.0f);
            Assert.True(s.Transforms.Span[0][3, 0] > 30.0f);
        }
    }

    [Fact]
    public void TheBuildBudgetSpreadsAColdStartOverExtractions()
    {
        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(1);
        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];

        f.Extract(snapshot, null, sets);
        Assert.Single(sets);
        Assert.Equal(1u, f.Manager.BuildCount);
        f.Extract(snapshot, null, sets);
        Assert.Equal(2, sets.Count);
        f.Extract(snapshot, null, sets);
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
        Assert.Equal(4u, f.Manager.BuildCount);
        f.Extract(snapshot, null, sets);

        // Warm, so no more builds.
        Assert.Equal(4u, f.Manager.BuildCount);
    }

    [Fact]
    public void NoLayerHiddenOffTerrainOrNoMeshExtractsNothing()
    {
        using Scene bare = new Scene();
        TerrainScene.AddTerrainSceneManagers(bare);
        VegetationScene.AddVegetationSceneManagers(bare);
        TerrainVegetationComponentManager? bareManager =
            bare.GetSystem<TerrainVegetationComponentManager>();
        Assert.NotNull(bareManager);
        bare.Start();
        using ExtractedScene snapshot = new ExtractedScene();
        bareManager.ExtractRenderData(snapshot);
        Assert.Equal(0, snapshot.Size);

        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(100);
        List<MultiMeshRenderData> sets = [];
        f.Layer.Visible = false;
        f.Extract(snapshot, null, sets);
        Assert.Empty(sets);
        f.Layer.Visible = true;
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);

        // A hidden COMPONENT draws nothing either, and its layers keep their caches.
        f.SetComponentVisible(false);
        f.Extract(snapshot, null, sets);
        Assert.Empty(sets);
        Assert.Equal(4, f.Manager.BuiltSetCount);
        f.SetComponentVisible(true);

        // An inactive entity is absent.
        f.Scene.SetActive(f.Terrain, false);
        f.Extract(snapshot, null, sets);
        Assert.Empty(sets);
        f.Scene.SetActive(f.Terrain, true);
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);

        // No mesh: nothing to instance.
        f.Layer.Mesh.SetDirect(null);
        f.Extract(snapshot, null, sets);
        Assert.Empty(sets);

        // A removed component drops every cache.
        f.Layer.Mesh.SetDirect(f.Mesh);
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, f.Manager.BuiltSetCount);
        f.Manager.Remove(f.Terrain);
        f.Extract(snapshot, null, sets);
        Assert.Empty(sets);
        Assert.Equal(0, f.Manager.BuiltSetCount);
    }

    /// Two layer slots are two independent families of sets, and removing one slot drops
    /// exactly its caches while the other keeps drawing.
    [Fact]
    public void TwoLayerSlotsAreTwoFamiliesAndARemovedSlotDropsItsSets()
    {
        // Uniform, so all four chunks grow.
        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(100);
        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];

        ProceduralVegetationLayer second = new ProceduralVegetationLayer
        {
            Name = "Rocks",
            Placement = VegetationPlacement.Uniform,
            Density = 0.1f,
            MaxSlopeDegrees = 90.0f,
            CastShadows = true,
        };

        second.Mesh.SetDirect(f.Mesh);
        f.ProceduralLayers.Add(second);

        f.Extract(snapshot, null, sets);
        Assert.Equal(8, sets.Count);
        Assert.Equal(8, f.Manager.BuiltSetCount);

        // The slots' keys never collide: the seed hashes the slot index too.
        List<ulong> keys = [];
        foreach (MultiMeshRenderData s in sets)
        {
            Assert.DoesNotContain(s.Key, keys);
            keys.Add(s.Key);
        }

        // Each family keeps its own draw state.
        int casting = 0;
        foreach (MultiMeshRenderData s in sets)
        {
            casting += s.CastShadows ? 1 : 0;
        }

        Assert.Equal(4, casting);

        // A hidden SLOT keeps its sets and stops drawing; the other is untouched.
        second.Visible = false;
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
        Assert.Equal(8, f.Manager.BuiltSetCount);
        second.Visible = true;

        // Removing the slot drops exactly its caches.
        f.ProceduralLayers.RemoveAt(1);
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
        Assert.Equal(4, f.Manager.BuiltSetCount);
    }

    /// A mask bump regrows like a splat bump, and a footprint rect regrows only the chunks it
    /// covers: that is what a brush stamp sends, so painting one corner never rescatters the
    /// whole terrain.
    [Fact]
    public void AMaskBumpRegrowsAndAFootprintRectScopesIt()
    {
        // Uniform, so all four chunks grow.
        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(100);
        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];

        VegetationMask mask = new VegetationMask(64, 64, 1);
        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                mask.SetDensity(0, x, y, 255);
            }
        }

        f.SetMask(mask);
        f.Layer.Placement = VegetationPlacement.Mask;
        f.Layer.MaskPlane = 0;

        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
        ulong built = f.Manager.BuildCount;

        // A mask version bump with no region notice regrows every chunk.
        mask.BumpVersion();
        f.Extract(snapshot, null, sets);
        Assert.Equal(built + 4, f.Manager.BuildCount);

        // A footprint rect over ONE corner regrows only the chunks it touches.
        ulong scoped = f.Manager.BuildCount;
        mask.BumpVersion();
        f.Manager.InvalidateFootprint(0.02f, 0.02f, 0.08f, 0.08f, f.Grid.Size);
        f.Extract(snapshot, null, sets);
        Assert.Equal(scoped + 1, f.Manager.BuildCount);

        // A degenerate rect or a degenerate grid is a no op, so nothing regrows at all.
        ulong quiet = f.Manager.BuildCount;
        mask.BumpVersion();

        // Inverted.
        f.Manager.InvalidateFootprint(0.5f, 0.5f, 0.1f, 0.1f, f.Grid.Size);
        f.Extract(snapshot, null, sets);
        Assert.Equal(quiet + 4, f.Manager.BuildCount);
    }

    /// A PROP layer draws what was placed, bucketed by position, and re-buckets when the
    /// placed set changes.
    [Fact]
    public void APropLayerBucketsItsPlacedInstancesAndReBucketsOnAChange()
    {
        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(100);

        // The grass out of the way: the props are what is measured.
        f.Layer.Visible = false;
        PropVegetationLayer rocks = f.AddPropLayer();
        rocks.ScaleRange = new Float2(1.0f, 1.0f);

        // Three props in the negative chunk and one in the positive one; the other two chunks
        // hold none.
        rocks.Instances.Add(Float4x4.Translation(new Float3(-40.0f, 2.0f, -40.0f)));
        rocks.Instances.Add(Float4x4.Translation(new Float3(-10.0f, 2.0f, -50.0f)));
        rocks.Instances.Add(Float4x4.Translation(new Float3(-30.0f, 2.0f, -1.0f)));
        rocks.Instances.Add(Float4x4.Translation(new Float3(20.0f, 2.0f, 20.0f)));

        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];
        f.Extract(snapshot, null, sets);
        Assert.Equal(2, sets.Count);

        int three = 0;
        int one = 0;
        foreach (MultiMeshRenderData set in sets)
        {
            if (set.InstanceCount == 3)
            {
                three++;
                Assert.True(set.WorldCenter.X < 0.0f);
                Assert.True(set.WorldCenter.Z < 0.0f);
                for (int i = 0; i < 3; i++)
                {
                    Assert.True(set.Transforms.Span[i][3, 0] < 0.0f,
                        "each prop in its own chunk");
                }
            }
            else if (set.InstanceCount == 1)
            {
                one++;
                Assert.Equal(20.0f, set.Transforms.Span[0][3, 0], 0.01f);
            }
        }

        Assert.Equal(1, three);
        Assert.Equal(1, one);
        Assert.Equal(4u, f.Manager.BuildCount);

        // Unchanged instances rebuild nothing; a stroke, which is a new instance, re-buckets
        // the whole layer.
        f.Extract(snapshot, null, sets);
        Assert.Equal(4u, f.Manager.BuildCount);
        rocks.Instances.Add(Float4x4.Translation(new Float3(50.0f, 2.0f, -50.0f)));
        f.Extract(snapshot, null, sets);
        Assert.Equal(8u, f.Manager.BuildCount);
        Assert.Equal(3, sets.Count);

        // Erasing back to the old content is another hash and another re-bucket.
        rocks.Instances.RemoveAt(4);
        f.Extract(snapshot, null, sets);
        Assert.Equal(2, sets.Count);

        // The fade prefix applies as it does to any set: a distant view thins the props away.
        Float3 far = new Float3(2000.0f, 5.0f, 0.0f);
        f.Extract(snapshot, far, sets);
        Assert.Empty(sets);
    }

    /// The authored props ride the wire with their layer.
    [Fact]
    public void TheAuthoredInstancesRoundTrip()
    {
        MemoryStream blob = new MemoryStream();
        {
            PropVegetationLayer authored = new PropVegetationLayer
            {
                Name = "Rocks",
                MaxSlopeDegrees = 12.5f,
            };

            authored.Instances.Add(Float4x4.Translation(new Float3(1.0f, 2.0f, 3.0f)));
            authored.Instances.Add(Float4x4.Translation(new Float3(7.0f, 2.0f, 3.0f)));

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            authored.Serialize(writer);
            Assert.True(writer.IsOk);
        }

        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        PropVegetationLayer loaded = new PropVegetationLayer();
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        loaded.Serialize(reader);
        Assert.True(reader.IsOk);

        Assert.Equal("Rocks", loaded.Name);
        Assert.Equal(12.5f, loaded.MaxSlopeDegrees, 0.01f);
        Assert.Equal(2, loaded.Instances.Count);
        Assert.Equal(7.0f, loaded.Instances[1][3, 0], 0.01f);
    }

    /// An invalidated set keeps drawing what it had until its rebuild's turn comes, so a
    /// brush stroke never blinks the ground out from under itself; props rebuild whole.
    [Fact]
    public void AnInvalidatedSetKeepsDrawingUntilItsRebuildLands()
    {
        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(100);
        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];

        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
        Assert.Equal(4u, f.Manager.BuildCount);

        // A sculpt, which dirties every chunk, under a budget of one: every frame still draws
        // all four sets, the three not yet rebuilt showing what they had, while one rebuilds
        // per extraction.
        f.Manager.SetBuildBudget(1);
        f.Grid.BumpVersion();
        for (uint frame = 1; frame <= 4; frame++)
        {
            f.Extract(snapshot, null, sets);
            Assert.Equal(4, sets.Count);
            Assert.Equal(4u + frame, f.Manager.BuildCount);
        }

        f.Extract(snapshot, null, sets);
        Assert.Equal(8u, f.Manager.BuildCount);

        // A COLD set, never built, still waits its turn: a fresh layer under the same budget.
        ProceduralVegetationLayer flowers = new ProceduralVegetationLayer
        {
            Name = "Flowers",
            Placement = VegetationPlacement.Uniform,
            Density = f.Layer.Density,
            MaxSlopeDegrees = 90.0f,
            FadeStart = f.Layer.FadeStart,
            FadeEnd = f.Layer.FadeEnd,
        };

        flowers.Mesh.SetDirect(f.Mesh);
        f.ProceduralLayers.Add(flowers);
        f.Extract(snapshot, null, sets);
        Assert.Equal(5, sets.Count);

        // Authored props re-bucket outside the budget, so a stroke lands whole in one
        // extraction.
        f.ProceduralLayers.RemoveAt(1);

        // The grass out of the way: the props are what is measured.
        f.Layer.Visible = false;
        PropVegetationLayer props = f.AddPropLayer();
        for (int i = 0; i < 4; i++)
        {
            props.Instances.Add(Float4x4.Translation(new Float3(
                ((i % 2) == 0) ? -30.0f : 30.0f, 2.0f, (i < 2) ? -30.0f : 30.0f)));
        }

        // A fresh layer buckets all four chunks on its first extraction.
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);

        ulong builds = f.Manager.BuildCount;
        props.Instances.Add(Float4x4.Translation(new Float3(-31.0f, 2.0f, -31.0f)));
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
        Assert.Equal(builds + 4, f.Manager.BuildCount);
        Assert.Equal(5u, TotalInstances(sets));
    }

    /// A freshly added PROCEDURAL layer follows the plane you paint: exactly what the
    /// inspector's add button makes, plus a mesh, grows nothing until that plane has paint.
    [Fact]
    public void AFreshProceduralLayerGrowsNothingUntilItsPlaneIsPainted()
    {
        // The splat has palette nought painted, so a Splat default would grow at once.
        using Fixture f = new Fixture();
        f.Manager.SetBuildBudget(100);

        ProceduralVegetationLayer fresh = new ProceduralVegetationLayer
        {
            MaxSlopeDegrees = 90.0f,
        };

        fresh.Mesh.SetDirect(f.Mesh);
        Assert.Equal(VegetationPlacement.Mask, fresh.Placement);
        Assert.Equal(VegetationPlacement.Mask, fresh.ToScatterLayer().Placement);
        f.ProceduralLayers.Add(fresh);

        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];
        f.Extract(snapshot, null, sets);
        Assert.Equal(2, sets.Count);

        // Choosing a source it can actually read makes it grow like the grass.
        fresh.Placement = VegetationPlacement.Splat;
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
    }

    /// Cutting a hole bumps the version, so every set regrows, and the regrown scatter leaves
    /// the cut cells bare. Uniform and splat placed alike.
    [Fact]
    public void CuttingAHoleRegrowsTheLayerWithNothingInsideTheCut()
    {
        foreach (bool withSplat in new[] { false, true })
        {
            using Fixture f = new Fixture(withSplat);
            f.Manager.SetBuildBudget(100);
            using ExtractedScene snapshot = new ExtractedScene();
            List<MultiMeshRenderData> sets = [];

            // The splat half is x < 0, so only two of the four chunks grow there.
            int grown = withSplat ? 2 : 4;
            f.Extract(snapshot, null, sets);
            Assert.Equal(grown, sets.Count);
            uint before = TotalInstances(sets);
            Assert.True(before > 0);
            Assert.True(CountInside(sets, 10.0f, withSplat) > 0,
                "grass grew where the cut goes");

            // 24 across the centre, all chunks.
            HeightfieldHoles.Cut(f.Grid, 0.0f, 0.0f, 12.0f);
            Assert.True(f.Grid.HasHoles);

            f.Extract(snapshot, null, sets);
            Assert.Equal(grown, sets.Count);

            // All four chunks are scattered either way; only the ones that grew anything
            // emit a set, so the build count is four and then four again.
            Assert.Equal(8u, f.Manager.BuildCount);

            // A two metre margin in from the rim, so no rounding sits on the boundary.
            Assert.Equal(0u, CountInside(sets, 10.0f));
            Assert.True(TotalInstances(sets) < before);
        }
    }

    /// A STAMPED prop over a cut does not draw, and comes back with the fill.
    ///
    /// The authored list is left alone, a terrain brush not being an editor of vegetation
    /// data, so the eraser can still reach the prop through the hole; the bucketed set simply
    /// leaves it out while its cell is cut.
    [Fact]
    public void AStampedPropOverACutDoesNotDrawAndComesBackWithTheFill()
    {
        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(100);

        // The grass out of the way: the props are what is measured.
        f.Layer.Visible = false;

        PropVegetationLayer rocks = f.AddPropLayer();
        rocks.ScaleRange = new Float2(1.0f, 1.0f);
        rocks.Instances.Add(Float4x4.Translation(new Float3(-40.0f, 2.0f, -40.0f)));
        rocks.Instances.Add(Float4x4.Translation(new Float3(-20.0f, 2.0f, -20.0f)));
        rocks.Instances.Add(Float4x4.Translation(new Float3(20.0f, 2.0f, 20.0f)));

        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];
        f.Extract(snapshot, null, sets);
        Assert.Equal(3u, TotalInstances(sets));

        // Under the second prop alone.
        HeightfieldHoles.Cut(f.Grid, -20.0f, -20.0f, 3.0f);
        f.Extract(snapshot, null, sets);
        Assert.Equal(2u, TotalInstances(sets));
        Assert.Equal(3, f.PropLayers[0].Instances.Count);
        foreach (MultiMeshRenderData set in sets)
        {
            ReadOnlySpan<Float4x4> transforms = set.Transforms.Span;
            for (uint i = 0; i < set.InstanceCount; i++)
            {
                Assert.NotEqual(-20.0f, transforms[(int)i][3, 0]);
            }
        }

        HeightfieldHoles.Fill(f.Grid, -20.0f, -20.0f, 3.0f);
        f.Extract(snapshot, null, sets);
        Assert.Equal(3u, TotalInstances(sets));
    }

    /// A hand written VERSION ONE payload, the single list layout, splits into the two lists
    /// and re-saves as the current version.
    ///
    /// The bytes are laid out here rather than captured from an old build, so the test
    /// describes the layout it claims to read: a chain of one entry at version 1, then the
    /// mask, then the layer array in version 1's field order, then visible.
    [Fact]
    public void AVersionOnePayloadSplitsIntoTheTwoLists()
    {
        MemoryStream blob = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);

            // The envelope the component manager would have written under version 1.
            VersionedPayload.Begin(writer, TypeId.Of("terrainVegetation"), 1);

            Guid maskId = Guid.Empty;
            SerializeValue(writer, "mask", ref maskId);

            uint count = 2;
            writer.Key("layers");
            writer.BeginArray(ref count);

            // Splat: a procedural layer; then the retired Scattered: a prop layer.
            WriteLayerV1(writer, "Grass", 1, 7);
            WriteLayerV1(writer, "Rocks", 3, 0);
            writer.EndArray();

            bool visible = true;
            SerializeValue(writer, "visible", ref visible);
            VersionedPayload.End(writer);
            Assert.True(writer.IsOk);
        }

        // Read it back THROUGH the manager, which is what applies the floor.
        using Scene scene = new Scene();
        VegetationScene.AddVegetationSceneManagers(scene);
        TerrainVegetationComponentManager manager =
            scene.GetSystem<TerrainVegetationComponentManager>()!;
        EntityHandle entity = scene.CreateEntity("terrain");
        _ = manager.Add(entity);

        Assert.Equal(0, blob.Seek(0, System.IO.SeekOrigin.Begin));
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        manager.ReadComponent(reader, entity);
        Assert.True(reader.IsOk, "the version one payload was accepted by the floor");

        List<ProceduralVegetationLayer> procedural = manager.Get(entity).ProceduralLayers!;
        List<PropVegetationLayer> props = manager.Get(entity).PropLayers!;
        Assert.Single(procedural);
        Assert.Single(props);
        Assert.Equal("Grass", procedural[0].Name);
        Assert.Equal(VegetationPlacement.Splat, procedural[0].Placement);
        Assert.Equal(7u, procedural[0].SplatLayer);
        Assert.Equal("Rocks", props[0].Name);
        Assert.Single(props[0].Instances);

        // And what goes back out is the current version, in the new shape.
        MemoryStream resaved = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(resaved, SerializeMode.Write);
            manager.WriteComponent(writer, entity);
            Assert.True(writer.IsOk);
        }

        using Scene second = new Scene();
        VegetationScene.AddVegetationSceneManagers(second);
        TerrainVegetationComponentManager secondManager =
            second.GetSystem<TerrainVegetationComponentManager>()!;
        EntityHandle secondEntity = second.CreateEntity("terrain");
        _ = secondManager.Add(secondEntity);
        Assert.Equal(0, resaved.Seek(0, System.IO.SeekOrigin.Begin));
        BinarySerializer back = new BinarySerializer(resaved, SerializeMode.Read);
        secondManager.ReadComponent(back, secondEntity);
        Assert.True(back.IsOk, "the re-saved payload reads as the current version");

        Assert.Single(secondManager.Get(secondEntity).ProceduralLayers!);
        Assert.Single(secondManager.Get(secondEntity).PropLayers!);
        Assert.Single(secondManager.Get(secondEntity).PropLayers![0].Instances);
    }

    /// A layer's materials, one per mesh slot, reach the snapshot as a mesh component's do:
    /// one is the whole mesh's, more than one routes the submeshes, and none draws the default.
    [Fact]
    public void ALayersMaterialsRouteItsSubmeshesOnlyWhenThereIsMoreThanOne()
    {
        using Fixture f = new Fixture();
        f.Manager.SetBuildBudget(100);
        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];
        Material bark = MaterialPresets.CreatePbr("bark",
            new Float4(0.4f, 0.25f, 0.1f, 1.0f), 0.0f, 0.9f);
        Material needles = MaterialPresets.CreatePbr("needles",
            new Float4(0.1f, 0.4f, 0.15f, 1.0f), 0.0f, 0.8f);

        // None: the default material, no routing.
        f.Extract(snapshot, null, sets);
        Assert.NotEmpty(sets);
        Assert.Null(sets[0].Material);
        Assert.True(sets[0].SubmeshMaterials.IsEmpty);
        Assert.Equal(0, sets[0].SubmeshMaterialCount);

        // One: the whole mesh's material, still no routing, so the batching stays intact.
        Ref<Material> barkRef = new Ref<Material>(Guid.Empty);
        barkRef.SetDirect(bark);
        f.Layer.Materials.Add(barkRef);
        f.Extract(snapshot, null, sets);
        Assert.Same(bark, sets[0].Material);
        Assert.True(sets[0].SubmeshMaterials.IsEmpty);
        Assert.Equal(0, sets[0].SubmeshMaterialCount);

        // Two: slot by slot.
        Ref<Material> needlesRef = new Ref<Material>(Guid.Empty);
        needlesRef.SetDirect(needles);
        f.Layer.Materials.Add(needlesRef);
        f.Extract(snapshot, null, sets);
        Assert.Same(bark, sets[0].Material);
        Assert.Equal(2, sets[0].SubmeshMaterialCount);
        Assert.Same(bark, sets[0].SubmeshMaterials.Span[0]);
        Assert.Same(needles, sets[0].SubmeshMaterials.Span[1]);
    }

    /// A hand written VERSION TWO payload: each layer carried one optional material, which
    /// becomes the list's one entry (nil, none), with the fields after it still in line.
    [Fact]
    public void AVersionTwoPayloadsSingleMaterialBecomesTheListsOneEntry()
    {
        Guid materialId = new Guid(0x11111111, 0x2222, 0x3333, 0x44, 0x55, 0x66, 0x77, 0x88,
            0x99, 0xAA, 0xBB);
        MemoryStream blob = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            VersionedPayload.Begin(writer, TypeId.Of("terrainVegetation"), 2);

            Guid maskId = Guid.Empty;
            SerializeValue(writer, "mask", ref maskId);

            uint procedural = 1;
            writer.Key("proceduralLayers");
            writer.BeginArray(ref procedural);
            WriteLayerBaseV2(writer, "Pines", materialId);
            VegetationPlacement placement = VegetationPlacement.Splat;
            writer.Key("placement");
            SerializeEnum(writer, ref placement);
            uint splatLayer = 2;
            SerializeValue(writer, "splatLayer", ref splatLayer);
            float splatThreshold = 0.4f;
            SerializeValue(writer, "splatThreshold", ref splatThreshold);
            uint maskPlane = 0;
            SerializeValue(writer, "maskPlane", ref maskPlane);
            float density = 0.025f;
            SerializeValue(writer, "density", ref density);
            writer.EndArray();

            uint props = 1;
            writer.Key("propLayers");
            writer.BeginArray(ref props);
            WriteLayerBaseV2(writer, "Rocks", Guid.Empty);
            List<Float4x4> instances = [Float4x4.Identity()];
            writer.Key("instances");
            SerializeList(writer, instances);
            writer.EndArray();

            bool visible = true;
            SerializeValue(writer, "visible", ref visible);
            VersionedPayload.End(writer);
            Assert.True(writer.IsOk);
        }

        using Scene scene = new Scene();
        VegetationScene.AddVegetationSceneManagers(scene);
        TerrainVegetationComponentManager manager =
            scene.GetSystem<TerrainVegetationComponentManager>()!;
        EntityHandle entity = scene.CreateEntity("terrain");
        _ = manager.Add(entity);
        Assert.Equal(0, blob.Seek(0, System.IO.SeekOrigin.Begin));
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        manager.ReadComponent(reader, entity);
        Assert.True(reader.IsOk, "the version two payload was accepted");

        ProceduralVegetationLayer pines = manager.Get(entity).ProceduralLayers![0];
        Assert.Single(pines.Materials);
        Assert.Equal(materialId, pines.Materials[0].Id);
        Assert.Equal("Pines", pines.Name);
        Assert.Equal(VegetationPlacement.Splat, pines.Placement);
        Assert.Equal(2u, pines.SplatLayer);
        Assert.Equal(0.025f, pines.Density, 1e-6f);

        PropVegetationLayer rocks = manager.Get(entity).PropLayers![0];
        Assert.Empty(rocks.Materials);
        Assert.Single(rocks.Instances);
    }

    /// A version 3 layer has no collision fields: it reads as scenery, and the reader does not
    /// run on into the fields after it. Version 4 round-trips them.
    [Fact]
    public void AVersionThreeLayerReadsAsSceneryAndVersionFourRoundTripsItsCollision()
    {
        MemoryStream blob = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            VersionedPayload.Begin(writer, TypeId.Of("terrainVegetation"), 3);
            Guid maskId = Guid.Empty;
            SerializeValue(writer, "mask", ref maskId);
            uint procedural = 0;
            writer.Key("proceduralLayers");
            writer.BeginArray(ref procedural);
            writer.EndArray();
            uint props = 1;
            writer.Key("propLayers");
            writer.BeginArray(ref props);
            WriteLayerBaseV3(writer, "Pines");
            List<Float4x4> instances = [Float4x4.Identity()];
            writer.Key("instances");
            SerializeList(writer, instances);
            writer.EndArray();
            bool visible = false;
            SerializeValue(writer, "visible", ref visible);
            VersionedPayload.End(writer);
            Assert.True(writer.IsOk);
        }

        using Scene scene = new Scene();
        VegetationScene.AddVegetationSceneManagers(scene);
        TerrainVegetationComponentManager manager =
            scene.GetSystem<TerrainVegetationComponentManager>()!;
        EntityHandle old = scene.CreateEntity("old");
        _ = manager.Add(old);
        Assert.Equal(0, blob.Seek(0, System.IO.SeekOrigin.Begin));
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        manager.ReadComponent(reader, old);
        Assert.True(reader.IsOk, "the version three payload was accepted");
        PropVegetationLayer pines = manager.Get(old).PropLayers![0];
        Assert.Equal(0.0f, pines.CollisionRadius);
        Assert.Equal(0.0f, pines.CollisionHeight);
        Assert.Equal(0, pines.CollisionGroup);
        Assert.Single(pines.Instances);
        Assert.False(manager.Get(old).Visible, "the fields after the layers still line up");

        // The current version writes and reads the collision.
        pines.CollisionRadius = 0.35f;
        pines.CollisionHeight = 6.0f;
        pines.CollisionGroup = 5;
        MemoryStream current = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(current, SerializeMode.Write);
            manager.WriteComponent(writer, old);
            Assert.True(writer.IsOk);
        }

        EntityHandle fresh = scene.CreateEntity("fresh");
        _ = manager.Add(fresh);
        Assert.Equal(0, current.Seek(0, System.IO.SeekOrigin.Begin));
        BinarySerializer again = new BinarySerializer(current, SerializeMode.Read);
        manager.ReadComponent(again, fresh);
        Assert.True(again.IsOk);
        PropVegetationLayer read = manager.Get(fresh).PropLayers![0];
        Assert.Equal(0.35f, read.CollisionRadius, 1e-6f);
        Assert.Equal(6.0f, read.CollisionHeight, 1e-6f);
        Assert.Equal(5, read.CollisionGroup);
    }

    /// A prop layer's capsules: one per placed instance, its radius and height scaled with the
    /// instance, in the layer's group, standing on the instance's foot; a moved terrain moves
    /// them.
    [Fact]
    public void APropLayersCapsulesAreScaledGroupedAndFollowTheTerrain()
    {
        using Fixture f = new Fixture(false);

        // The grass is scenery.
        f.Layer.CollisionRadius = 0.0f;
        PropVegetationLayer pines = f.AddPropLayer();
        pines.CollisionRadius = 0.3f;
        pines.CollisionHeight = 4.0f;
        pines.CollisionGroup = 5;
        pines.Instances.Add(Float4x4.Translation(new Float3(-40.0f, 2.0f, -40.0f)));
        pines.Instances.Add(Float4x4.Scale(new Float3(2.0f, 2.0f, 2.0f))
            * Float4x4.Translation(new Float3(20.0f, 2.0f, 10.0f)));

        List<StaticCapsule> capsules = [];
        Assert.True(f.Manager.CollectStaticCapsules(f.Scene, capsules));
        Assert.Equal(2, capsules.Count);
        int small = 0;
        int big = 0;
        foreach (StaticCapsule c in capsules)
        {
            Assert.Equal(5, c.Group);
            if (System.MathF.Abs(c.Radius - 0.3f) <= 0.01f)
            {
                small++;
                Assert.Equal(4.0f, c.Height, 0.01f);
                Assert.Equal(-40.0f, c.Foot.X, 0.01f);
                Assert.Equal(2.0f, c.Foot.Y, 0.01f);
                Assert.Equal(-40.0f, c.Foot.Z, 0.01f);
            }
            else if (System.MathF.Abs(c.Radius - 0.6f) <= 0.01f)
            {
                big++;
                Assert.Equal(8.0f, c.Height, 0.01f);
                Assert.Equal(20.0f, c.Foot.X, 0.01f);
                Assert.Equal(10.0f, c.Foot.Z, 0.01f);
            }
        }

        Assert.Equal(1, small);
        Assert.Equal(1, big);

        f.Scene.SetLocalPosition(f.Terrain, new Float3(100.0f, 0.0f, 0.0f));
        f.Scene.UpdateTransforms();
        capsules.Clear();
        Assert.True(f.Manager.CollectStaticCapsules(f.Scene, capsules));
        Assert.Equal(2, capsules.Count);
        foreach (StaticCapsule c in capsules)
        {
            float expected = (System.MathF.Abs(c.Radius - 0.3f) <= 0.01f) ? 60.0f : 120.0f;
            Assert.Equal(expected, c.Foot.X, 0.01f);
        }
    }

    /// A procedural layer's capsules are the instances the drawing has, whatever is hidden; an
    /// inactive terrain has none.
    [Fact]
    public void AProceduralLayersCapsulesAreItsDrawnInstancesHiddenOrNot()
    {
        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(100);
        f.Layer.CollisionRadius = 0.2f;
        f.Layer.CollisionHeight = 3.0f;
        f.Layer.CollisionGroup = 2;

        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];
        f.Extract(snapshot, null, sets);
        uint drawn = TotalInstances(sets);
        Assert.True(drawn > 0);
        List<Float3> feet = [];
        foreach (MultiMeshRenderData set in sets)
        {
            ReadOnlySpan<Float4x4> transforms = set.Transforms.Span;
            for (uint i = 0; i < set.InstanceCount; i++)
            {
                feet.Add(new Float3(transforms[(int)i][3, 0], transforms[(int)i][3, 1],
                    transforms[(int)i][3, 2]));
            }
        }

        List<StaticCapsule> capsules = [];
        Assert.True(f.Manager.CollectStaticCapsules(f.Scene, capsules));
        Assert.Equal((int)drawn, capsules.Count);
        foreach (StaticCapsule c in capsules)
        {
            bool found = false;
            foreach (Float3 foot in feet)
            {
                found |= (foot.X == c.Foot.X) && (foot.Y == c.Foot.Y) && (foot.Z == c.Foot.Z);
            }

            Assert.True(found, "each trunk stands on a drawn instance");
            Assert.Equal(2, c.Group);
            Assert.True(c.Radius > 0.0f);
        }

        // Hidden, the layer or the component: still solid.
        f.Layer.Visible = false;
        f.SetComponentVisible(false);
        capsules.Clear();
        Assert.True(f.Manager.CollectStaticCapsules(f.Scene, capsules));
        Assert.Equal((int)drawn, capsules.Count);

        // Inactive: none.
        f.Scene.SetActive(f.Terrain, false);
        capsules.Clear();
        Assert.True(f.Manager.CollectStaticCapsules(f.Scene, capsules));
        Assert.Empty(capsules);
    }

    /// A solid layer whose mesh is named but not resolved is not ready: nothing to hand
    /// physics yet. Scenery with the same mesh is no reason to wait.
    [Fact]
    public void ASolidLayerWithAMeshStillResolvingIsNotReady()
    {
        using Fixture f = new Fixture(false);
        PropVegetationLayer pending = f.AddPropLayer();
        pending.Mesh = new Ref<StaticMesh>(new Guid(0x11111111, 0x2222, 0x3333, 0x44, 0x55,
            0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB));
        pending.Instances.Add(Float4x4.Translation(new Float3(0.0f, 2.0f, 0.0f)));

        List<StaticCapsule> capsules = [];
        Assert.True(f.Manager.CollectStaticCapsules(f.Scene, capsules),
            "scenery: nothing to wait for");
        pending.CollisionRadius = 0.3f;
        pending.CollisionHeight = 4.0f;
        Assert.False(f.Manager.CollectStaticCapsules(f.Scene, capsules));
        pending.Mesh.SetDirect(f.Mesh);
        capsules.Clear();
        Assert.True(f.Manager.CollectStaticCapsules(f.Scene, capsules));
        Assert.Single(capsules);
    }

    /// A reset rebuilt the chunk sets with their version back at 0, so the regrown set came out
    /// at the version its first growth had. The renderer keys sets by chunk and keeps what it
    /// uploaded, so it saw no change and kept drawing the old scatter.
    [Fact]
    public void ALayerResetAndRegrownGivesEveryChunkAVersionItNeverHad()
    {
        using Fixture f = new Fixture(false);
        f.Manager.SetBuildBudget(100);
        using ExtractedScene snapshot = new ExtractedScene();
        List<MultiMeshRenderData> sets = [];
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
        List<ulong> keys = [];
        List<uint> versions = [];
        foreach (MultiMeshRenderData s in sets)
        {
            keys.Add(s.Key);
            versions.Add(s.Version);
        }

        // A scatter parameter: the layer resets and regrows.
        f.Layer.Density = 0.5f;
        f.Extract(snapshot, null, sets);
        Assert.Equal(4, sets.Count);
        int matched = 0;
        foreach (MultiMeshRenderData s in sets)
        {
            for (int i = 0; i < keys.Count; i++)
            {
                if (keys[i] != s.Key)
                {
                    continue;
                }

                matched++;
                Assert.NotEqual(versions[i], s.Version);
            }
        }

        Assert.Equal(4, matched);
    }

    private static Heightfield MakeFlat(float height)
    {
        Heightfield grid = new Heightfield(Grid, new Float2(World, World), 0.0f, 40.0f);
        ushort sample = grid.WorldYToSample(height);
        for (int z = 0; z < Grid; z++)
        {
            for (int x = 0; x < Grid; x++)
            {
                grid.SetSample(x, z, sample);
            }
        }

        return grid;
    }

    /// Palette layer nought one hot on the left half, base on the right.
    private static SplatWeights MakeHalfSplat()
    {
        const int N = 64;
        SplatWeights sw = new SplatWeights(N, N);
        Span<byte> idx = sw.Indices;
        Span<byte> wts = sw.Weights;
        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N / 2; x++)
            {
                int at = sw.TexelOffset(x, y);
                idx[at + 0] = 0;
                wts[at + 0] = 255;
            }
        }

        sw.BumpVersion();
        return sw;
    }

    /// A layer whose mesh is still waiting for the editor's cook draws nothing and says nothing,
    /// since it draws once the mesh is built; one whose load failed warns, once.
    [Fact]
    public void AMeshWaitingForTheCookSaysNothingOneThatFailedWarnsOnce()
    {
        string root = "scratch_vegetation_mesh_waits";
        _ = FileSystem.RemoveDirectoryRecursive(root);
        _ = FileSystem.CreateDirectory(root);
        VegetationWarnings log = new VegetationWarnings();
        GlobalLogger.Init(log);
        try
        {
            using Fixture f = new Fixture(false);
            f.Manager.SetBuildBudget(100);
            ContentDatabase db = new ContentDatabase(new NativeFileSystem(root),
                (stream, mode) => new BinarySerializerContext(stream, mode), "asset");
            ResourceManager resources = new ResourceManager(db);
            Guid meshId = new Guid(0x61616161, 0x6262, 0x6363, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6A, 0x6B);
            bool waits = true;
            resources.SetAwaitsBuild(id => waits && (id == meshId));

            f.Layer.Mesh = new Ref<StaticMesh>(meshId);
            f.Layer.Mesh.Bind(resources);
            Assert.Equal(ResourceState.Unbuilt, f.Layer.Mesh.State);
            using ExtractedScene snapshot = new ExtractedScene();
            List<MultiMeshRenderData> sets = [];
            f.Extract(snapshot, null, sets);
            Assert.Empty(sets);
            Assert.Equal(0, log.Lines);

            // Its source went: the rebuild finds nothing, and the layer says so once.
            waits = false;
            resources.Reload(meshId);
            Assert.Equal(ResourceState.Failed, f.Layer.Mesh.State);
            f.Extract(snapshot, null, sets);
            f.Extract(snapshot, null, sets);
            Assert.Empty(sets);
            Assert.Equal(1, log.Lines);
        }
        finally
        {
            GlobalLogger.Shutdown();
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    private sealed class VegetationWarnings : BaseLogger
    {
        public VegetationWarnings()
            : base(LogLevel.Warning, "Test")
        {
        }

        public int Lines { get; private set; }

        protected override void WriteFormatted(LogLevel logLevel, StringBuilder line)
        {
            if (line.ToString().Contains("Vegetation:", StringComparison.Ordinal))
            {
                Lines++;
            }
        }
    }

    private static uint TotalInstances(List<MultiMeshRenderData> sets)
    {
        uint n = 0;
        foreach (MultiMeshRenderData s in sets)
        {
            n += s.InstanceCount;
        }

        return n;
    }

    /// The instances inside a disc about the origin, which is where the cuts are made.
    private static uint CountInside(List<MultiMeshRenderData> sets, float radius,
        bool leftHalfOnly = false)
    {
        uint n = 0;
        foreach (MultiMeshRenderData set in sets)
        {
            ReadOnlySpan<Float4x4> transforms = set.Transforms.Span;
            for (uint i = 0; i < set.InstanceCount; i++)
            {
                float x = transforms[(int)i][3, 0];
                float z = transforms[(int)i][3, 2];
                if (leftHalfOnly && (x >= 0.0f))
                {
                    continue;
                }

                if (((x * x) + (z * z)) < (radius * radius))
                {
                    n++;
                }
            }
        }

        return n;
    }

    /// A layer base in version 3's field order: the material list, no collision.
    private static void WriteLayerBaseV3(ISerializer ar, string name)
    {
        string owned = name;
        Serializing.Serialize(ar, "name", ref owned);
        Guid mesh = Guid.Empty;
        SerializeValue(ar, "mesh", ref mesh);
        uint materials = 0;
        ar.Key("materials");
        ar.BeginArray(ref materials);
        ar.EndArray();
        WriteLayerTailV3(ar);
    }

    /// A layer base in version 2's field order: one optional material.
    private static void WriteLayerBaseV2(ISerializer ar, string name, Guid material)
    {
        string owned = name;
        Serializing.Serialize(ar, "name", ref owned);
        Guid mesh = Guid.Empty;
        SerializeValue(ar, "mesh", ref mesh);
        SerializeValue(ar, "material", ref material);
        WriteLayerTailV3(ar);
    }

    /// The fields after the materials, shared by versions 2 and 3.
    private static void WriteLayerTailV3(ISerializer ar)
    {
        Float2 scaleRange = new Float2(0.8f, 1.2f);
        ar.Key("scaleRange");
        Serializing.Serialize(ar, ref scaleRange);
        float maxSlope = 35.0f;
        SerializeValue(ar, "maxSlopeDegrees", ref maxSlope);
        Float2 heightRange = new Float2(-1.0e6f, 1.0e6f);
        ar.Key("heightRange");
        Serializing.Serialize(ar, ref heightRange);
        bool alignToNormal = false;
        SerializeValue(ar, "alignToNormal", ref alignToNormal);
        float fadeStart = 40.0f;
        SerializeValue(ar, "fadeStart", ref fadeStart);
        float fadeEnd = 80.0f;
        SerializeValue(ar, "fadeEnd", ref fadeEnd);
        bool castShadows = false;
        SerializeValue(ar, "castShadows", ref castShadows);
        uint maxPerChunk = 4096;
        SerializeValue(ar, "maxInstancesPerChunk", ref maxPerChunk);
        bool visible = true;
        SerializeValue(ar, "visible", ref visible);
    }

    /// One version 1 layer in version 1's field order.
    private static void WriteLayerV1(ISerializer ar, string name, byte placement,
        uint splatLayer)
    {
        string owned = name;
        Serializing.Serialize(ar, "name", ref owned);
        Guid mesh = Guid.Empty;
        Guid material = Guid.Empty;
        SerializeValue(ar, "mesh", ref mesh);
        SerializeValue(ar, "material", ref material);
        SerializeValue(ar, "placement", ref placement);
        SerializeValue(ar, "splatLayer", ref splatLayer);
        float splatThreshold = 0.25f;
        SerializeValue(ar, "splatThreshold", ref splatThreshold);
        uint maskPlane = 0;
        SerializeValue(ar, "maskPlane", ref maskPlane);
        float density = 2.0f;
        SerializeValue(ar, "density", ref density);
        WriteLayerTailV3(ar);

        // A prop layer carried one placed instance; a procedural one carried an empty array.
        List<Float4x4> instances = [];
        if (placement == VegetationLayerV1.PlacementScattered)
        {
            instances.Add(Float4x4.Translation(new Float3(3.0f, 2.0f, 4.0f)));
        }

        ar.Key("instances");
        SerializeList(ar, instances);
    }

    /// A scene with a terrain entity and one grass layer on it.
    private sealed class Fixture : IDisposable
    {
        internal Fixture(bool withSplat = true)
        {
            Scene = new Scene();
            TerrainScene.AddTerrainSceneManagers(Scene);
            VegetationScene.AddVegetationSceneManagers(Scene);
            Manager = Scene.GetSystem<TerrainVegetationComponentManager>()!;

            Grid = MakeFlat(2.0f);
            Resource = new TerrainResource();
            Resource.Heightfield.SetDirect(Grid);
            if (withSplat)
            {
                Splat = MakeHalfSplat();
                Resource.Weights.SetDirect(Splat);
            }

            Terrain = Scene.CreateEntity("terrain");
            Scene.GetSystem<TerrainComponentManager>()!.Add(Terrain).Terrain
                .SetDirect(Resource);

            Mesh = Primitives.Cube(0.5f);

            // The layers live in slots on the TERRAIN entity's vegetation component.
            _ = Manager.Add(Terrain);
            ProceduralVegetationLayer c = new ProceduralVegetationLayer
            {
                Name = "Grass",
                Placement = withSplat ? VegetationPlacement.Splat : VegetationPlacement.Uniform,
                SplatLayer = 0,

                // 1024 candidates per chunk.
                Density = 0.25f,
                MaxSlopeDegrees = 90.0f,
                FadeStart = 40.0f,
                FadeEnd = 80.0f,
            };

            c.Mesh.SetDirect(Mesh);
            ProceduralLayers.Add(c);
            Scene.Start();
        }

        internal Scene Scene { get; }

        internal Heightfield Grid { get; }

        internal SplatWeights? Splat { get; }

        internal TerrainResource Resource { get; }

        internal StaticMesh Mesh { get; }

        internal EntityHandle Terrain { get; }

        internal TerrainVegetationComponentManager Manager { get; }

        internal List<ProceduralVegetationLayer> ProceduralLayers =>
            Manager.Get(Terrain).ProceduralLayers!;

        internal List<PropVegetationLayer> PropLayers => Manager.Get(Terrain).PropLayers!;

        internal ProceduralVegetationLayer Layer => ProceduralLayers[0];

        /// A prop layer carrying the fixture's mesh, which is what a prop test paints into.
        internal PropVegetationLayer AddPropLayer()
        {
            PropVegetationLayer layer = new PropVegetationLayer
            {
                Name = "Props",
                MaxSlopeDegrees = 90.0f,
                FadeStart = 40.0f,
                FadeEnd = 80.0f,
            };

            layer.Mesh.SetDirect(Mesh);
            PropLayers.Add(layer);
            return layer;
        }

        /// The component is a VALUE, so its own fields are written through the manager's
        /// mutable reference where the Beef held a pointer to it.
        internal void SetComponentVisible(bool visible) =>
            Manager.Edit(Terrain).Visible = visible;

        internal void SetMask(VegetationMask mask) =>
            Manager.Edit(Terrain).Mask.SetDirect(mask);

        /// Extracts with the view at an origin, or headless, collecting the emitted sets.
        internal void Extract(ExtractedScene snapshot, Float3? origin,
            List<MultiMeshRenderData> outSets)
        {
            snapshot.Reset();
            if (origin.HasValue)
            {
                snapshot.SetViewOrigin(origin.Value);
            }

            Manager.ExtractRenderData(snapshot);

            outSets.Clear();
            foreach (RenderData? item in snapshot.Items)
            {
                MultiMeshRenderData mm = (MultiMeshRenderData)item!;
                outSets.Add(mm);
            }
        }

        public void Dispose() => Scene.Dispose();
    }
}
