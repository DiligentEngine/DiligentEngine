namespace Diligent.Engine.Render.Tests;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Render;
using Diligent.RHI.Null;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

/// The mesh scene's feeder against extraction: a scene is changed every way its meshes change (a
/// move, a parent's move, a write, a reflected write, a component added or removed, an entity
/// destroyed, an ancestor hidden, a reparent under a hidden parent, a mesh shown and hidden, a
/// mesh resolved late, a property of its own set and cleared, a fade), and after each the mesh
/// scene is compared with a fresh extraction of the same scene: every drawn mesh's object, at the
/// same sphere and world, with the same mesh, material, category and colour, and nothing more
/// visible.
public sealed class MeshSceneFeederTests
{
    [Fact]
    public void TheMeshSceneMatchesAFreshExtractionAfterEveryKindOfChange()
    {
        using World w = new World();
        EntityHandle parent = w.Mesh(new Float3(0, 0, 0), w.Cube);
        EntityHandle child = w.MeshUnder(new Float3(2, 0, 0), w.Cube, parent);
        EntityHandle loose = w.Mesh(new Float3(-4, 1, 0), w.Tall);
        w.Check("the first sync adds every mesh");
        Assert.Equal(3u, w.Retained.ObjectCount);

        // Two meshes, one material.
        Assert.Equal(2u, w.Retained.BatchCount);

        w.Stage.SetLocalPosition(loose, new Float3(-6, 2, 1));
        w.Check("a move");
        w.Stage.SetLocalPosition(parent, new Float3(0, 3, 0));
        w.Check("a parent's move carries its child");

        w.Meshes.Edit(child).Color = new Color(0.2f, 0.4f, 0.8f, 1.0f);
        w.Check("a write");
        w.Meshes.Edit(loose).SetMaterial(w.Other);
        w.Check("a material write moves batch");

        // The inspector's path: the boxed component written back, where the Beef wrote through
        // the component's address.
        MeshComponent reflected = (MeshComponent)w.Meshes.GetComponentBoxed(parent)!;
        reflected.Color = new Color(1.0f, 0.5f, 0.25f, 1.0f);
        Assert.True(w.Meshes.SetComponentBoxed(parent, reflected));
        w.Check("a reflected write (the inspector's)");

        w.Meshes.Edit(child).SetMaterialProperty(0, "BaseColor", new Float4(1, 0, 0, 1),
            (uint)System.Runtime.CompilerServices.Unsafe.SizeOf<Float4>());
        w.Check("a property of its own");
        {
            MeshObjectHandle handle = w.Feeder.ObjectOf(child);
            MeshObjectDescription kept = w.Retained.Description(handle.Index);
            Assert.Equal(1, kept.Overrides.Length);
            Assert.True(IsNear(kept.Overrides.Span[0].Value.X, 1.0f));
            Assert.Equal(w.Meshes.Get(child).MaterialOverrideVersion, kept.OverrideVersion);
            Assert.Equal(w.Stage.Serial, kept.Scene);
            Assert.True(w.Retained.Batch(w.Retained.BatchOf(handle)).Alone);
        }

        _ = w.Meshes.Edit(child).ClearMaterialProperty(0, "BaseColor");
        w.Check("and back to the material's");
        Assert.False(w.Retained.Batch(w.Retained.BatchOf(w.Feeder.ObjectOf(child))).Alone);
        w.Meshes.Edit(parent).Fade = 0.5f;
        w.Check("a fade puts it in the masked category");
        Assert.Equal(RenderCategories.Masked,
            w.Retained.Batch(w.Retained.BatchOf(w.Feeder.ObjectOf(parent))).Category);
        w.Meshes.Edit(loose).CastShadows = false;
        w.Check("a shadow turned off takes it out of the casters");
        w.Meshes.Edit(loose).CastShadows = true;
        w.Check("and back on");

        w.Stage.SetActive(parent, false);
        w.Check("an ancestor hidden hides its subtree");
        w.Stage.SetActive(parent, true);
        w.Check("and shown again");
        w.Meshes.Edit(loose).Visible = false;
        w.Check("a mesh hidden");
        w.Meshes.Edit(loose).Visible = true;
        w.Check("and shown");

        EntityHandle hider = w.Stage.CreateEntity();
        w.Stage.SetActive(hider, false);
        w.Stage.SetParent(loose, hider);
        w.Check("a reparent under a hidden parent");
        w.Stage.SetParent(loose, EntityHandle.Invalid);
        w.Check("and out from under it");

        w.Meshes.Remove(child);
        w.Check("a component removed");
        EntityHandle late = w.Stage.CreateEntity();
        w.Entities.Add(late);

        // No mesh yet: extraction draws nothing for it.
        _ = w.Meshes.Add(late);
        w.Check("a mesh not resolved");

        // The resource arriving behind the reference: nothing writes the component, so nothing
        // marks it, and the pending list is what finds it.
        w.Meshes.EditUnmarked(late).Mesh.SetDirect(w.Cube);
        w.Meshes.EditUnmarked(late).SetMaterial(w.Lit);
        w.Check("resolved late");
        Assert.True(w.Retained.IsValid(w.Feeder.ObjectOf(late)));
        w.Stage.DestroyEntity(parent);
        w.Check("an entity destroyed");
        _ = w.Mesh(new Float3(5, 5, 5), w.Tall);
        w.Check("a mesh added after the first sync");
    }

