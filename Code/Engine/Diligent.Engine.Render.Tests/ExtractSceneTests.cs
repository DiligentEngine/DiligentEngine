using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// The scene to renderer bridge: entities with meshes and a camera go in, an ExtractedScene
/// the scene agnostic renderer can consume comes out.
///
/// In the shared collection: two cases bracket the global job system.
[Collection(SharedGlobals.Name)]
public sealed class ExtractSceneTests
{
    [Fact]
    public void ExtractBuildsTheDrawListAndReadsTheCamera()
    {
        using Scene scene = new Scene("world");
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();

        EntityHandle camEntity = scene.CreateEntity("camera");
        scene.SetLocalPosition(camEntity, new Float3(0, 0, 5));
        cameras.Add(camEntity).Aspect = 1.0f;

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = new MaterialBuilder("lit").Shader("forward").Build();

        EntityHandle a = scene.CreateEntity("a");
        scene.SetLocalPosition(a, new Float3(-2, 0, 0));
        {
            ref MeshComponent component = ref meshes.Add(a);
            component.Mesh.SetDirect(cube);
            component.SetMaterial(material);
            component.Color = new Color(0.2f, 0.4f, 0.8f, 1.0f);
        }

        EntityHandle b = scene.CreateEntity("b");
        scene.SetLocalPosition(b, new Float3(3, 0, 0));
        {
            ref MeshComponent component = ref meshes.Add(b);
            component.Mesh.SetDirect(cube);
            component.SetMaterial(material);
        }

        scene.UpdateTransforms();

        ViewCamera view = new ViewCamera();
        Assert.True(RenderExtract.ExtractPrimaryCamera(scene, ref view));

        // The view is the INVERSE of the camera's world matrix.
        Assert.True(IsNear(view.View.M[3][2], -5.0f));

        // A real perspective projection.
        Assert.False(IsNear(view.Projection.M[2][3], 0.0f));

        // The projection takes the shape the view draws into when given one, the authored
        // aspect otherwise: x scale = y scale / aspect.
        float authored = view.Projection.M[1][1] / view.Projection.M[0][0];
        ViewCamera wide = new ViewCamera();
        Assert.True(RenderExtract.ExtractPrimaryCamera(scene, ref wide, 3.0f));

        // The view's aspect, not the authored one.
        Assert.True(IsNear(wide.Projection.M[1][1] / wide.Projection.M[0][0], 3.0f));
        Assert.False(IsNear(authored, 3.0f));

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, snapshot);
        Assert.Equal(2, snapshot.Size);

        float sumX = 0.0f;
        bool sawBlue = false;
        foreach (RenderData? item in snapshot.Items)
        {
            MeshRenderData data = (MeshRenderData)item!;

            // An opaque material lands in the opaque category.
            Assert.Equal(RenderCategories.Opaque, data.Category);
            Assert.Same(cube, data.Mesh);
            Assert.Same(material, data.Material);

            // Tagged with a packed entity handle.
            Assert.NotEqual(0ul, data.EntityId);
            sumX += data.World.M[3][0];

            // The per instance tint carries through, decoded to linear.
            if (IsNear(data.Color.B, SrgbToLinear(0.8f)))
            {
                sawBlue = true;
            }
        }

