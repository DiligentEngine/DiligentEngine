using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// The mesh scene: objects by handle, batches by exact key, a batch's members packed in a
/// contiguous slot range that grows and shrinks, free ranges merged and compacted, the records and
/// the changed slots, the previous world's catch-up, and hidden objects keeping their place.
///
/// 
/// IN THE GLOBAL JOB SYSTEM'S COLLECTION, as InstanceTableTests is: one of its cases brackets that
/// process-wide pool, and xunit runs two classes at once unless they share a collection, which
/// would let one class's Shutdown take the pool from under the other's jobs.
[Collection(SharedGlobals.Name)]
public sealed class MeshSceneTests
{
    private static bool Listed(ReadOnlySpan<uint> slots, uint slot)
    {
        foreach (uint listed in slots)
        {
            if (listed == slot)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 0.0001f;

    [Fact]
    public void ObjectsOfOneKeyShareABatchAndAnythingElseMakesAnother()
    {
        Fixture f = new Fixture();
        MeshObjectHandle a = f.AddAt(0, f.Box, f.RedSlot);
        MeshObjectHandle b = f.AddAt(1, f.Box, f.RedSlot);
        MeshObjectHandle c = f.AddAt(2, f.Box, f.BlueSlot);
        MeshObjectHandle d = f.AddAt(3, f.Ball, f.RedSlot);
        MaterialPropertyOverride tint = new MaterialPropertyOverride
        {
            Name = "BaseColor",
            Size = 16,
            Value = new Float4(1, 0, 0, 1),
        };

        MeshObjectDescription alone = Fixture.Describe(f.Box, f.RedSlot);
        alone.Overrides = new MaterialPropertyOverride[] { tint };
        MeshObjectHandle e = f.Scene.Add(alone, Float4x4.Identity(), f.Unit);

        Assert.Equal(5u, f.Scene.ObjectCount);
        Assert.Equal(f.Scene.BatchOf(a), f.Scene.BatchOf(b)); // one key, one batch
        Assert.NotEqual(f.Scene.BatchOf(a), f.Scene.BatchOf(c)); // another material, another batch
        Assert.NotEqual(f.Scene.BatchOf(a), f.Scene.BatchOf(d)); // another mesh, another batch
        Assert.NotEqual(f.Scene.BatchOf(a), f.Scene.BatchOf(e)); // the key, its own properties
        Assert.Equal(4u, f.Scene.BatchCount);
        Assert.Equal(f.Scene.SlotOf(a) + 1, f.Scene.SlotOf(b)); // packed in the batch's range

        MeshObjectDescription skinned = Fixture.Describe(f.Box, f.RedSlot);
        skinned.Skinned = true;
        MeshObjectDescription masked = Fixture.Describe(f.Box, f.RedSlot);
        masked.Category = RenderCategories.Masked;
        Assert.NotEqual(f.Scene.BatchOf(a),
            f.Scene.BatchOf(f.Scene.Add(skinned, Float4x4.Identity(), f.Unit)));
        Assert.NotEqual(f.Scene.BatchOf(a),
            f.Scene.BatchOf(f.Scene.Add(masked, Float4x4.Identity(), f.Unit)));

        Assert.False(f.Scene.Add(Fixture.Describe(null, f.RedSlot), Float4x4.Identity(), f.Unit)
            .IsAssigned, "no mesh is refused");
        Assert.False(f.Scene.Add(Fixture.Describe(f.Box, f.RedSlot, 0), Float4x4.Identity(), f.Unit)
            .IsAssigned, "no material is refused");
    }

    [Fact]
    public void ARemovedObjectsHandleReadsAsGoneAndItsIndexsNextObjectHasItsOwn()
    {
        Fixture f = new Fixture();
        MeshObjectHandle a = f.AddAt(0, f.Box, f.RedSlot);
        f.Scene.Remove(a);
        Assert.False(f.Scene.IsValid(a));
        Assert.Equal(0u, f.Scene.ObjectCount);
        Assert.Equal(0u, f.Scene.BatchCount); // its batch went with its last member
        MeshObjectHandle b = f.AddAt(1, f.Box, f.RedSlot);
        Assert.Equal(a.Index, b.Index); // the index is taken again
        Assert.NotEqual(a, b); // in another generation
        Assert.True(f.Scene.IsValid(b));

        // A stale handle changes nothing.
        f.Scene.SetTransform(a, Float4x4.Identity(), f.Unit);
        f.Scene.Remove(a);
        Assert.True(f.Scene.IsValid(b));
        Assert.True(Near(f.Scene.Spheres[(int)b.Index].X, 1.0f));
    }

    [Fact]
    public void AMemberRemovedFromTheMiddleIsFilledByTheLastWithItsRecord()
    {
        Fixture f = new Fixture();
        MeshObjectHandle[] h = new MeshObjectHandle[4];
        for (uint i = 0; i < 4; i++)
        {
            h[i] = f.AddAt(i, f.Box, f.RedSlot);
        }

        uint first = f.Scene.SlotOf(h[0]);
        f.Scene.BeginFrame();
        f.Scene.Remove(h[1]);
        Assert.Equal(first + 1, f.Scene.SlotOf(h[3])); // the last moved into the hole
        Assert.True(Near(f.Scene.Records[(int)(first + 1)].World.M[3][0], 3.0f),
            "its record with it");
        Assert.True(Listed(f.Scene.ChangedSlots, first + 1), "and listed for the upload");
        Assert.Equal(3u, f.Scene.Batch(f.Scene.BatchOf(h[0])).MemberCount);
        f.CheckPacked();
    }

    [Fact]
    public void ABatchThatFillsItsRangeDoublesAndOneEmptiedToAQuarterHalves()
    {
        Fixture f = new Fixture();
        List<MeshObjectHandle> h = [];
        for (uint i = 0; i < 4; i++)
        {
            h.Add(f.AddAt(i, f.Box, f.RedSlot));
        }

        uint batch = f.Scene.BatchOf(h[0]);
        Assert.Equal(MeshScene.MinRange, f.Scene.Batch(batch).Capacity);

        // The fifth: the range doubles.
        h.Add(f.AddAt(4.0f, f.Box, f.RedSlot));
        Assert.Equal(8u, f.Scene.Batch(batch).Capacity);
        for (int i = 0; i < 5; i++)
        {
            // Every record came along, in its member's place.
            Assert.True(Near(f.Scene.Records[(int)f.Scene.SlotOf(h[i])].World.M[3][0], i),
                "a record moved with its member");
        }

        Assert.Equal(4u, f.Scene.FreeSlots); // the old range, free

        for (uint i = 5; i < 16; i++)
        {
            h.Add(f.AddAt(i, f.Box, f.RedSlot));
        }

        Assert.Equal(16u, f.Scene.Batch(batch).Capacity);
        while (h.Count > 3)
        {
            MeshObjectHandle last = h[^1];
            h.RemoveAt(h.Count - 1);
            f.Scene.Remove(last);
        }

        Assert.True(f.Scene.Batch(batch).Capacity <= 8, "shrunk as it emptied below a quarter");
        for (int i = 0; i < 3; i++)
        {
            Assert.True(Near(f.Scene.Records[(int)f.Scene.SlotOf(h[i])].World.M[3][0], i),
                "a record kept through the shrink");
        }

        f.CheckPacked();
    }

    [Fact]
    public void FreedRangesMergeAndAreTakenAgainAndCompactClosesThemPastHalf()
    {
        Fixture f = new Fixture();
        MeshObjectHandle a = f.AddAt(0, f.Box, f.RedSlot); // batch at 0..3
        MeshObjectHandle b = f.AddAt(1, f.Box, f.BlueSlot); // batch at 4..7
        MeshObjectHandle c = f.AddAt(2, f.Ball, f.RedSlot); // batch at 8..11
        Assert.Equal(12u, f.Scene.SlotSpan);
        f.Scene.Remove(a);
        f.Scene.Remove(b);
        Assert.Equal(8u, f.Scene.FreeSlots); // 0..7, one merged range

        // A new batch takes it.
        MeshObjectHandle d = f.AddAt(3, f.Ball, f.BlueSlot);
        Assert.Equal(0u, f.Scene.SlotOf(d));
        Assert.Equal(12u, f.Scene.SlotSpan);
        Assert.False(f.Scene.Compact(), "free 4 of 12: below half");

        f.Scene.Remove(d);
        Assert.True(f.Scene.Compact(), "8 free of 12");
        Assert.Equal(4u, f.Scene.SlotSpan);
        Assert.Equal(0u, f.Scene.FreeSlots);
        Assert.Equal(0u, f.Scene.SlotOf(c));
        Assert.True(Near(f.Scene.Records[0].World.M[3][0], 2.0f), "c's record moved with it");
    }

    /// Past half means more free than half of what is in use: 4 free beside 4 in use compacts.
    [Fact]
    public void CompactRunsWhenTheFreeSlotsPassHalfOfThoseInUse()
    {
        Fixture f = new Fixture();
        MeshObjectHandle a = f.AddAt(0, f.Box, f.RedSlot); // batch at 0..3
        MeshObjectHandle b = f.AddAt(1, f.Box, f.BlueSlot); // batch at 4..7
        f.Scene.Remove(a);
        Assert.True((f.Scene.FreeSlots == 4) && (f.Scene.SlotSpan == 8));
        Assert.True(f.Scene.Compact(), "4 free beside 4 in use");
        Assert.Equal(0u, f.Scene.SlotOf(b));
    }

    [Fact]
    public void AMoveWritesTheWorldItHadAsThePreviousWhichCatchesUpTheNextFrame()
    {
        Fixture f = new Fixture();
        MeshObjectHandle a = f.AddAt(0, f.Box, f.RedSlot);
        int slot = (int)f.Scene.SlotOf(a);
        Assert.True(Near(f.Scene.Records[slot].PrevWorld.M[3][0], 0.0f),
            "no motion on its first frame");
        f.Scene.BeginFrame();
        Assert.True(f.Scene.ChangedSlots.IsEmpty);
        f.Scene.SetTransform(a, Float4x4.Translation(new Float3(5, 0, 0)), f.Unit);
        Assert.True(Near(f.Scene.Records[slot].World.M[3][0], 5.0f));
        Assert.True(Near(f.Scene.Records[slot].PrevWorld.M[3][0], 0.0f));
        Assert.True(Near(f.Scene.Spheres[(int)a.Index].X, 5.0f));
        Assert.Equal(1, f.Scene.ChangedSlots.Length);

        // At rest: the previous world catches up, written once more.
        f.Scene.BeginFrame();
        Assert.True(Near(f.Scene.Records[slot].PrevWorld.M[3][0], 5.0f));
        Assert.Equal(1, f.Scene.ChangedSlots.Length);
        f.Scene.BeginFrame();
        Assert.True(f.Scene.ChangedSlots.IsEmpty, "and then nothing");
    }

    [Fact]
    public void SetChangesNothingForTheSameDescriptionRewritesForAColourAndMovesForAMaterial()
    {
        Fixture f = new Fixture();
        MeshObjectHandle a = f.AddAt(0, f.Box, f.RedSlot);
        MeshObjectHandle b = f.AddAt(1, f.Box, f.RedSlot);
        f.Scene.BeginFrame();
        f.Scene.Set(a, Fixture.Describe(f.Box, f.RedSlot));
        Assert.True(f.Scene.ChangedSlots.IsEmpty, "the same description changes nothing");

        MeshObjectDescription tinted = Fixture.Describe(f.Box, f.RedSlot);
        tinted.Color = new Color(0.5f, 0.0f, 0.0f, 1.0f);
        f.Scene.Set(a, tinted);
        Assert.Equal(f.Scene.BatchOf(a), f.Scene.BatchOf(b)); // a colour keeps the batch
        Assert.True(Near(f.Scene.Records[(int)f.Scene.SlotOf(a)].Tint.R, 0.5f),
            "and rewrites the record");
        Assert.True(Listed(f.Scene.ChangedSlots, f.Scene.SlotOf(a)));

        // Moved, then tinted in the same frame: the rewrite keeps the world it had before the move
        // as the previous one.
        f.Scene.BeginFrame();
        f.Scene.SetTransform(a, Float4x4.Translation(new Float3(5, 0, 0)), f.Unit);
        tinted.Color = new Color(0.25f, 0.0f, 0.0f, 1.0f);
        f.Scene.Set(a, tinted);
        MeshInstanceData record = f.Scene.Records[(int)f.Scene.SlotOf(a)];
        Assert.True(Near(record.World.M[3][0], 5.0f) && Near(record.PrevWorld.M[3][0], 0.0f),
            "the previous world survives the rewrite");

        f.Scene.Set(a, Fixture.Describe(f.Box, f.BlueSlot));
        Assert.NotEqual(f.Scene.BatchOf(a), f.Scene.BatchOf(b)); // a material moves it
        Assert.Equal(1u, f.Scene.Batch(f.Scene.BatchOf(b)).MemberCount);
        f.CheckPacked();
    }

    [Fact]
    public void AHiddenObjectKeepsItsBatchAndSlotAndIsNeverVisible()
    {
        Fixture f = new Fixture();
        MeshObjectHandle a = f.AddAt(0, f.Box, f.RedSlot);
        uint slot = f.Scene.SlotOf(a);
        uint batch = f.Scene.BatchOf(a);
        f.Scene.SetVisible(a, false);
        Assert.True(f.Scene.Spheres[(int)a.Index].W < 0.0f, "hidden, never visible");
        Assert.Equal(slot, f.Scene.SlotOf(a));
        Assert.Equal(batch, f.Scene.BatchOf(a));
        f.Scene.SetVisible(a, true);
        Assert.True(f.Scene.Spheres[(int)a.Index].W > 0.0f, "shown, it is");
    }

    /// The batch keeps its own list of the materials: the description's array is the caller's and
    /// may change after the call, and the batch still draws with what it named.
    [Fact]
    public void ABatchDrawsWithItsMeshAndMaterialsWhileItHasMembersAndIsGoneAfter()
    {
        Fixture f = new Fixture();
        Material?[] slots = new Material?[1];
        slots[0] = f.Red;
        MeshObjectHandle a = f.AddAt(0, f.Box, slots);
        slots[0] = f.Blue; // the caller's array changes after the call
        MeshObjectHandle b = f.AddAt(1, f.Box, f.RedSlot);
        uint batch = f.Scene.BatchOf(a);
        Assert.Equal(batch, f.Scene.BatchOf(b)); // the batch kept the material it was made with
        MeshBatchView view = f.Scene.Batch(batch);
        Assert.True(ReferenceEquals(view.Mesh, f.Box) && (view.Materials.Length == 1)
            && ReferenceEquals(view.Materials.Span[0], f.Red));
        f.Scene.Remove(a);
        view = f.Scene.Batch(batch);
        Assert.True(ReferenceEquals(view.Materials.Span[0], f.Red), "b still draws with it");
        f.Scene.Remove(b);
        Assert.False(f.Scene.IsBatch(batch));
        Assert.Null(f.Scene.Batch(batch).Mesh); // and lets go after
    }

    [Fact]
    public void FadedObjectsBatchApartFromUnfadedOnesTogetherWhateverTheirAmountsAndBackWhenUnfaded()
    {
        Fixture f = new Fixture();
        MeshObjectHandle plain = f.AddAt(0, f.Box, f.RedSlot);
        MeshObjectDescription half = Fixture.Describe(f.Box, f.RedSlot);
        half.Fade = 0.5f;
        MeshObjectHandle a = f.Scene.Add(half, Float4x4.Identity(), f.Unit);
        MeshObjectDescription quarter = half;
        quarter.Fade = 0.25f;
        MeshObjectHandle b = f.Scene.Add(quarter, Float4x4.Identity(), f.Unit);

        // The dithered forward is another pipeline.
        Assert.NotEqual(f.Scene.BatchOf(plain), f.Scene.BatchOf(a));
        Assert.Equal(f.Scene.BatchOf(a), f.Scene.BatchOf(b)); // each draws its own amount
        Assert.True(f.Scene.Batch(f.Scene.BatchOf(a)).Faded);
        Assert.False(f.Scene.Batch(f.Scene.BatchOf(plain)).Faded);
        Assert.True(Near(f.Scene.Description(b.Index).Fade, 0.25f));

        // Another amount: the same batch, the description kept.
        quarter.Fade = 0.75f;
        f.Scene.Set(b, quarter);
        Assert.Equal(f.Scene.BatchOf(a), f.Scene.BatchOf(b));
        Assert.True(Near(f.Scene.Description(b.Index).Fade, 0.75f));

        // Unfaded: back with the plain one.
        f.Scene.Set(b, Fixture.Describe(f.Box, f.RedSlot));
        Assert.Equal(f.Scene.BatchOf(plain), f.Scene.BatchOf(b));
        f.CheckPacked();
    }

    [Fact]
    public void ABatchNamesTheCategoriesItsSlotsDrawInAndTheBatchPathTakesItsOpaqueAndMaskedOnes()
    {
        Material glass = new MaterialBuilder("glass").Shader("forward").Transparent().Build();
        Material cutout = new MaterialBuilder("cutout").Shader("forward").Build();
        cutout.Pipeline.BlendMode = BlendMode.Masked;
        Fixture f = new Fixture();

        MeshObjectHandle plain = f.AddAt(0, f.Box, f.RedSlot);
        MeshBatchView plainBatch = f.Scene.Batch(f.Scene.BatchOf(plain));
        Assert.False(MeshScene.BatchSplitsCategories(plainBatch));
        Assert.True(MeshScene.BatchDrawsIn(plainBatch, RenderCategories.Opaque));
        Assert.True(MeshScene.BatchPathDraws(plainBatch));

        Material?[] paneSlots = [glass, f.Red]; // blended first, opaque second
        MeshObjectDescription pane = Fixture.Describe(f.Box, paneSlots, 2);
        pane.Category = RenderCategories.Transparent; // its first slot's
        MeshBatchView paneBatch =
            f.Scene.Batch(f.Scene.BatchOf(f.Scene.Add(pane, Float4x4.Identity(), f.Unit)));
        Assert.True(MeshScene.BatchSplitsCategories(paneBatch));
        Assert.True(MeshScene.BatchDrawsIn(paneBatch, RenderCategories.Transparent));
        Assert.True(MeshScene.BatchDrawsIn(paneBatch, RenderCategories.Opaque));
        Assert.False(MeshScene.BatchDrawsIn(paneBatch, RenderCategories.Masked));
        Assert.True(MeshScene.BatchPathDraws(paneBatch),
            "its opaque half; the blended half is the items'");

        MeshObjectDescription glassOnly = Fixture.Describe(f.Box, paneSlots, 1);
        glassOnly.Category = RenderCategories.Transparent;
        MeshBatchView glassBatch =
            f.Scene.Batch(f.Scene.BatchOf(f.Scene.Add(glassOnly, Float4x4.Identity(), f.Unit)));
        Assert.False(MeshScene.BatchPathDraws(glassBatch), "all blended: the items draw it");

        Material?[] fenceSlots = [f.Red, cutout];
        MeshBatchView fenceBatch = f.Scene.Batch(f.Scene.BatchOf(
            f.Scene.Add(Fixture.Describe(f.Box, fenceSlots, 2), Float4x4.Identity(), f.Unit)));
        Assert.True(MeshScene.BatchSplitsCategories(fenceBatch));
        Assert.True(MeshScene.BatchDrawsIn(fenceBatch, RenderCategories.Masked));
        Assert.True(MeshScene.BatchPathDraws(fenceBatch));

        Material?[] cutoutSlots = [cutout];
        MeshObjectDescription cutoutOnly = Fixture.Describe(f.Ball, cutoutSlots);
        cutoutOnly.Category = RenderCategories.Masked;
        MeshBatchView cutoutBatch =
            f.Scene.Batch(f.Scene.BatchOf(f.Scene.Add(cutoutOnly, Float4x4.Identity(), f.Unit)));
        Assert.True(MeshScene.BatchPathDraws(cutoutBatch), "all masked: the batch path draws it");

        MeshObjectDescription skinned = Fixture.Describe(f.Box, f.RedSlot);
        skinned.Skinned = true;
        Assert.True(
            MeshScene.BatchPathDraws(f.Scene.Batch(
                f.Scene.BatchOf(f.Scene.Add(skinned, Float4x4.Identity(), f.Unit)))),
            "with its bones");
    }

    /// An object with overrides keeps a copy of them and its own batch while it has them, whatever
    /// their values; without them it is back in the shared batch.
    [Fact]
    public void AnObjectWithOverridesKeepsACopyOfThemAndItsOwnBatchWhileItHasThem()
    {
        Fixture f = new Fixture();
        MeshObjectHandle shared = f.AddAt(0, f.Box, f.RedSlot);
        MeshObjectHandle own;
        {
            List<MaterialPropertyOverride> borrowed = [];
            MaterialPropertyOverride o = new MaterialPropertyOverride
            {
                Name = "Roughness",
                Value = new Float4(0.25f, 0, 0, 0),
            };

            borrowed.Add(o);
            MeshObjectDescription d = Fixture.Describe(f.Box, f.RedSlot);
            d.Overrides = borrowed.ToArray();
            d.OverrideVersion = 4;
            own = f.Scene.Add(d, Float4x4.Identity(), f.Unit);
        } // the caller's list is gone: the scene reads its own copy

        MeshObjectDescription kept = f.Scene.Description(own.Index);
        Assert.Equal(1, kept.Overrides.Length);
        Assert.Equal("Roughness", kept.Overrides.Span[0].Name);
        Assert.True(Near(kept.Overrides.Span[0].Value.X, 0.25f));
        Assert.Equal(4u, kept.OverrideVersion);
        uint ownBatch = f.Scene.BatchOf(own);
        Assert.NotEqual(f.Scene.BatchOf(shared), ownBatch);
        Assert.True(f.Scene.Batch(ownBatch).Alone);

        // New values: the same batch of its own. No overrides: back with the shared one.
        MaterialPropertyOverride rougher = new MaterialPropertyOverride
        {
            Name = "Roughness",
            Value = new Float4(0.75f, 0, 0, 0),
        };

        MeshObjectDescription changed = Fixture.Describe(f.Box, f.RedSlot);
        changed.Overrides = new MaterialPropertyOverride[] { rougher };
        changed.OverrideVersion = 5;
        f.Scene.Set(own, changed);
        Assert.Equal(ownBatch, f.Scene.BatchOf(own));
        Assert.True(Near(f.Scene.Description(own.Index).Overrides.Span[0].Value.X, 0.75f));
        f.Scene.Set(own, Fixture.Describe(f.Box, f.RedSlot));
        Assert.Equal(f.Scene.BatchOf(shared), f.Scene.BatchOf(own));
        Assert.True(f.Scene.Description(own.Index).Overrides.IsEmpty);
        f.CheckPacked();

        // Removed with overrides: its copy goes with it.
        f.Scene.Set(own, changed);
        f.Scene.Remove(own);
        Assert.False(f.Scene.IsValid(own));
        Assert.Equal(1u, f.Scene.BatchCount);
    }

    /// A posed object is listed once while it has a pose, and leaves the list when unposed or
    /// removed; a stale handle poses nothing.
    [Fact]
    public void APosedObjectIsListedOnceWhileItHasAPoseAndLeavesTheListWhenUnposedOrRemoved()
    {
        Fixture f = new Fixture();
        Float4x4[] palette = [Float4x4.Identity(), Float4x4.Identity()];
        MeshObjectHandle a = f.AddAt(0, f.Box, f.RedSlot);
        MeshObjectHandle b = f.AddAt(1, f.Box, f.RedSlot);
        Assert.True(f.Scene.Posed.IsEmpty);
        f.Scene.SetPose(a, new MeshPose(palette, palette, 2));

        // The next frame's: still listed once.
        f.Scene.SetPose(a, new MeshPose(palette, default, 2));
        f.Scene.SetPose(b, new MeshPose(palette, palette, 2));
        Assert.Equal(2, f.Scene.Posed.Length);
        Assert.True(f.Scene.Pose(a.Index).Previous.IsEmpty);
        Assert.Equal(2u, f.Scene.Pose(a.Index).BoneCount);

        f.Scene.SetPose(a, new MeshPose()); // unposed
        Assert.Equal(1, f.Scene.Posed.Length);
        Assert.Equal(b.Index, f.Scene.Posed[0]);
        Assert.True(f.Scene.Pose(a.Index).Current.IsEmpty);
        f.Scene.Remove(b); // removed while posed
        Assert.True(f.Scene.Posed.IsEmpty);

        // A stale handle poses nothing.
        f.Scene.SetPose(b, new MeshPose(palette, palette, 2));
        Assert.True(f.Scene.Posed.IsEmpty);
    }

    [Fact]
    public void CastersThatAppearMoveHideGoOrStopCastingAreListedWithWhereTheyWereAndAre()
    {
        Fixture f = new Fixture();
        Material glass = new MaterialBuilder("glass").Shader("forward").Transparent().Build();
        Material?[] glassSlot = [glass];
        MeshObjectHandle a = f.AddAt(0, f.Box, f.RedSlot);
        Assert.Equal(1, f.Scene.CasterChanges.Length); // appeared: where it is
        _ = f.Scene.Add(Fixture.Describe(f.Box, glassSlot), Float4x4.Identity(), f.Unit);
        Assert.Equal(1, f.Scene.CasterChanges.Length); // a blended mesh casts nothing
        f.Scene.BeginFrame();
        Assert.True(f.Scene.CasterChanges.IsEmpty);

        f.Scene.SetTransform(a, Float4x4.Translation(new Float3(5, 0, 0)), f.Unit);
        Assert.Equal(2, f.Scene.CasterChanges.Length); // where it was, where it is
        Assert.True(Near(f.Scene.CasterChanges[0].X, 0.0f));
        Assert.True(Near(f.Scene.CasterChanges[1].X, 5.0f));
        f.Scene.BeginFrame();
        f.Scene.SetTransform(a, Float4x4.Translation(new Float3(5, 0, 0)), f.Unit);

        // Placed where it was: nothing moved.
        Assert.True(f.Scene.CasterChanges.IsEmpty);

        f.Scene.SetVisible(a, false);
        Assert.Equal(1, f.Scene.CasterChanges.Length); // hidden: where it was
        f.Scene.SetVisible(a, true);
        Assert.Equal(2, f.Scene.CasterChanges.Length);
        f.Scene.BeginFrame();

        f.Scene.Set(a, Fixture.Describe(f.Box, glassSlot)); // gone to glass: its shadow leaves
        Assert.Equal(1, f.Scene.CasterChanges.Length);
        f.Scene.Set(a, Fixture.Describe(f.Box, f.RedSlot)); // and comes back
        Assert.Equal(2, f.Scene.CasterChanges.Length);
        f.Scene.BeginFrame();
        f.Scene.Remove(a);
        Assert.Equal(1, f.Scene.CasterChanges.Length); // gone: where it was
        Assert.False(f.Scene.WorldBoxes[(int)a.Index].IsValid());
    }

    [Fact]
    public void EachObjectsWorldBoxIsItsBoundsWhereItStandsEmptyWhenHidden()
    {
        Fixture f = new Fixture();
        MeshObjectHandle a = f.AddAt(3, f.Box, f.RedSlot);
        AABB worldBox = f.Scene.WorldBoxes[(int)a.Index];
        Assert.True(worldBox.IsValid());
        Assert.True(Near(worldBox.Min.X, 2.0f));
        Assert.True(Near(worldBox.Max.X, 4.0f));
        f.Scene.SetVisible(a, false);
        Assert.False(f.Scene.WorldBoxes[(int)a.Index].IsValid());
    }

    [Fact]
    public void PlacingManyObjectsAtOnceLeavesWhatPlacingThemOneByOneDoes()
    {
        GlobalJobSystem.Init(4);
        try
        {
            PlaceManyAndOneByOne();
        }
        finally
        {
            GlobalJobSystem.Shutdown();
        }
    }

    /// The placement case's body, with the pool up: 600 objects is past the parallel threshold, so
    /// SetTransforms splits across the job system here.
    private static void PlaceManyAndOneByOne()
    {
        Fixture one = new Fixture();
        Fixture many = new Fixture();
        List<MeshObjectHandle> a = [];
        List<MeshObjectHandle> b = [];
        for (int i = 0; i < 600; i++) // past the parallel threshold
        {
            a.Add(one.AddAt(i, one.Box, ((i % 3) == 0) ? one.BlueSlot : one.RedSlot));
            b.Add(many.AddAt(i, many.Box, ((i % 3) == 0) ? many.BlueSlot : many.RedSlot));
        }

        one.Scene.BeginFrame();
        many.Scene.BeginFrame();
        List<MeshPlacement> placements = [];
        for (int i = 0; i < 600; i += 2) // every other one moves
        {
            Float4x4 world = Float4x4.Translation(new Float3(i, 2.0f, -1.0f));
            one.Scene.SetTransform(a[i], world, one.Unit);
            placements.Add(new MeshPlacement(b[i], world, many.Unit));
        }

        // No object: skipped.
        placements.Add(new MeshPlacement(new MeshObjectHandle(), Float4x4.Identity(), many.Unit));
        many.Scene.SetTransforms(placements.ToArray());

        Assert.Equal(one.Scene.Records.Length, many.Scene.Records.Length);
        for (int s = 0; s < one.Scene.Records.Length; s++)
        {
            Assert.Equal(one.Scene.Records[s].World.M[3][1], many.Scene.Records[s].World.M[3][1]);
            Assert.Equal(one.Scene.Records[s].PrevWorld.M[3][1],
                many.Scene.Records[s].PrevWorld.M[3][1]);
        }

        for (int i = 0; i < 600; i++)
        {
            Assert.Equal(one.Scene.Spheres[(int)a[i].Index].Y,
                many.Scene.Spheres[(int)b[i].Index].Y);
        }

        Assert.Equal(one.Scene.ChangedSlots.Length, many.Scene.ChangedSlots.Length);
        Assert.Equal(one.Scene.CasterChanges.Length, many.Scene.CasterChanges.Length);

        // 300 moved: where each was and is.
        Assert.Equal(600, many.Scene.CasterChanges.Length);

        // The previous worlds catch up the next frame, the same way.
        one.Scene.BeginFrame();
        many.Scene.BeginFrame();
        Assert.True(Near(
            many.Scene.Records[(int)many.Scene.SlotOf(b[0])].PrevWorld.M[3][1], 2.0f));
        Assert.Equal(one.Scene.ChangedSlots.Length, many.Scene.ChangedSlots.Length);
    }

    [Fact]
    public void EachObjectsCasterFlagFollowsWhetherTheBatchesDrawItsShadow()
    {
        Fixture f = new Fixture();
        Material glass = new MaterialBuilder("glass").Shader("forward").Transparent().Build();
        Material?[] glassSlot = [glass];
        MeshObjectHandle a = f.AddAt(0, f.Box, f.RedSlot);
        MeshObjectHandle pane =
            f.Scene.Add(Fixture.Describe(f.Box, glassSlot), Float4x4.Identity(), f.Unit);
        MeshObjectDescription unshadowed = Fixture.Describe(f.Box, f.RedSlot);
        unshadowed.CastShadows = false;
        MeshObjectHandle c = f.Scene.Add(unshadowed, Float4x4.Identity(), f.Unit);
        Assert.Equal(f.Scene.Spheres.Length, f.Scene.Casters.Length);
        Assert.Equal(1, f.Scene.Casters[(int)a.Index]);
        Assert.Equal(0, f.Scene.Casters[(int)pane.Index]); // a blended mesh casts nothing
        Assert.Equal(0, f.Scene.Casters[(int)c.Index]); // shadows off

        f.Scene.Set(a, Fixture.Describe(f.Box, glassSlot)); // gone to glass
        Assert.Equal(0, f.Scene.Casters[(int)a.Index]);
        f.Scene.Set(a, Fixture.Describe(f.Box, f.RedSlot));
        Assert.Equal(1, f.Scene.Casters[(int)a.Index]);

        // Hidden: its sphere is gone, its flag stays.
        f.Scene.SetVisible(a, false);
        Assert.True(f.Scene.Spheres[(int)a.Index].W < 0.0f);
        f.Scene.SetVisible(a, true);
        Assert.Equal(1, f.Scene.Casters[(int)a.Index]);
        f.Scene.Remove(a);
        Assert.Equal(0, f.Scene.Casters[(int)a.Index]); // gone
    }

    [Fact]
    public void ACameraPassesMembersSortByLevelThenNearestFirstByViewDepthStable()
    {
        // A camera at z = 10 looking down -z: an object's view depth is 10 minus its z.
        Float4x4 view = Float4x4.LookAtRH(new Float3(0.0f, 0.0f, 10.0f),
            new Float3(0.0f, 0.0f, 0.0f), new Float3(0.0f, 1.0f, 0.0f));
        Float4[] spheres =
        [
            new Float4(0.0f, 0.0f, 0.0f, 1.0f), // object 0: depth 10
            new Float4(0.0f, 0.0f, 8.0f, 1.0f), // object 1: depth 2
            new Float4(0.0f, 0.0f, -20.0f, 1.0f), // object 2: depth 30
            new Float4(5.0f, 0.0f, 8.0f, 1.0f), // object 3: depth 2, after object 1 (stable)
            new Float4(0.0f, 0.0f, 12.0f, 1.0f), // object 4: behind the camera, first
            new Float4(0.0f, 0.0f, 9.0f, 1.0f), // object 5: depth 1, at level 1, after level 0
        ];

        // The batch's members (its member index k names object members[k]), in the order culled.
        uint[] members = [2, 0, 1, 4, 3, 5];
        ulong[] keys = new ulong[6];
        for (uint k = 0; k < 6; k++)
        {
            keys[k] = DrawItemSorter.MemberKey((k == 5) ? 1u : 0u, k,
                DrawItemSorter.MemberDepthBits(spheres[members[k]], view));
        }

        ulong[] scratch = new ulong[6];
        DrawItemSorter.SortMemberKeys(keys, scratch, true);
        uint[] expected = [4, 1, 3, 0, 2, 5];
        for (int i = 0; i < 6; i++)
        {
            Assert.Equal(expected[i], members[DrawItemSorter.MemberKeyIndex(keys[i])]);
            Assert.Equal((i == 5) ? 1u : 0u, DrawItemSorter.MemberKeyLevel(keys[i]));
        }
    }

    [Fact]
    public void AShadowPassesMembersSortByLevelAloneKeepingTheirOrderWithinIt()
    {
        // Keys with no depth, as a shadow pass makes them.
        ulong[] keys =
        [
            DrawItemSorter.MemberKey(2, 0),
            DrawItemSorter.MemberKey(0, 1),
            DrawItemSorter.MemberKey(2, 2),
            DrawItemSorter.MemberKey(0, 3),
        ];

        ulong[] scratch = new ulong[4];
        DrawItemSorter.SortMemberKeys(keys, scratch, false);
        uint[] expected = [1, 3, 0, 2];
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(expected[i], DrawItemSorter.MemberKeyIndex(keys[i]));
        }
    }

    [Fact]
    public void GroupingJobsPackLightBatchesTogetherAndGiveAHeavyOneItsOwn()
    {
        List<uint> starts = [];

        // Ten thousand one member batches, as a scene where every object has its own material:
        // three jobs of 4096, 4096 and the 1808 left, not ten thousand.
        DrawItemSorter.SplitByWeight(10000, 4096, i => 1, starts);
        Assert.Equal(4, starts.Count);
        Assert.Equal(0u, starts[0]);
        Assert.Equal(4096u, starts[1]);
        Assert.Equal(8192u, starts[2]);
        Assert.Equal(10000u, starts[3]);

        // Full chunks each get a job, and the small ones after them share one.
        uint[] weights = [4096, 4096, 10, 20, 30];
        DrawItemSorter.SplitByWeight(5, 4096, i => weights[i], starts);
        Assert.Equal(4, starts.Count);
        Assert.Equal(0u, starts[0]);
        Assert.Equal(1u, starts[1]);
        Assert.Equal(2u, starts[2]);
        Assert.Equal(5u, starts[3]);

        // Nothing to split, no jobs; items that weigh nothing (runs with no visible members) share
        // one.
        DrawItemSorter.SplitByWeight(0, 4096, i => 1, starts);
        Assert.Empty(starts);
        DrawItemSorter.SplitByWeight(7, 4096, i => 0, starts);
        Assert.Equal(2, starts.Count);
        Assert.Equal(7u, starts[1]);
    }

    /// A mesh scene's records go to a buffer of its own, only what changed after the first frame.
    /// A frame's passes share the batches the first of them found, and the next frame finds them
    /// again: an object added in a batch of its own between two frames draws in the second.
    [Fact]
    public void ABatchAddedBetweenFramesDrawsInTheNextFramesPasses()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material red = MaterialPresets.CreatePbr("red", new Float4(1, 0, 0, 1), 0.0f, 0.5f);
        Material blue = MaterialPresets.CreatePbr("blue", new Float4(0, 0, 1, 1), 0.0f, 0.5f);
        Material?[] redSlot = [red];
        Material?[] blueSlot = [blue];
        MeshScene meshes = new MeshScene();
        try
        {
            MeshObjectDescription description = new MeshObjectDescription
            {
                Mesh = cube,
                Materials = redSlot,
            };

            _ = meshes.Add(description, Float4x4.Identity(), cube.Bounds);

            List<ResolvedDraw> first = [];
            renderer.PrepareFrame(1, 0);
            renderer.UploadMeshScene(meshes, fixture.Encoder);
            renderer.ResolveMeshSceneDepth(new RenderRecordContext(), meshes,
                MeshSceneDepthPass.Shadow, first);
            renderer.FinishFrame();
            Assert.Single(first);

            meshes.BeginFrame();
            description.Materials = blueSlot;

            // Where the first stands: both in view.
            _ = meshes.Add(description, Float4x4.Identity(), cube.Bounds);
            List<ResolvedDraw> second = [];
            renderer.PrepareFrame(1, 1);
            renderer.UploadMeshScene(meshes, fixture.Encoder);
            renderer.ResolveMeshSceneDepth(new RenderRecordContext(), meshes,
                MeshSceneDepthPass.Shadow, second);
            renderer.FinishFrame();

            // Two batches: the new one found, and drawn with the first, whose material the pass
            // reads no more than its own.
            Assert.Equal(2u, Assert.Single(second).InstanceCount);
        }
        finally
        {
            renderer.ForgetMeshScene(meshes);
        }
    }