    [Fact]
    public void ASceneAtRestSendsTheMeshSceneNothing()
    {
        using World w = new World();
        for (int i = 0; i < 50; i++)
        {
            _ = w.Mesh(new Float3(i, 0, 0), w.Cube);
        }

        w.Check("the first sync");
        w.Retained.BeginFrame();
        w.Check("a frame at rest");
        Assert.True(w.Retained.ChangedSlots.IsEmpty);
    }

    /// A mesh an animator poses before its player has evaluated (its skeleton still loading) draws
    /// static, as extraction has it; when the matrices arrive the source's version moves, and the
    /// next sync describes it skinned and poses it.
    [Fact]
    public void AMeshPosedBeforeItsAnimatorEvaluatesIsPosedWhenTheMatricesArrive()
    {
        using World w = new World();
        FeederPose posing = w.Stage.AddSystem<FeederPose>();
        posing.Unevaluated = true;
        EntityHandle walker = w.Mesh(new Float3(3, 0, 0), w.Cube);
        posing.Mesh = walker;
        w.Check("posed, not evaluated yet");
        MeshObjectHandle handle = w.Feeder.ObjectOf(walker);

        // Static, as extraction has it.
        Assert.False(w.Retained.Batch(w.Retained.BatchOf(handle)).Skinned);

        // The player evaluates: no mesh starts or stops being posed.
        posing.Unevaluated = false;
        w.Check("the matrices arrive");
        Assert.True(w.Retained.Batch(w.Retained.BatchOf(handle)).Skinned);
        Assert.True(w.Retained.Pose(handle.Index).Current.Equals(posing.CurrentPose));
    }

    /// A skinned mesh is posed each frame with its animator's palettes, and unposed when the
    /// animator stops or the mesh goes.
    [Fact]
    public void ASkinnedMeshIsPosedEachFrameWithItsAnimatorsPalettesAndUnposedWhenItStops()
    {
        using World w = new World();
        FeederPose posing = w.Stage.AddSystem<FeederPose>();
        EntityHandle still = w.Mesh(new Float3(0, 0, 0), w.Cube);
        EntityHandle walker = w.Mesh(new Float3(3, 0, 0), w.Cube);
        posing.Mesh = walker;
        w.Stage.UpdateTransforms();
        w.Feeder.Sync();

        MeshObjectHandle handle = w.Feeder.ObjectOf(walker);
        Assert.True(w.Retained.IsValid(handle));
        Assert.True(w.Retained.Batch(w.Retained.BatchOf(handle)).Skinned);
        Assert.True(w.Retained.Pose(handle.Index).Current.Equals(posing.CurrentPose));
        Assert.True(w.Retained.Pose(handle.Index).Previous.Equals(posing.PreviousPose));
        Assert.Equal(1u, w.Retained.Pose(handle.Index).BoneCount);
        Assert.Equal(1, w.Retained.Posed.Length);
        Assert.Equal(handle.Index, w.Retained.Posed[0]);
        Assert.True(w.Retained.Pose(w.Feeder.ObjectOf(still).Index).Current.IsEmpty);

        // A scene not simulating keeps no previous pose (motion would shimmer under TAA), as
        // extraction does.
        w.Stage.SetSimulationEnabled(false);
        w.Feeder.Sync();
        Assert.True(w.Retained.Pose(handle.Index).Current.Equals(posing.CurrentPose));
        Assert.True(w.Retained.Pose(handle.Index).Previous.IsEmpty);
        w.Stage.SetSimulationEnabled(true);
        w.Feeder.Sync();
        Assert.True(w.Retained.Pose(handle.Index).Previous.Equals(posing.PreviousPose));

        // The animator stops posing it: the next frame's sync takes it off the posed list.
        posing.Mesh = EntityHandle.Invalid;
        w.Feeder.Sync();
        Assert.True(w.Retained.Posed.IsEmpty);
        Assert.True(w.Retained.Pose(handle.Index).Current.IsEmpty);

        // Removed while posed: off the list too. Posed again: the source's version moved, so it
        // is described again.
        posing.Mesh = walker;
        w.Feeder.Sync();
        Assert.Equal(1, w.Retained.Posed.Length);
        w.Meshes.Remove(walker);
        w.Feeder.Sync();
        Assert.True(w.Retained.Posed.IsEmpty);
    }