        Assert.True(IsNear(sumX, 1.0f));
        Assert.True(sawBlue);
    }

    [Fact]
    public void ExtractSkipsInvisibleAndMeshlessComponents()
    {
        using Scene scene = new Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();

        StaticMesh mesh = Primitives.Quad();

        EntityHandle visible = scene.CreateEntity();
        meshes.Add(visible).Mesh.SetDirect(mesh);

        EntityHandle hidden = scene.CreateEntity();
        {
            ref MeshComponent component = ref meshes.Add(hidden);
            component.Mesh.SetDirect(mesh);
            component.Visible = false;
        }

        // No mesh assigned at all.
        _ = meshes.Add(scene.CreateEntity());

        EntityHandle secondary = scene.CreateEntity();
        cameras.Add(secondary).Primary = false;

        scene.UpdateTransforms();

        ViewCamera view = new ViewCamera();

        // No primary camera.
        Assert.False(RenderExtract.ExtractPrimaryCamera(scene, ref view));

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, snapshot);

        // Only the visible, meshed one.
        Assert.Equal(1, snapshot.Size);
    }

    /// A skinned mesh culls by its pose, not its bind pose: a character walked fifty metres
    /// from its bind pose by its root joint vanished whenever the bind pose box left the view,
    /// and drew when it was out of it.
    [Fact]
    public void ASkinnedMeshCullsByItsPose()
    {
        using Scene scene = new Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        StaticMesh quad = Primitives.Quad();
        SkinnedMesh mesh = new SkinnedMesh();
        foreach (StaticMeshVertex vertex in quad.Vertices)
        {
            mesh.Vertices.Add(vertex);

            // Every vertex on joint 0.
            mesh.Skinning.Add(VertexSkinning.Create());
        }

        mesh.Bounds = mesh.CalculateBounds();
        mesh.CalculateJointBounds();
        Float4x4[] pose = [Float4x4.Translation(new Float3(50.0f, 0.0f, 0.0f))];
        EntityHandle entity = scene.CreateEntity();
        meshes.Add(entity).Mesh.SetDirect(mesh);
        FixedPose poser = scene.AddSystem<FixedPose>();
        poser.Mesh = entity;
        poser.Current = pose;
        scene.UpdateTransforms();

        using ExtractedScene posed = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, posed);
        Assert.Equal(1, posed.Size);
        MeshRenderData data = (MeshRenderData)posed.Items[0]!;
        Assert.True(IsNear(data.WorldCenter.X, 50.0f));
        Assert.True(IsNear(data.WorldRadius, Length(mesh.Bounds.Extents())));

        // Without a pose it draws, and culls, as bound.
        poser.Mesh = EntityHandle.Invalid;
        using ExtractedScene still = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, still);
        Assert.Equal(1, still.Size);
        Assert.True(IsNear(((MeshRenderData)still.Items[0]!).WorldCenter.X,
            mesh.Bounds.Center().X));
    }

    /// A skinned mesh in a scene that is not simulating reports no motion. The animator's last
    /// two poses stay a step apart while nothing advances them; drawn as motion, TAA kept
    /// dropping its history on a paused character.
    [Fact]
    public void ASkinnedMeshInASceneThatIsNotSimulatingReportsNoMotion()
    {
        using Scene scene = new Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        StaticMesh mesh = Primitives.Quad();
        Float4x4[] pose = [Float4x4.Translation(new Float3(0.1f, 0.0f, 0.0f))];
        Float4x4[] lastPose = [Float4x4.Identity()];
        {
            EntityHandle entity = scene.CreateEntity();
            meshes.Add(entity).Mesh.SetDirect(mesh);
            FixedPose posing = scene.AddSystem<FixedPose>();
            posing.Mesh = entity;
            posing.Current = pose;
            posing.Previous = lastPose;
        }

        scene.UpdateTransforms();

        using ExtractedScene running = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, running);
        Assert.Equal(1, running.Size);
        foreach (RenderData? item in running.Items)
        {
            Assert.True(((MeshRenderData)item!).PreviousBoneMatrices.Span[0]
                == lastPose[0]);
        }

        scene.SetSimulationEnabled(false);
        using ExtractedScene paused = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, paused);
        Assert.Equal(1, paused.Size);
        foreach (RenderData? item in paused.Items)
        {
            MeshRenderData data = (MeshRenderData)item!;

            // Still drawn in its pose, and that pose as last frame's: no motion.
            Assert.True(data.BoneMatrices.Span[0] == pose[0]);
            Assert.True(data.PreviousBoneMatrices.IsEmpty);
        }
    }

    [Fact]
    public void ExtractOnASceneWithoutRenderManagersIsEmpty()
    {
        using Scene scene = new Scene();
        _ = scene.CreateEntity();
        scene.UpdateTransforms();

        ViewCamera view = new ViewCamera();
        Assert.False(RenderExtract.ExtractPrimaryCamera(scene, ref view));

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, snapshot);
        Assert.Equal(0, snapshot.Size);
    }

    /// Past the threshold the extraction fans out. Every renderable has to land exactly once.
    [Fact]
    public void ParallelExtractionTakesEveryRenderableExactlyOnce()
    {
        GlobalJobSystem.Init(4);
        try
        {
            const int Count = 2000;
            using Scene scene = new Scene();
            BuildBigScene(scene, Count);

            RenderContext context = new RenderContext();
            context.BeginFrame((uint)GlobalJobSystem.Current!.SlotCount);

            using ExtractedScene snapshot = new ExtractedScene();
            RenderExtract.ExtractSceneInto(scene, snapshot, context);

            // No drops and no duplicates.
            Assert.Equal(Count, snapshot.Size);
            Assert.Equal((double)Count * (Count - 1) / 2.0, SumWorldX(snapshot));
        }
        finally
        {
            GlobalJobSystem.Shutdown();
        }
    }

    [Fact]
    public void ContextExtractionFallsBackToSerialWithoutAJobSystem()
    {
        // None started while this collection's classes run one after another.
        Assert.False(GlobalJobSystem.Has);

        using Scene scene = new Scene();
        BuildBigScene(scene, 50);

        RenderContext context = new RenderContext();
        context.BeginFrame(1);

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, snapshot, context);

        Assert.Equal(50, snapshot.Size);
        Assert.Equal(50.0 * 49 / 2.0, SumWorldX(snapshot));
    }

    [Fact]
    public void ATransparentMaterialLandsInTheTransparentCategory()
    {
        using Scene scene = new Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();

        StaticMesh mesh = Primitives.Quad();
        Material glass = new MaterialBuilder("glass").Shader("forward").Transparent().Build();

        EntityHandle entity = scene.CreateEntity();
        {
            ref MeshComponent component = ref meshes.Add(entity);
            component.Mesh.SetDirect(mesh);
            component.SetMaterial(glass);
        }

        scene.UpdateTransforms();

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, snapshot);
        Assert.Equal(1, snapshot.Size);
        Assert.Equal(RenderCategories.Transparent, snapshot.Items[0]!.Category);
    }

    /// A storefront pane, its frame opaque in slot zero and its glass blended in slot one, comes
    /// as one item per category, on both extraction paths: one item would draw the glass in the
    /// opaque pass (and its depth in the prepass), hiding the store behind it. A mesh whose slots
    /// are all opaque stays one item.
    [Fact]
    public void AMeshWhoseSlotsDrawInDifferentCategoriesSplitsOneItemPerCategory()
    {
        using Scene scene = new Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        StaticMesh mesh = Primitives.Quad();
        Material frame = new MaterialBuilder("frame").Shader("forward").Build();
        Material trim = new MaterialBuilder("trim").Shader("forward").Build();
        Material glass = new MaterialBuilder("glass").Shader("forward").Transparent().Build();

        EntityHandle pane = scene.CreateEntity();
        {
            ref MeshComponent component = ref meshes.Add(pane);
            component.Mesh.SetDirect(mesh);
            component.SetMaterials([frame, glass, trim]);
        }

        EntityHandle wall = scene.CreateEntity();
        {
            ref MeshComponent component = ref meshes.Add(wall);
            component.Mesh.SetDirect(mesh);
            component.SetMaterials([frame, trim]);
        }

        scene.UpdateTransforms();

        for (int pass = 0; pass < 2; pass++)
        {
            using ExtractedScene snapshot = new ExtractedScene();
            if (pass == 0)
            {
                RenderExtract.ExtractSceneInto(scene, snapshot);
            }
            else
            {
                // The context's path splits alike.
                RenderContext context = new RenderContext();
                context.BeginFrame(1);
                RenderExtract.ExtractSceneInto(scene, snapshot, context);
            }

            // The pane twice (opaque, transparent), the wall once.
            Assert.Equal(3, snapshot.Size);
            int paneOpaque = 0;
            int paneGlass = 0;
            int walls = 0;
            foreach (RenderData? item in snapshot.Items)
            {
                MeshRenderData data = (MeshRenderData)item!;
                if (data.SubmeshMaterialCount == 3)
                {
                    Assert.True(data.CategorySlots);
                    Assert.Same(frame, data.Material);
                    paneOpaque += (data.Category == RenderCategories.Opaque) ? 1 : 0;
                    paneGlass += (data.Category == RenderCategories.Transparent) ? 1 : 0;
                }
                else
                {
                    // Every slot opaque: one item, as before.
                    Assert.False(data.CategorySlots);
                    Assert.Equal(RenderCategories.Opaque, data.Category);
                    walls++;
                }
            }

            Assert.Equal(1, paneOpaque);
            Assert.Equal(1, paneGlass);
            Assert.Equal(1, walls);
        }
    }

    /// A mesh's fade is carried clamped, and a faded opaque mesh draws Masked: out of the depth
    /// prepass, whose depth would hide what shows through it. A faded transparent one stays
    /// Transparent.
    [Fact]
    public void AMeshsFadeIsClampedAndAFadedOpaqueMeshDrawsMasked()
    {
        using Scene scene = new Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();

        StaticMesh mesh = Primitives.Quad();
        Material plaster = new MaterialBuilder("plaster").Shader("forward").Build();
        Material glass = new MaterialBuilder("glass").Shader("forward").Transparent().Build();

        // Solid, half faded, over faded (clamps to one), and a faded transparent one.
        float[] fades = [0.0f, 0.5f, 3.0f, 0.5f];
        for (int i = 0; i < 4; i++)
        {
            ref MeshComponent component = ref meshes.Add(scene.CreateEntity());
            component.Mesh.SetDirect(mesh);
            component.SetMaterial((i == 3) ? glass : plaster);
            component.Fade = fades[i];
        }

        scene.UpdateTransforms();

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, snapshot);
        Assert.Equal(4, snapshot.Size);
        int solid = 0;
        int half = 0;
        int gone = 0;
        int glassy = 0;
        foreach (RenderData? item in snapshot.Items)
        {
            MeshRenderData data = (MeshRenderData)item!;
            if (data.Category == RenderCategories.Transparent)
            {
                glassy += IsNear(data.Fade, 0.5f) ? 1 : 0;
            }
            else if (data.Fade == 0.0f)
            {
                solid += (data.Category == RenderCategories.Opaque) ? 1 : 0;
            }
            else if (IsNear(data.Fade, 0.5f))
            {
                half += (data.Category == RenderCategories.Masked) ? 1 : 0;
            }
            else if (IsNear(data.Fade, 1.0f))
            {
                gone += (data.Category == RenderCategories.Masked) ? 1 : 0;
            }
        }

        // A solid mesh stays opaque, for the prepass; a half faded one draws masked; an over
        // faded one is clamped to one, masked; a faded transparent one stays transparent.
        Assert.Equal(1, solid);
        Assert.Equal(1, half);
        Assert.Equal(1, gone);
        Assert.Equal(1, glassy);
    }

    /// A mesh's own material properties reach its draw, with a version that changes with them;
    /// a mesh without any lends none.
    [Fact]
    public void AMeshsOwnMaterialPropertiesReachItsDrawWithTheirVersion()
    {
        using Scene scene = new Scene("overrides");
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = new MaterialBuilder("lit").Shader("forward").Build();

        EntityHandle plain = scene.CreateEntity("plain");
        {
            ref MeshComponent component = ref meshes.Add(plain);
            component.Mesh.SetDirect(cube);
            component.SetMaterial(material);
        }

        EntityHandle glowing = scene.CreateEntity("glowing");
        {
            ref MeshComponent mc = ref meshes.Add(glowing);
            mc.Mesh.SetDirect(cube);
            mc.SetMaterial(material);
            mc.SetMaterialProperty(0, "EmissiveColor", new Float4(0.3f, 0.4f, 0.5f, 2.0f),
                (uint)System.Runtime.CompilerServices.Unsafe.SizeOf<Float4>());
            mc.SetMaterialProperty(0, "Roughness", new Float4(0.2f, 0, 0, 0), sizeof(float));
        }

        scene.UpdateTransforms();

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, snapshot);
        MeshRenderData? a = DrawOf(snapshot, plain);
        MeshRenderData? b = DrawOf(snapshot, glowing);
        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.Equal(0, a.OverrideCount);
        Assert.True(a.Overrides.IsEmpty);
        Assert.Equal(2, b.OverrideCount);
        Assert.Equal("EmissiveColor", b.Overrides.Span[0].Name);
        Assert.Equal(2.0f, b.Overrides.Span[0].Value.W);
        Assert.Equal((uint)sizeof(float), b.Overrides.Span[1].Size);
        uint version = b.OverrideVersion;

        // A change (here a clear) bumps the version the renderer compares.
        Assert.True(meshes.Edit(glowing).ClearMaterialProperty(0, "Roughness"));
        Assert.False(meshes.Edit(glowing).ClearMaterialProperty(0, "Roughness"));
        using ExtractedScene later = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, later);
        MeshRenderData? c = DrawOf(later, glowing);
        Assert.NotNull(c);
        Assert.Equal(1, c.OverrideCount);
        Assert.NotEqual(version, c.OverrideVersion);
    }

    /// Builds a scene of `count` quads at world x of nought through count minus one.
    private static void BuildBigScene(Scene scene, int count)
    {
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        StaticMesh mesh = Primitives.Quad();
        Material material = new MaterialBuilder("lit").Shader("forward").Build();

        for (int i = 0; i < count; i++)
        {
            EntityHandle entity = scene.CreateEntity();
            scene.SetLocalPosition(entity, new Float3(i, 0, 0));
            ref MeshComponent component = ref meshes.Add(entity);
            component.Mesh.SetDirect(mesh);
            component.SetMaterial(material);
        }

        scene.UpdateTransforms();
    }

    /// The world x sum is a drop and duplicate proof invariant: every entity contributes its
    /// index exactly once.
    private static double SumWorldX(ExtractedScene snapshot)
    {
        double sum = 0;
        foreach (RenderData? item in snapshot.Items)
        {
            sum += ((MeshRenderData)item!).World.M[3][0];
        }

        return sum;
    }

    private static MeshRenderData? DrawOf(ExtractedScene snapshot, EntityHandle entity)
    {
        foreach (RenderData? item in snapshot.Items)
        {
            if ((item != null) && (item.EntityId == RenderExtract.PackEntity(entity)))
            {
                return (MeshRenderData)item;
            }
        }

        return null;
    }

    /// Poses one mesh with fixed palettes, as an animator would.
    private sealed class FixedPose : SceneSystem, ISkinningPaletteSource
    {
        public EntityHandle Mesh = EntityHandle.Invalid;

        /// The palettes themselves, where the Beef held pointers into the caller's arrays.
        public Float4x4[]? Current;
        public Float4x4[]? Previous;

        public override ISkinningPaletteSource AsSkinningPaletteSource => this;

        public ulong PosedVersion => ((ulong)Mesh.Index << 33) ^ ((ulong)Mesh.Generation << 1)
            ^ ((Current != null) ? 1UL : 0UL);

        public bool SkinningPaletteOf(EntityHandle entity, out SkinningPalette outPalette)
        {
            outPalette = default;
            if (entity != Mesh)
            {
                return false;
            }

            outPalette.Current = Current ?? default(ReadOnlyMemory<Float4x4>);
            outPalette.Previous = Previous ?? default(ReadOnlyMemory<Float4x4>);
            return true;
        }
    }
}