    /// Materials a depth like pass does not read share a draw; one whose faces, cut-out or mesh
    /// differ does not, and every object is drawn once.
    [Theory]
    [InlineData(MeshSceneDepthPass.Shadow, 4)]
    [InlineData(MeshSceneDepthPass.Pick, 4)]
    [InlineData(MeshSceneDepthPass.Prepass, 3)]
    public void DepthDrawsJoinAcrossMaterialsThatDrawAlike(MeshSceneDepthPass pass, int draws)
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        StaticMesh sphere = Primitives.Sphere(0.5f, 8, 4);
        Material red = MaterialPresets.CreatePbr("red", new Float4(1, 0, 0, 1), 0.0f, 0.5f);
        Material blue = MaterialPresets.CreatePbr("blue", new Float4(0, 0, 1, 1), 0.0f, 0.5f);
        Material green = MaterialPresets.CreatePbr("green", new Float4(0, 1, 0, 1), 0.0f, 0.5f);
        Material twoSided = MaterialPresets.CreatePbr("two", new Float4(1, 1, 0, 1), 0.0f, 0.5f);
        twoSided.Pipeline.CullMode = CullModeConfig.None;
        Material masked = MaterialPresets.CreatePbr("masked", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        masked.Pipeline.BlendMode = BlendMode.Masked;
        MeshScene meshes = new MeshScene();
        try
        {
            // The sphere between the cubes: joining does not need them side by side.
            (StaticMesh Mesh, Material Material)[] objects =
                [(cube, red), (sphere, red), (cube, blue), (cube, twoSided), (cube, masked),
                (cube, green)];
            foreach ((StaticMesh mesh, Material material) in objects)
            {
                Material?[] slots = [material];
                _ = meshes.Add(new MeshObjectDescription
                {
                    Mesh = mesh,
                    Materials = slots,
                    Category = ReferenceEquals(material, masked) ? RenderCategories.Masked
                        : RenderCategories.Opaque,
                }, Float4x4.Identity(), mesh.Bounds);
            }

            List<ResolvedDraw> resolved = [];
            renderer.PrepareFrame(1, 0);
            renderer.UploadMeshScene(meshes, fixture.Encoder);
            renderer.ResolveMeshSceneDepth(new RenderRecordContext(), meshes, pass, resolved);
            renderer.FinishFrame();

            // The three plain cubes; the sphere, the two sided cube and the masked one alone (the
            // prepass leaves the masked one out).
            Assert.Equal(draws, resolved.Count);
            Assert.Equal(3u, resolved[0].InstanceCount);
            uint instances = 0;
            foreach (ResolvedDraw draw in resolved)
            {
                instances += draw.InstanceCount;
            }

            Assert.Equal((uint)draws + 2, instances);
        }
        finally
        {
            renderer.ForgetMeshScene(meshes);
        }
    }