    /// An animator records the meshes it poses without writing them: the feeder hears of a mesh it
    /// starts posing after the mesh was described from the palette sources' version, not from a
    /// mark, and of one it stops posing too.
    [Fact]
    public void AMeshAnAnimatorStartsPosingAfterItWasDescribedIsPosedAndUnposedAfter()
    {
        using World w = new World();
        FeederPose posing = w.Stage.AddSystem<FeederPose>();
        EntityHandle walker = w.Mesh(new Float3(0, 0, 0), w.Cube);
        w.Stage.UpdateTransforms();
        w.Feeder.Sync();
        MeshObjectHandle handle = w.Feeder.ObjectOf(walker);
        Assert.True(w.Retained.IsValid(handle));
        Assert.False(w.Retained.Batch(w.Retained.BatchOf(handle)).Skinned);

        // An animator added after the mesh.
        posing.Mesh = walker;
        w.Feeder.Sync();
        handle = w.Feeder.ObjectOf(walker);
        Assert.True(w.Retained.Batch(w.Retained.BatchOf(handle)).Skinned);
        Assert.Equal(1, w.Retained.Posed.Length);
        Assert.True(w.Retained.Pose(handle.Index).Current.Equals(posing.CurrentPose));

        // And taken away.
        posing.Mesh = EntityHandle.Invalid;
        w.Feeder.Sync();
        handle = w.Feeder.ObjectOf(walker);
        Assert.False(w.Retained.Batch(w.Retained.BatchOf(handle)).Skinned);
        Assert.True(w.Retained.Posed.IsEmpty);
    }

    /// A posed mesh described (a write) and placed (moved, and posed) in one sync is placed once: a
    /// second placement would take its new world as the previous one, and it would draw with no
    /// motion that frame.
    [Fact]
    public void APosedMeshWrittenAndMovedInOneFrameKeepsLastFramesWorldAsItsPrevious()
    {
        using World w = new World();
        FeederPose posing = w.Stage.AddSystem<FeederPose>();
        EntityHandle walker = w.Mesh(new Float3(0, 0, 0), w.Cube);
        posing.Mesh = walker;
        w.Stage.UpdateTransforms();
        w.Feeder.Sync();
        w.Feeder.Sync();

        w.Stage.SetLocalPosition(walker, new Float3(2, 0, 0));
        w.Meshes.Edit(walker).Color = new Color(0.5f, 0.5f, 0.5f, 1.0f);
        w.Stage.UpdateTransforms();
        w.Feeder.Sync();
        MeshObjectHandle handle = w.Feeder.ObjectOf(walker);
        MeshInstanceData record = w.Retained.Records[(int)w.Retained.SlotOf(handle)];
        Assert.True(IsNear(record.World.M[3][0], 2.0f));
        Assert.True(IsNear(record.PrevWorld.M[3][0], 0.0f));
    }

