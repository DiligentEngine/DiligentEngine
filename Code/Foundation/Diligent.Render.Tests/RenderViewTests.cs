using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// A view over a snapshot: what it draws, in what order, and what it culls.
///
public sealed class RenderViewTests
{
    private static Float4x4 Projection() =>
        Float4x4.PerspectiveFovRH(1.0f, 1.0f, 0.1f, 100.0f);

    /// Looking down negative Z from the origin, which is where a right handed camera looks.
    private static ViewCamera LookingForward()
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0, 0, -1),
                new Float3(0, 1, 0)),
            Projection = Projection(),
            FarZ = 100.0f,
        };
        return camera;
    }

    /// A mesh at a distance ahead of the camera.
    private static MeshRenderData AddMeshAt(ExtractedScene scene, float distance, ushort category)
    {
        MeshRenderData mesh = scene.Add<MeshRenderData>();
        mesh.Category = category;
        mesh.WorldCenter = new Float3(0, 0, -distance);
        mesh.WorldRadius = 1.0f;
        return mesh;
    }

    /// A scene size of its own runs the chain at it and remembers the output rectangle; the same
    /// size as the viewport is no scaling at all.
    [Fact]
    public void ASceneSizeSplitsTheSceneFromTheOutput()
    {
        RenderView view = new RenderView();
        ViewSettings settings = new ViewSettings
        {
            ViewportX = 160,
            ViewportWidth = 960,
            ViewportHeight = 540,
            Scene = new SceneSize(1280, 720),
        };
        view.Bind(null, new ViewCamera(), settings, TextureViewHandle.Invalid,
            TextureFormat.RGBA8Unorm, 1280, 540);
        Assert.True(view.IsScaled);
        Assert.True((view.Width == 1280) && (view.Height == 720),
            "the chain runs at the scene size");
        Assert.True((view.ViewportX == 0) && (view.ViewportWidth == 1280)
            && (view.ViewportHeight == 720));
        Assert.True((view.OutputWidth == 1280) && (view.OutputHeight == 540));
        Assert.True((view.OutputViewportX == 160) && (view.OutputViewportWidth == 960)
            && (view.OutputViewportHeight == 540));

        settings.Scene = new SceneSize(960, 540);
        view.Bind(null, new ViewCamera(), settings, TextureViewHandle.Invalid,
            TextureFormat.RGBA8Unorm, 1280, 540);
        Assert.False(view.IsScaled, "the viewport's own size is not a scale");
        Assert.True((view.Width == 1280) && (view.ViewportX == 160));
    }

    /// A fit's scene size: Letterbox shows the whole image, Crop the centred slice that fills.
    [Fact]
    public void AFitGivesTheSceneSizeAndItsShownSlice()
    {
        SceneSize letterbox = SceneSize.FromFit(new ContentFit(
            new Rectangle(0, 0, 1920, 1080), new Float2(1280, 960), FitMode.Letterbox));
        Assert.True((letterbox.Width == 1280) && (letterbox.Height == 960));
        Assert.True((letterbox.SourceX == 0.0f) && (letterbox.SourceWidth == 1.0f)
            && (letterbox.SourceHeight == 1.0f));

        // 4:3 cropped to fill 16:9: the full width, the middle three quarters of the height.
        SceneSize crop = SceneSize.FromFit(new ContentFit(
            new Rectangle(0, 0, 1920, 1080), new Float2(1280, 960), FitMode.Crop));
        Assert.True((crop.SourceX == 0.0f) && (crop.SourceWidth == 1.0f));
        Assert.True((Abs(crop.SourceHeight - 0.75f) < 1e-4f)
            && (Abs(crop.SourceY - 0.125f) < 1e-4f));
    }

    /// Far faded vegetation drew as flat grey silhouettes: the depth prepass left the camera
    /// position at the origin, so a set dissolved by its distance from there in depth but from the
    /// camera in colour. Every camera pass builds its context through ForCamera, which carries the
    /// camera whole.
    [Fact]
    public void ACameraPassContextCarriesTheCamerasPositionMatrixAndSceneClock()
    {
        using ExtractedScene scene = new ExtractedScene();
        ViewCamera camera = new ViewCamera
        {
            Position = new Float3(1200.0f, 80.0f, -640.0f),
        };
        camera.View = Float4x4.LookAtRH(camera.Position, new Float3(1200.0f, 0.0f, -400.0f),
            new Float3(0, 1, 0));
        camera.Projection = Projection();
        RenderView view = new RenderView();
        view.Bind(scene, camera, new ViewSettings(), TextureViewHandle.Invalid,
            TextureFormat.RGBA8Unorm, 64, 64);

        RenderRecordContext context = RenderRecordContext.ForCamera(view, 3.0f, 2.5f);
        Assert.Same(view, context.View);
        Assert.True((context.CameraPos.X == 1200.0f) && (context.CameraPos.Y == 80.0f)
            && (context.CameraPos.Z == -640.0f));
        Assert.True((context.ViewMatrix.M[3][0] == camera.View.M[3][0])
            && (context.ViewMatrix.M[3][2] == camera.View.M[3][2]));
        Assert.True((context.TimeSeconds == 3.0f) && (context.PrevTimeSeconds == 2.5f),
            "no scene clock: the frame's");

        scene.SetTime(10.0f, 9.5f);
        context = RenderRecordContext.ForCamera(view, 3.0f, 2.5f);
        Assert.True((context.TimeSeconds == 10.0f) && (context.PrevTimeSeconds == 9.5f),
            "a scene clock wins");
    }

    /// Opaque work sorts FRONT TO BACK, so the nearest draws first and rejects what is behind it.
    [Fact]
    public void OpaqueDrawsSortNearestFirst()
    {
        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData near = AddMeshAt(scene, 5.0f, RenderCategories.Opaque);
        MeshRenderData far = AddMeshAt(scene, 50.0f, RenderCategories.Opaque);

        RenderView view = new RenderView();
        view.Bind(scene, LookingForward(), new ViewSettings(), TextureViewHandle.Invalid,
            TextureFormat.BGRA8Unorm, 800, 600);

        List<DrawItem> scratch = [];
        view.BuildDrawList(scratch);

        Assert.Equal(2, view.DrawList.Length);
        Assert.Same(near, view.DrawList[0].Data);
        Assert.Same(far, view.DrawList[1].Data);
    }

    /// Blended work sorts BACK TO FRONT, because the order is the result.
    [Fact]
    public void BlendedDrawsSortFurthestFirst()
    {
        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData near = AddMeshAt(scene, 5.0f, RenderCategories.Transparent);
        MeshRenderData far = AddMeshAt(scene, 50.0f, RenderCategories.Transparent);

        RenderView view = new RenderView();
        view.Bind(scene, LookingForward(), new ViewSettings(), TextureViewHandle.Invalid,
            TextureFormat.BGRA8Unorm, 800, 600);

        List<DrawItem> scratch = [];
        view.BuildDrawList(scratch);

        Assert.Same(far, view.DrawList[0].Data);
        Assert.Same(near, view.DrawList[1].Data);
    }

    /// The CATEGORY outranks depth, so every opaque draw precedes every blended one whatever their
    /// distances.
    [Fact]
    public void EveryOpaqueDrawPrecedesTheBlendedOnes()
    {
        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData blendedNear = AddMeshAt(scene, 1.0f, RenderCategories.Transparent);
        MeshRenderData opaqueFar = AddMeshAt(scene, 90.0f, RenderCategories.Opaque);

        RenderView view = new RenderView();
        view.Bind(scene, LookingForward(), new ViewSettings(), TextureViewHandle.Invalid,
            TextureFormat.BGRA8Unorm, 800, 600);

        List<DrawItem> scratch = [];
        view.BuildDrawList(scratch);

        Assert.Same(opaqueFar, view.DrawList[0].Data);
        Assert.Same(blendedNear, view.DrawList[1].Data);
    }

    /// Culling rejects what the frustum misses, and counts what it looked at.
    [Fact]
    public void CullingRejectsWhatIsOutsideTheFrustum()
    {
        using ExtractedScene scene = new ExtractedScene();
        _ = AddMeshAt(scene, 10.0f, RenderCategories.Opaque);

        MeshRenderData behind = scene.Add<MeshRenderData>();
        behind.WorldCenter = new Float3(0, 0, 500);
        behind.WorldRadius = 1.0f;

        RenderView view = new RenderView();
        view.Bind(scene, LookingForward(), new ViewSettings(), TextureViewHandle.Invalid,
            TextureFormat.BGRA8Unorm, 800, 600);

        List<DrawItem> scratch = [];
        view.BuildDrawList(scratch, true);

        Assert.Equal(2u, view.SceneItemCount);
        Assert.Equal(1u, view.CulledCount);
        Assert.Equal(1, view.DrawList.Length);
    }

    /// With culling OFF nothing is tested, and the counts say so.
    [Fact]
    public void WithoutCullingNothingIsTested()
    {
        using ExtractedScene scene = new ExtractedScene();
        _ = AddMeshAt(scene, 10.0f, RenderCategories.Opaque);

        MeshRenderData behind = scene.Add<MeshRenderData>();
        behind.WorldCenter = new Float3(0, 0, 500);

        RenderView view = new RenderView();
        view.Bind(scene, LookingForward(), new ViewSettings(), TextureViewHandle.Invalid,
            TextureFormat.BGRA8Unorm, 800, 600);

        List<DrawItem> scratch = [];
        view.BuildDrawList(scratch, false);

        Assert.Equal(0u, view.CulledCount);
        Assert.Equal(2, view.DrawList.Length);
    }

    /// A view with no snapshot draws nothing rather than faulting.
    [Fact]
    public void AnUnboundViewDrawsNothing()
    {
        RenderView view = new RenderView();
        List<DrawItem> scratch = [];

        view.BuildDrawList(scratch);
        Assert.True(view.DrawList.IsEmpty);
        Assert.Equal(0u, view.SceneItemCount);
    }

    /// A stated viewport is a SUB RECTANGLE of the target; without one the view covers all of it.
    [Fact]
    public void TheViewportDefaultsToTheWholeTarget()
    {
        using ExtractedScene scene = new ExtractedScene();
        RenderView view = new RenderView();

        view.Bind(scene, LookingForward(), new ViewSettings(), TextureViewHandle.Invalid,
            TextureFormat.BGRA8Unorm, 800, 600);
        Assert.True((view.ViewportX == 0) && (view.ViewportY == 0));
        Assert.True((view.ViewportWidth == 800) && (view.ViewportHeight == 600));

        ViewSettings settings = new ViewSettings
        {
            ViewportX = 400,
            ViewportWidth = 400,
            ViewportHeight = 300,
        };
        view.Bind(scene, LookingForward(), settings, TextureViewHandle.Invalid,
            TextureFormat.BGRA8Unorm, 800, 600);

        Assert.Equal(400, view.ViewportX);
        Assert.True((view.ViewportWidth == 400) && (view.ViewportHeight == 300));
        Assert.True((view.Width == 800) && (view.Height == 600),
            "the target is still the target");
    }

    /// The jitter shifts clip space by a constant number of pixels, which is what temporal
    /// antialiasing samples between.
    [Fact]
    public void TheProjectionJitterShiftsClipSpace()
    {
        using ExtractedScene scene = new ExtractedScene();
        RenderView view = new RenderView();
        view.Bind(scene, LookingForward(), new ViewSettings(), TextureViewHandle.Invalid,
            TextureFormat.BGRA8Unorm, 800, 600);

        Float4x4 before = view.Camera.Projection;
        view.ApplyProjectionJitter(0.01f, -0.02f);
        Float4x4 after = view.Camera.Projection;

        Assert.Equal(before.M[2][0] + 0.01f, after.M[2][0]);
        Assert.Equal(before.M[2][1] - 0.02f, after.M[2][1]);
        Assert.Equal(before.M[0][0], after.M[0][0]);
    }

    /// Binding a view again CLEARS its draw list, so a pooled view does not draw the last frame's
    /// scene.
    [Fact]
    public void BindingAgainClearsTheDrawList()
    {
        using ExtractedScene scene = new ExtractedScene();
        _ = AddMeshAt(scene, 10.0f, RenderCategories.Opaque);

        RenderView view = new RenderView();
        view.Bind(scene, LookingForward(), new ViewSettings(), TextureViewHandle.Invalid,
            TextureFormat.BGRA8Unorm, 800, 600);

        List<DrawItem> scratch = [];
        view.BuildDrawList(scratch);
        Assert.Equal(1, view.DrawList.Length);

        view.Bind(scene, LookingForward(), new ViewSettings(), TextureViewHandle.Invalid,
            TextureFormat.BGRA8Unorm, 800, 600);
        Assert.True(view.DrawList.IsEmpty);
    }

    /// The pool hands out views that STAY PUT, so growing it never invalidates one somebody has
    /// already acquired.
    [Fact]
    public void ThePoolHandsOutStableViews()
    {
        RenderViewPool pool = new RenderViewPool();
        pool.Begin();

        RenderView first = pool.Acquire();
        RenderView second = pool.Acquire();

        Assert.NotSame(first, second);
        Assert.Equal(2, pool.ActiveCount);
        Assert.Same(first, pool.At(0));

        // Growing the pool past its capacity leaves the earlier views where they were.
        for (int i = 0; i < 16; i++)
        {
            _ = pool.Acquire();
        }

        Assert.Same(first, pool.At(0));
        Assert.Same(second, pool.At(1));
    }

    /// Beginning REWINDS the pool, keeping the views and their draw list storage.
    [Fact]
    public void BeginningRewindsThePool()
    {
        RenderViewPool pool = new RenderViewPool();

        pool.Begin();
        RenderView first = pool.Acquire();
        _ = pool.Acquire();
        Assert.Equal(2, pool.ActiveCount);

        pool.Begin();
        Assert.Equal(0, pool.ActiveCount);
        Assert.Same(first, pool.Acquire());
    }

    /// Rewinding lets each view go of what it was bound to: a view no frame acquires again must
    /// not keep its last scene alive through its key and debug lists.
    [Fact]
    public void BeginningLetsTheViewsGoOfTheirScene()
    {
        RenderViewPool pool = new RenderViewPool();
        pool.Begin();
        RenderView view = pool.Acquire();
        view.SetDebugScene(new object());
        view.SetDebugView(new object());
        view.SetSceneKey(new object());

        pool.Begin();
        Assert.Null(view.SceneKey);
        Assert.Null(view.DebugScene);
        Assert.Null(view.DebugViewList);
        Assert.Null(view.Scene);
    }

    /// The opaque debug and identity slots are carried per view, which is what lets an editor
    /// viewport draw a grid that appears only in it.
    ///
    /// The Beef handed in the ADDRESSES of three locals, the slots being `void*`; the C# slots are
    /// objects, so three distinct objects stand in and the check is identity.
    [Fact]
    public void TheOpaqueSlotsAreCarriedPerView()
    {
        RenderView view = new RenderView();
        object sceneDebug = new object();
        object viewDebug = new object();
        object key = new object();

        view.SetDebugScene(sceneDebug);
        view.SetDebugView(viewDebug);
        view.SetSceneKey(key);

        Assert.Same(sceneDebug, view.DebugScene);
        Assert.Same(viewDebug, view.DebugViewList);
        Assert.Same(key, view.SceneKey);
    }

    /// The draw list as it was built before the snapshot's index (each item reached through its
    /// reference for its sphere, category and batch key): the reference the indexed build must
    /// match.
    private static void DrawListByItem(ExtractedScene scene, ViewCamera camera, bool cull,
        List<DrawItem> list)
    {
        BoundingFrustum frustum = new BoundingFrustum(camera.ViewProjection);
        float inverseFar = (camera.FarZ > 0.0f) ? (1.0f / camera.FarZ) : 1.0f;
        foreach (RenderData? data in scene.Items)
        {
            if ((data == null)
                || (cull && (Contains(frustum,
                    new BoundingSphere(data.WorldCenter, data.WorldRadius))
                    == ContainmentType.Disjoint)))
            {
                continue;
            }

            Float3 viewCenter = TransformPoint(data.WorldCenter, camera.View);
            bool backToFront =
                CategoryRegistry.Instance.Sort(data.Category) == SortMode.BackToFront;
            ulong key = SortKeys.MakeSortKey(data.Category,
                backToFront ? 0u : data.SortBatchKey,
                SortKeys.QuantizeDepth(-viewCenter.Z * inverseFar, backToFront));
            list.Add(new DrawItem(key, data));
        }

        DrawItemSorter.RadixSortDrawItems(list, []);
    }

    [Fact]
    public void TheDrawListOverTheSnapshotsIndexListsTheSameItemsInTheSameOrderAsThroughEachItem()
    {
        using ExtractedScene scene = new ExtractedScene();
        Diligent.Core.Random random = new Diligent.Core.Random(7);
        ushort[] categories =
            [RenderCategories.Opaque, RenderCategories.Masked, RenderCategories.Transparent];
        for (uint i = 0; i < 500; i++)
        {
            MeshRenderData mesh = scene.Add<MeshRenderData>();
            mesh.WorldCenter = new Float3(Unit(ref random) * 60.0f, Unit(ref random) * 60.0f,
                Unit(ref random) * 60.0f);
            mesh.WorldRadius = 0.5f + ((random.NextU32() % 300) / 100.0f);
            mesh.Category = categories[random.NextU32() % 3];
            mesh.SortBatchKey = random.NextU32() % 16;
        }

        ViewCamera camera = new ViewCamera
        {
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
            FarZ = 100.0f,
        };
        List<DrawItem> scratch = [];
        foreach (bool cull in (bool[])[true, false])
        {
            RenderView view = new RenderView();
            view.Bind(scene, camera, new ViewSettings(), TextureViewHandle.Invalid,
                TextureFormat.BGRA8Unorm, 64, 64);
            view.BuildDrawList(scratch, cull);
            List<DrawItem> expected = [];
            DrawListByItem(scene, camera, cull, expected);
            Assert.True(!cull || (expected.Count < 500), "the frustum culls some of them");
            Assert.Equal(expected.Count, view.DrawList.Length);
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.Same(expected[i].Data, view.DrawList[i].Data);
                Assert.Equal(expected[i].Key, view.DrawList[i].Key);
            }
        }

        static float Unit(ref Diligent.Core.Random r) =>
            ((r.NextU32() % 2001) / 1000.0f) - 1.0f;
    }

    [Fact]
    public void TheSnapshotsIndexHoldsBoundsSortInputsAndKindListsAndIsBuiltAgainAfterTheItemsChange()
    {
        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData plain = scene.Add<MeshRenderData>();
        plain.WorldCenter = new Float3(1, 2, 3);
        plain.WorldRadius = 4.0f;
        plain.Category = RenderCategories.Masked;
        plain.SortBatchKey = 9;

        Float4x4[] palette = [Float4x4.Identity(), Float4x4.Identity()];
        MeshRenderData skinned = scene.Add<MeshRenderData>();
        skinned.BoneMatrices = palette;

        MultiMeshRenderData set = scene.Add<MultiMeshRenderData>();

        // Its producer marks it.
        set.MultiMesh = true;

        // A palette does not make an instanced set a skinned mesh.
        set.BoneMatrices = palette;

        Assert.Equal(3, scene.ItemBounds.Length);
        Assert.True((scene.ItemBounds[0].X == 1.0f) && (scene.ItemBounds[0].W == 4.0f));
        Assert.Equal(RenderCategories.Masked, scene.ItemSortInputs[0].Category);
        Assert.Equal(9u, scene.ItemSortInputs[0].BatchKey);
        Assert.True((scene.SkinnedMeshItems.Length == 1) && (scene.SkinnedMeshItems[0] == 1));
        Assert.True((scene.MultiMeshItems.Length == 1) && (scene.MultiMeshItems[0] == 2),
            "an instanced set is not a skinned mesh, palette or not");

        // A new item: the index is built again on the next ask.
        _ = scene.Add<MeshRenderData>();
        Assert.Equal(4, scene.ItemBounds.Length);
        scene.Reset();
        Assert.True(scene.ItemBounds.IsEmpty);
        Assert.True(scene.SkinnedMeshItems.IsEmpty);
    }

    /// The frame gates the cull by BOTH its own switch, on by default, and the view's
    /// setting, which a "draw everything" override clears for an A/B.
    [Fact]
    public void TheFrameGatesCullingByItsSwitchAndTheViewsSetting()
    {
        using NullDevice device = new NullDevice();

        using ExtractedScene scene = new ExtractedScene();
        _ = AddMeshAt(scene, 10.0f, RenderCategories.Opaque);
        MeshRenderData behind = scene.Add<MeshRenderData>();
        behind.WorldCenter = new Float3(0, 0, 500);
        behind.WorldRadius = 1.0f;

        // AddView only builds the draw list.
        RendererRegistry registry = new RendererRegistry();
        using RenderFrame frame = new RenderFrame(device, registry, 2);

        // On by default, for every host.
        Assert.True(frame.ViewCulling);

        RenderView culled = frame.AddView(scene, LookingForward(), new ViewSettings(),
            TextureViewHandle.Invalid, TextureFormat.BGRA8Unorm, 800, 600);
        Assert.Equal(1, culled.DrawList.Length);
        Assert.Equal(1u, culled.CulledCount);

        // The view opting out draws everything even with the frame's switch on.
        ViewSettings optOut = new ViewSettings
        {
            FrustumCull = false,
        };

        RenderView all = frame.AddView(scene, LookingForward(), optOut,
            TextureViewHandle.Invalid, TextureFormat.BGRA8Unorm, 800, 600);
        Assert.Equal(2, all.DrawList.Length);
        Assert.Equal(0u, all.CulledCount);

        // And the frame's switch off overrides a view that would have culled.
        frame.SetViewCulling(false);
        RenderView none = frame.AddView(scene, LookingForward(), new ViewSettings(),
            TextureViewHandle.Invalid, TextureFormat.BGRA8Unorm, 800, 600);
        Assert.Equal(2, none.DrawList.Length);
        Assert.Equal(0u, none.CulledCount);
    }
}