    /// A material changed in place says so to nobody, so what batches draw alike is asked again
    /// each frame: one given faces of its own leaves the others' draws in every pass, and joins
    /// them again once it is changed back.
    [Fact]
    public void AMaterialChangedInPlaceLeavesItsKindsDraws()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material[] materials = new Material[4];
        MeshScene meshes = new MeshScene();
        try
        {
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = MaterialPresets.CreatePbr("m", new Float4(1, 0, 0, 1), 0.0f, 0.5f);
                Material?[] slots = [materials[i]];
                _ = meshes.Add(new MeshObjectDescription { Mesh = cube, Materials = slots },
                    Float4x4.Identity(), cube.Bounds);
            }

            for (uint frame = 0; frame < 3; frame++)
            {
                materials[2].Pipeline.CullMode =
                    (frame == 1) ? CullModeConfig.None : CullModeConfig.Back;
                List<ResolvedDraw> forward = [];
                List<ResolvedDraw> depth = [];
                renderer.PrepareFrame(1, frame % 2);
                renderer.UploadMeshScene(meshes, fixture.Encoder);
                RenderRecordContext context = new RenderRecordContext { View = new RenderView() };
                renderer.ResolveMeshSceneDepth(context, meshes, MeshSceneDepthPass.Prepass, depth);
                renderer.ResolveMeshScene(context, meshes, forward);
                renderer.FinishFrame();

                foreach (List<ResolvedDraw> resolved in (List<ResolvedDraw>[])[depth, forward])
                {
                    if (frame == 1)
                    {
                        Assert.Equal(2, resolved.Count);
                        Assert.Equal(3u, resolved[0].InstanceCount);
                        Assert.Equal(1u, resolved[1].InstanceCount);
                        Assert.NotEqual(resolved[0].Pso, resolved[1].Pso);
                    }
                    else
                    {
                        Assert.Single(resolved);
                        Assert.Equal(4u, resolved[0].InstanceCount);
                    }
                }
            }
        }
        finally
        {
            renderer.ForgetMeshScene(meshes);
        }
    }

    /// Forward draws join across materials that differ in their values alone: they share the
    /// material table's group, each instance naming its own entry. One with a map of its own, or
    /// faces of its own, draws apart.
    [Fact]
    public void ForwardDrawsJoinAcrossMaterialsWithTheSameMaps()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material red = MaterialPresets.CreatePbr("red", new Float4(1, 0, 0, 1), 0.0f, 0.5f);
        Material blue = MaterialPresets.CreatePbr("blue", new Float4(0, 0, 1, 1), 0.2f, 0.9f);
        Material mapped = MaterialPresets.CreatePbr("mapped", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        mapped.SetDefaultTexture("AlbedoMap", fixture.ColorView);
        Material twoSided = MaterialPresets.CreatePbr("two", new Float4(1, 1, 0, 1), 0.0f, 0.5f);
        twoSided.Pipeline.CullMode = CullModeConfig.None;
        MaterialPropertyOverride[] overrides =
        [
            new MaterialPropertyOverride
            {
                Size = 16,
                Name = "BaseColor",
                Value = new Float4(0, 1, 0, 1),
            },
        ];

        MeshScene meshes = new MeshScene();
        try
        {
            foreach (Material material in (Material[])[red, mapped, blue, twoSided, red])
            {
                Material?[] slots = [material];
                _ = meshes.Add(new MeshObjectDescription { Mesh = cube, Materials = slots },
                    Float4x4.Identity(), cube.Bounds);
            }

            // Red, with a colour of its own: an entry of its own, and the same draw.
            Material?[] redSlot = [red];
            _ = meshes.Add(new MeshObjectDescription
            {
                Mesh = cube,
                Materials = redSlot,
                Overrides = overrides,
                OverrideVersion = 1,
                EntityId = 7,
            }, Float4x4.Identity(), cube.Bounds);

            for (uint frame = 0; frame < 3; frame++)
            {
                List<ResolvedDraw> resolved = [];
                renderer.PrepareFrame(1, frame % 2);
                renderer.UploadMeshScene(meshes, fixture.Encoder);
                renderer.ResolveMeshScene(new RenderRecordContext { View = new RenderView() },
                    meshes, resolved);
                renderer.FinishFrame();

                Assert.Equal(3, resolved.Count);
                Assert.Equal(4u, resolved[0].InstanceCount);
                Assert.Equal(1u, resolved[1].InstanceCount);
                Assert.Equal(1u, resolved[2].InstanceCount);

                // The two sided one shares the maps, so the group, under a pipeline of its own.
                Assert.NotEqual(resolved[0].MaterialSet, resolved[1].MaterialSet);
                Assert.Equal(resolved[0].MaterialSet, resolved[2].MaterialSet);
                Assert.NotEqual(resolved[0].Pso, resolved[2].Pso);
            }
        }
        finally
        {
            renderer.ForgetMeshScene(meshes);
        }
    }

    /// A camera view's grouping stays for its capacity, but lets go of the view once the next
    /// frame starts: a view gone since (a game tab's run stopped) must not be kept alive by it,
    /// with its scene and, in an editor that reloads a game's code, that code.
    [Fact]
    public void AViewsGroupingLetsGoOfTheViewTheNextFrame()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        MeshScene meshes = new MeshScene();
        try
        {
            Material?[] slots = [material];
            _ = meshes.Add(new MeshObjectDescription { Mesh = cube, Materials = slots },
                Float4x4.Identity(), cube.Bounds);

            WeakReference view = GroupForAView(renderer, fixture, meshes);
            renderer.PrepareFrame(1, 1);
            renderer.FinishFrame();
            for (int i = 0; (i < 4) && view.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Assert.False(view.IsAlive, "the last frame's grouping still holds its view");
        }
        finally
        {
            renderer.ForgetMeshScene(meshes);
        }
    }

    /// One frame's prepass for a camera view, and a weak reference to the view: in a method of
    /// its own, so no local outlives it.
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference GroupForAView(MeshRenderer renderer, RenderFrameFixture fixture,
        MeshScene meshes)
    {
        RenderView view = new RenderView();
        List<ResolvedDraw> draws = [];
        renderer.PrepareFrame(1, 0);
        renderer.UploadMeshScene(meshes, fixture.Encoder);
        renderer.ResolveMeshSceneDepth(new RenderRecordContext { View = view }, meshes,
            MeshSceneDepthPass.Prepass, draws);
        renderer.FinishFrame();
        return new WeakReference(view);
    }

    [Fact]
    public void AMeshScenesRecordsGoToABufferOfItsOwnOnlyWhatChangedAfterTheFirstFrame()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        Material?[] slots = [material];
        MeshScene meshes = new MeshScene();
        MeshObjectDescription description = new MeshObjectDescription
        {
            Mesh = cube,
            Materials = slots,
        };

        MeshObjectHandle[] objects = new MeshObjectHandle[3];
        for (int i = 0; i < 3; i++)
        {
            objects[i] = meshes.Add(description, Float4x4.Translation(new Float3(i, 0, 0)),
                cube.Bounds);
        }

        Assert.False(renderer.MeshSceneInstances(meshes).IsValid,
            "nothing before its first upload");
        renderer.PrepareFrame(1, 0);
        renderer.UploadMeshScene(meshes, fixture.Encoder);
        Assert.True(renderer.MeshSceneInstances(meshes).IsValid);
        Assert.True(renderer.MeshSceneUploadStats(meshes).Grew, "made, and filled whole");
        Assert.Equal(meshes.SlotSpan * (ulong)Unsafe.SizeOf<MeshInstanceData>(),
            renderer.MeshSceneUploadStats(meshes).Bytes);
        BindGroupHandle first = renderer.MeshSceneInstances(meshes);

        meshes.BeginFrame();
        renderer.PrepareFrame(1, 1);
        renderer.UploadMeshScene(meshes, fixture.Encoder);
        Assert.Equal(0u, renderer.MeshSceneUploadStats(meshes).Copies); // at rest: nothing copied
        Assert.Equal(first, renderer.MeshSceneInstances(meshes)); // the same buffer, the same group

        meshes.BeginFrame();
        meshes.SetTransform(objects[1], Float4x4.Translation(new Float3(9, 0, 0)), cube.Bounds);
        renderer.PrepareFrame(1, 0);
        renderer.UploadMeshScene(meshes, fixture.Encoder);

        // The one moved record.
        Assert.Equal(1u, renderer.MeshSceneUploadStats(meshes).Copies);
        Assert.Equal((ulong)Unsafe.SizeOf<MeshInstanceData>(),
            renderer.MeshSceneUploadStats(meshes).Bytes);

        renderer.ForgetMeshScene(meshes);
        Assert.False(renderer.MeshSceneInstances(meshes).IsValid);
        renderer.FinishFrame();
    }

    /// A scene, two meshes, two materials and a one slot material list of each.
    private sealed class Fixture
    {
        public Fixture()
        {
            Red = new MaterialBuilder("red").Shader("forward").Build();
            Blue = new MaterialBuilder("blue").Shader("forward").Build();
            RedSlot[0] = Red;
            BlueSlot[0] = Blue;
        }

        public MeshScene Scene { get; } = new MeshScene();

        public StaticMesh Box { get; } = new StaticMesh();

        public StaticMesh Ball { get; } = new StaticMesh();

        public Material Red { get; }

        public Material Blue { get; }

        public Material?[] RedSlot { get; } = new Material?[1];

        public Material?[] BlueSlot { get; } = new Material?[1];

        public AABB Unit { get; } =
            new AABB(new Float3(-1, -1, -1), new Float3(1, 1, 1));

        public static MeshObjectDescription Describe(StaticMesh? mesh, Material?[] slots, int count = 1)
        {
            MeshObjectDescription description = new MeshObjectDescription
            {
                Mesh = mesh,
                Materials = new ReadOnlyMemory<Material?>(slots, 0, count),
            };

            return description;
        }

        public MeshObjectHandle AddAt(float x, StaticMesh mesh, Material?[] slots) =>
            Scene.Add(Describe(mesh, slots), Float4x4.Translation(new Float3(x, 0, 0)), Unit);

        /// Whether every live batch's members sit inside its range, one member per slot.
        public void CheckPacked()
        {
            for (uint b = 0; b < 64; b++)
            {
                if (!Scene.IsBatch(b))
                {
                    continue;
                }

                MeshBatchView view = Scene.Batch(b);
                Assert.True(view.MemberCount <= view.Capacity, "a batch's members fit its range");
                Assert.Equal((int)view.MemberCount, Scene.BatchMembers(b).Length);
            }
        }
    }
}