    /// A mesh not resolved yet is waited for once, however often it is written meanwhile.
    [Fact]
    public void AMeshNotResolvedYetIsWaitedForOnceHoweverOftenItIsWritten()
    {
        using World w = new World();
        EntityHandle entity = w.Stage.CreateEntity();

        // No mesh set.
        _ = w.Meshes.Add(entity);
        w.Stage.UpdateTransforms();
        w.Feeder.Sync();
        Assert.Equal(1, w.Feeder.PendingCount);
        for (int frame = 0; frame < 5; frame++)
        {
            // A script writing it each frame.
            w.Meshes.Edit(entity).Color = new Color(0.1f * frame, 0.0f, 0.0f, 1.0f);
            w.Feeder.Sync();
        }

        Assert.Equal(1, w.Feeder.PendingCount);

        // Resolved: off the list.
        w.Meshes.Edit(entity).Mesh.SetDirect(w.Cube);
        w.Feeder.Sync();
        Assert.Equal(0, w.Feeder.PendingCount);
        Assert.True(w.Retained.IsValid(w.Feeder.ObjectOf(entity)));
    }

    /// A product change describes every mesh again. Removals go first, and a holder of the index
    /// that was never dropped takes its object with it: else a destroyed entity whose index another
    /// took on the same frame would stay drawn.
    [Fact]
    public void AnEntitysIndexTakenByAnotherOnAFrameAProductChangesLeavesNoMeshBehind()
    {
        using RenderResourceFixture fixture =
            new RenderResourceFixture("scratch_feeder_index_reuse");
        Guid productId = fixture.CookStatic("Cube", Primitives.Cube(1.0f));
        Assert.NotNull(fixture.Manager.Bind<StaticMesh>(productId).Get);

        using World w = new World();
        w.Feeder.SetResources(fixture.Manager);
        EntityHandle first = w.Mesh(new Float3(0, 0, 0), w.Cube);
        w.Check("the first mesh");

        w.Stage.DestroyEntity(first);
        EntityHandle second = w.Stage.CreateEntity();

        // The index taken again.
        Assert.Equal(first.Index, second.Index);
        w.Stage.SetLocalPosition(second, new Float3(5, 0, 0));
        ref MeshComponent reused = ref w.Meshes.Add(second);
        reused.Mesh.SetDirect(w.Tall);
        reused.SetMaterial(w.Lit);
        w.Entities.Add(second);
        ulong generation = fixture.Manager.ProductGeneration;

        // A product changes on the same frame.
        fixture.Manager.Flush(productId);
        Assert.NotEqual(generation, fixture.Manager.ProductGeneration);
        w.Check("the index taken by another");
        Assert.Equal(1u, w.Retained.ObjectCount);
    }

    /// A frame where many meshes moved, a skinned one among them, places them all together: each
    /// matches extraction, the skinned one keeps its pose, and each slot is listed once.
    [Fact]
    public void ManyMovedMeshesAndASkinnedOneArePlacedTogetherEachOnce()
    {
        using World w = new World();
        FeederPose posing = w.Stage.AddSystem<FeederPose>();
        List<EntityHandle> moving = [];

        // Past the mesh scene's parallel threshold.
        for (int i = 0; i < 300; i++)
        {
            moving.Add(w.Mesh(new Float3(i, 0, 0), w.Cube));
        }

        EntityHandle walker = w.Mesh(new Float3(-3, 0, 0), w.Cube);
        posing.Mesh = walker;
        w.Check("the first sync");
        w.Retained.BeginFrame();
        for (int i = 0; i < 300; i++)
        {
            w.Stage.SetLocalPosition(moving[i], new Float3(i, 1, 2));
        }

        // Moved and skinned: placed once.
        w.Stage.SetLocalPosition(walker, new Float3(-3, 1, 2));
        w.Check("every mesh moved");
        MeshObjectHandle handle = w.Feeder.ObjectOf(walker);
        Assert.True(w.Retained.Pose(handle.Index).Current.Equals(posing.CurrentPose));
        Assert.Equal(1, w.Retained.Posed.Length);
        Assert.Equal(301, w.Retained.ChangedSlots.Length);
    }

    /// Meshes with a blended slot are listed for item extraction, and their items are only the
    /// blended ones: the rest the mesh scene draws.
    [Fact]
    public void MeshesWithABlendedSlotAreListedAndTheirItemsAreOnlyTheBlendedOnes()
    {
        using World w = new World();
        Material glass = new MaterialBuilder("glass").Shader("forward").Transparent().Build();
        EntityHandle solid = w.Mesh(new Float3(0, 0, 0), w.Cube);
        EntityHandle window = w.Mesh(new Float3(2, 0, 0), w.Cube);
        w.Meshes.Edit(window).SetMaterial(glass);
        EntityHandle pane = w.Mesh(new Float3(4, 0, 0), w.Cube);

        // The glass slot first, then a solid one.
        w.Meshes.Edit(pane).SetMaterials([glass, w.Lit]);
        w.Stage.UpdateTransforms();
        w.Feeder.Sync();
        EntityHandle[] listed = [.. w.Feeder.ItemMeshes];
        Assert.Equal(2, listed.Length);
        bool hasWindow = false;
        bool hasPane = false;
        foreach (EntityHandle entity in listed)
        {
            hasWindow = hasWindow || (entity == window);
            hasPane = hasPane || (entity == pane);
        }

        Assert.True(hasWindow);
        Assert.True(hasPane);

        // Drawn by the mesh scene, not listed.
        Assert.True(w.Feeder.ObjectOf(solid).IsAssigned);

        // Their items: only what the mesh scene does not draw, the blended ones.
        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractMeshItemsInto(w.Stage, listed, snapshot);
        int items = 0;
        foreach (RenderData? data in snapshot.Items)
        {
            items++;
            Assert.Equal(RenderCategories.Transparent, data!.Category);
            Assert.False(MeshScene.DrawnFromMeshScene(data));
        }

        // The window, and the pane's glass half.
        Assert.Equal(2, items);

        // Hidden: no item. Back to solid: off the list.
        w.Meshes.Edit(window).Visible = false;
        w.Feeder.Sync();
        using ExtractedScene hidden = new ExtractedScene();
        RenderExtract.ExtractMeshItemsInto(w.Stage, w.Feeder.ItemMeshes, hidden);
        Assert.Equal(1, hidden.Size);
        w.Meshes.Edit(window).SetMaterial(w.Lit);
        w.Feeder.Sync();
        Assert.Equal(1, w.Feeder.ItemMeshes.Length);
        w.Meshes.Remove(pane);
        w.Feeder.Sync();
        Assert.True(w.Feeder.ItemMeshes.IsEmpty);
    }

    /// The comparison with extraction finds a change the feeder never heard: a colour, a mesh and a
    /// mesh hidden, each written past the manager.
    [Fact]
    public void TheComparisonWithExtractionFindsAChangeTheFeederNeverHeard()
    {
        using World w = new World();
        EntityHandle a = w.Mesh(new Float3(0, 0, 0), w.Cube);
        EntityHandle b = w.Mesh(new Float3(3, 0, 0), w.Cube);
        EntityHandle c = w.Mesh(new Float3(-3, 0, 0), w.Cube);
        w.Check("in step");

        // A material swapped unheard: the same bounds, so the material is what differs.
        w.Meshes.EditUnmarked(c).SetMaterial(w.Other);
        w.Feeder.Sync();
        using ExtractedScene swapped = new ExtractedScene();
        RenderExtract.ExtractSceneInto(w.Stage, swapped);
        Assert.Equal(1u, w.Feeder.Compare(swapped, out string material));
        Assert.Contains("material", material, StringComparison.Ordinal);

        // Heard now: in step again.
        w.Meshes.Edit(c).SetMaterial(w.Other);
        w.Check("the material heard");

        // Written past the manager (no mark): the mesh scene keeps the old colour and mesh.
        w.Meshes.EditUnmarked(a).Color = new Color(0.1f, 0.9f, 0.1f, 1.0f);
        w.Feeder.Sync();
        using ExtractedScene stale = new ExtractedScene();
        RenderExtract.ExtractSceneInto(w.Stage, stale);
        Assert.Equal(1u, w.Feeder.Compare(stale, out string first));
        Assert.Contains("colour", first, StringComparison.Ordinal);

        // A mesh swapped unheard.
        w.Meshes.EditUnmarked(b).Mesh.SetDirect(w.Tall);
        using ExtractedScene staler = new ExtractedScene();
        RenderExtract.ExtractSceneInto(w.Stage, staler);
        Assert.Equal(2u, w.Feeder.Compare(staler));

        // Hidden unheard: shows one too many.
        w.Meshes.EditUnmarked(b).Visible = false;
        using ExtractedScene hidden = new ExtractedScene();
        RenderExtract.ExtractSceneInto(w.Stage, hidden);
        Assert.Equal(2u, w.Feeder.Compare(hidden, out string hiddenFirst));
        Assert.Contains("colour", hiddenFirst, StringComparison.Ordinal);
    }

    /// The render subsystem keeps a scene's retained meshes while mesh scenes are on, brings them
    /// up to date at each sync, and lets them go with the scene or when turned off.
    [Fact]
    public void TheSubsystemKeepsAScenesMeshesWhileOnAndLetsThemGoWithTheScene()
    {
        StaticMesh cube = Primitives.Cube(1.0f);
        using Scene world = new Scene("retained");
        RenderScene.AddRenderSceneManagers(world);
        MeshComponentManager? meshes = world.GetSystem<MeshComponentManager>();
        Assert.NotNull(meshes);
        EntityHandle first = world.CreateEntity();
        meshes.Add(first).Mesh.SetDirect(cube);
        world.UpdateTransforms();

        using NullDevice device = new NullDevice();
        using RenderSubsystem subsystem = new RenderSubsystem(device, 2, null);

        // On by default: views draw from mesh scenes.
        Assert.True(subsystem.MeshScenes);
        MeshScene kept = subsystem.SyncMeshScene(world);
        Assert.Equal(1u, kept.ObjectCount);
        Assert.Same(kept, subsystem.MeshSceneOf(world));

        // A second mesh reaches it at the next sync, through the manager's marks.
        EntityHandle second = world.CreateEntity();
        meshes.Add(second).Mesh.SetDirect(cube);
        world.UpdateTransforms();
        Assert.Same(kept, subsystem.SyncMeshScene(world));
        Assert.Equal(2u, kept.ObjectCount);

        // The scene going lets go of its meshes (and the feeder of the scene's lists).
        subsystem.OnDestroying(world);
        Assert.Null(subsystem.MeshSceneOf(world));

        // Turned off, nothing is kept.
        Assert.NotNull(subsystem.SyncMeshScene(world));
        subsystem.MeshScenes = false;
        Assert.Null(subsystem.MeshSceneOf(world));
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-4f;

    /// Poses one mesh with fixed palettes, as an animator would, until told to stop.
    private sealed class FeederPose : SceneSystem, ISkinningPaletteSource
    {
        private readonly Float4x4[] m_current = [Float4x4.Translation(new Float3(0, 1, 0))];
        private readonly Float4x4[] m_previous = [Float4x4.Identity()];

        public EntityHandle Mesh = EntityHandle.Invalid;

        /// An animator whose player has not evaluated yet (its skeleton still loading): it poses
        /// the mesh, with no matrices.
        public bool Unevaluated;

        public override ISkinningPaletteSource AsSkinningPaletteSource => this;

        /// The palettes as the memory a consumer holds: what the Beef compared by address.
        public ReadOnlyMemory<Float4x4> CurrentPose => m_current;

        public ReadOnlyMemory<Float4x4> PreviousPose => m_previous;

        /// Which mesh it poses, and whether its palette has arrived.
        public ulong PosedVersion => ((ulong)Mesh.Index << 33) ^ ((ulong)Mesh.Generation << 1)
            ^ (Unevaluated ? 1UL : 0UL);

        public bool SkinningPaletteOf(EntityHandle entity, out SkinningPalette outPalette)
        {
            outPalette = default;
            if (entity != Mesh)
            {
                return false;
            }

            if (Unevaluated)
            {
                return true;
            }

            outPalette.Current = m_current;
            outPalette.Previous = m_previous;
            return true;
        }
    }

    /// A scene with a mesh manager, a mesh scene and the feeder between them, and the meshes and
    /// materials its entities draw with.
    private sealed class World : IDisposable
    {
        public World()
        {
            Stage = new Scene("feeder");
            Meshes = Stage.AddSystem<MeshComponentManager>();
            Retained = new MeshScene();
            Feeder = new MeshSceneFeeder(Stage, Retained);
            Lit = new MaterialBuilder("lit").Shader("forward").Build();
            Other = new MaterialBuilder("other").Shader("forward").Build();
        }

        public Scene Stage { get; }

        public MeshComponentManager Meshes { get; }

        public MeshScene Retained { get; }

        public MeshSceneFeeder Feeder { get; }

        public StaticMesh Cube { get; } = Primitives.Cube(1.0f);

        public StaticMesh Tall { get; } = Primitives.Cube(3.0f);

        public Material Lit { get; }

        public Material Other { get; }

        /// Every entity given a mesh, to find an extracted item's entity by.
        public List<EntityHandle> Entities { get; } = [];

        public EntityHandle Mesh(Float3 at, StaticMesh mesh) =>
            MeshUnder(at, mesh, EntityHandle.Invalid);

        public EntityHandle MeshUnder(Float3 at, StaticMesh mesh, EntityHandle parent)
        {
            EntityHandle entity = Stage.CreateEntity();
            Stage.SetLocalPosition(entity, at);
            if (parent.IsAssigned)
            {
                Stage.SetParent(entity, parent);
            }

            ref MeshComponent component = ref Meshes.Add(entity);
            component.Mesh.SetDirect(mesh);
            component.SetMaterial(Lit);
            Entities.Add(entity);
            return entity;
        }

        /// A frame's sync, then the comparison with a fresh extraction.
        public void Check(string step)
        {
            Stage.UpdateTransforms();
            Feeder.Sync();
            using ExtractedScene snapshot = new ExtractedScene();
            RenderExtract.ExtractSceneInto(Stage, snapshot);
            Assert.True(Feeder.Compare(snapshot, out string first) == 0,
                $"{step}: the Debug check agrees ({first})");
            uint drawn = 0;
            foreach (RenderData? data in snapshot.Items)
            {
                if ((data == null) || (data.Kind != RenderDataKind.Mesh))
                {
                    continue;
                }

                MeshRenderData item = (MeshRenderData)data;
                if (item.MultiMesh)
                {
                    continue;
                }

                drawn++;
                EntityHandle entity = EntityHandle.Invalid;
                foreach (EntityHandle candidate in Entities)
                {
                    if (Stage.IsValid(candidate)
                        && (RenderExtract.PackEntity(candidate) == item.EntityId))
                    {
                        entity = candidate;
                    }
                }

                Assert.True(entity.IsAssigned, $"{step}: an extracted mesh's entity");
                MeshObjectHandle handle = Feeder.ObjectOf(entity);
                Assert.True(Retained.IsValid(handle), $"{step}: the drawn mesh's object");
                Float4 sphere = Retained.Spheres[(int)handle.Index];
                Assert.True(IsNear(sphere.X, item.WorldCenter.X), $"{step}: sphere x");
                Assert.True(IsNear(sphere.Y, item.WorldCenter.Y), $"{step}: sphere y");
                Assert.True(IsNear(sphere.Z, item.WorldCenter.Z), $"{step}: sphere z");
                Assert.True(IsNear(sphere.W, item.WorldRadius), $"{step}: sphere radius");
                MeshBatchView batch = Retained.Batch(Retained.BatchOf(handle));
                Assert.True(ReferenceEquals(batch.Mesh, item.Mesh), $"{step}: mesh");
                Assert.False(batch.Materials.IsEmpty, $"{step}: materials");
                Assert.True(ReferenceEquals(batch.Materials.Span[0], item.Material),
                    $"{step}: material");
                Assert.True(batch.Category == item.Category, $"{step}: category");
                MeshInstanceData record = Retained.Records[(int)Retained.SlotOf(handle)];
                Assert.True(IsNear(record.World.M[3][0], item.World.M[3][0]), $"{step}: world x");
                Assert.True(IsNear(record.World.M[3][1], item.World.M[3][1]), $"{step}: world y");
                Assert.True(IsNear(record.Tint.R, item.Color.R), $"{step}: tint red");
                Assert.True(IsNear(record.Tint.G, item.Color.G), $"{step}: tint green");
                Assert.True((Retained.Casters[(int)handle.Index] != 0) == item.CastShadows,
                    $"{step}: shadow casting");
            }

            // Nothing more visible than extraction draws.
            uint visible = 0;
            foreach (Float4 sphere in Retained.Spheres)
            {
                if (sphere.W >= 0.0f)
                {
                    visible++;
                }
            }

            Assert.True(visible == drawn, $"{step}: as many visible as drawn");
        }

        public void Dispose()
        {
            // The feeder first: it lets go of the scene's lists and the manager's marking.
            Feeder.Dispose();
            Stage.Dispose();
        }
    }
}
