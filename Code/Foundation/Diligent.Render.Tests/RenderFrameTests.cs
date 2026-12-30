using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RHI;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// The frame driver over a NULL DEVICE: extraction, the sort, the mesh upload, the pipeline
/// build, and the graph's declaration and execution, end to end.
///
/// These are what the data layer tests cannot reach. A null device answers every call
/// truthfully about SHAPE, which is what the dispatch path is made of, so the whole chain
/// runs without a GPU.
///
/// It joins the shared collection: one case brackets the process wide job system.
[Collection(SharedGlobals.Name)]
public sealed class RenderFrameTests
{
    /// The number of bones each skinned caster's palette holds.
    private const int Bones = 64;

    /// How many skinned casters the bone pool case needs to outgrow the initial ring.
    private const int Casters = 40;

    /// The whole path, and then a SECOND frame over the same scene, which must reuse the
    /// cached pipelines and mesh buffers rather than building them again.
    [Fact]
    public void AOneCubeViewDrawsAndTheSecondFrameReusesEverything()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();
        using ExtractedScene scene = MakeCubeScene(cube, material);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        Assert.Equal(1, frame.ViewCount);
        frame.End();

        int afterFirst = fixture.PsoCache!.Size;
        Assert.True(afterFirst >= 1);

        frame.Begin(fixture.Encoder, 1);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        frame.End();

        Assert.Equal(afterFirst, fixture.PsoCache!.Size);
    }

    /// A scene overlay's prepare step runs for each view, before that view's overlay pass:
    /// offscreen layers (the GUI's filters) are recorded there, since passes do not nest.
    [Fact]
    public void EachViewsSceneOverlaysArePreparedBeforeItsOverlayPass()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        RendererRegistry registry = new RendererRegistry();
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);
        RecordingSceneOverlay overlay = new RecordingSceneOverlay();
        frame.SetSceneOverlays([overlay]);

        using ExtractedScene scene = new ExtractedScene();
        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();
        ViewSettings settings = new ViewSettings();
        settings.Post.TaaEnabled = false;

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, settings, fixture.ColorView, TextureFormat.BGRA8Unorm, 256, 256);
        _ = frame.AddView(scene, camera, settings, fixture.ColorView, TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        Assert.Equal(2, overlay.Renders);
        Assert.Equal(2, overlay.Prepared.Count);
        Assert.True(overlay.EveryRenderPrepared);
    }

    /// A camera that blends encoded has its post tonemap pass and its scene overlays drawn
    /// through the target's UNORM twin, the renderers told to write encoded colour. Without a
    /// twin, or without the request, both blend linear; a plain UNORM target stores encoded
    /// values already, so its post tonemap draws write encoded colour through its own view.
    [Theory]
    [InlineData(TextureFormat.BGRA8UnormSrgb, true, true, TextureFormat.BGRA8Unorm, true, true)]
    [InlineData(TextureFormat.BGRA8UnormSrgb, true, false, TextureFormat.BGRA8UnormSrgb, false,
        false)]
    [InlineData(TextureFormat.BGRA8UnormSrgb, false, true, TextureFormat.BGRA8UnormSrgb, false,
        false)]
    [InlineData(TextureFormat.BGRA8Unorm, true, true, TextureFormat.BGRA8Unorm, true, false)]
    public void ACameraThatBlendsEncodedDrawsAfterTheToneMapThroughTheTwinView(
        TextureFormat targetFormat, bool encodedBlending, bool giveTwin,
        TextureFormat expectedFormat, bool expectedEncodedOutput, bool expectedEncodedOverlay)
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        IDevice device = fixture.Device!;
        TextureDesc desc = TextureDesc.RenderTarget(targetFormat, 64, 64, 1, "test.encoded");
        desc.AlternateViewFormat = TextureFormats.SrgbTwin(targetFormat);
        TextureHandle texture = device.CreateTexture(desc).Value;
        TextureViewHandle view = device.CreateTextureView(texture,
            new TextureViewDesc { Format = targetFormat }).Value;
        TextureViewHandle twin = device.CreateTextureView(texture,
            new TextureViewDesc { Format = TextureFormats.SrgbTwin(targetFormat) }).Value;

        PostTonemapCapture capture = new PostTonemapCapture();
        RendererRegistry registry = new RendererRegistry();
        registry.Register(capture);
        RecordingSceneOverlay overlay = new RecordingSceneOverlay();
        using (RenderFrame frame = new RenderFrame(device, registry, 2))
        {
            frame.SetSceneOverlays([overlay]);

            using ExtractedScene scene = new ExtractedScene();
            JunkRenderData panel = scene.Add<JunkRenderData>();
            panel.Category = RenderCategories.WorldUI;
            panel.RendererId = capture.RendererId;
            panel.WorldCenter = new Float3(0.0f, 0.0f, 0.0f);
            panel.WorldRadius = 1.0f;

            ViewSettings settings = new ViewSettings
            {
                EncodedBlending = encodedBlending,
                TargetAlternateView = giveTwin ? twin : TextureViewHandle.Invalid,
            };
            settings.Post.TaaEnabled = false;

            frame.Begin(fixture.Encoder, 0);
            _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(), settings, view,
                targetFormat, 64, 64);
            frame.End();
        }

        Assert.True(capture.Saw);
        Assert.Equal(expectedFormat, capture.ColorFormat);
        Assert.Equal(expectedEncodedOutput, capture.EncodedTarget);
        Assert.Equal(1, overlay.Renders);
        Assert.Equal(expectedEncodedOverlay, overlay.LastView.EncodedTarget);
        Assert.Equal(expectedEncodedOverlay ? TextureFormats.SrgbTwin(targetFormat) : targetFormat,
            overlay.LastView.TargetFormat);

        device.DestroyTextureView(ref twin);
        device.DestroyTextureView(ref view);
        device.DestroyTexture(ref texture);
    }

    /// Notes what the post tonemap pass told it about the target it draws into.
    private sealed class PostTonemapCapture : Renderer
    {
        private static readonly ushort[] Categories = [RenderCategories.WorldUI];

        public bool Saw { get; private set; }
        public TextureFormat ColorFormat { get; private set; }
        public bool EncodedTarget { get; private set; }

        public override ReadOnlySpan<ushort> SupportedCategories => Categories;

        public override void Resolve(RenderRecordContext context, ReadOnlySpan<DrawItem> items,
            List<ResolvedDraw> outDraws)
        {
            Saw = true;
            ColorFormat = context.ColorFormat;
            EncodedTarget = context.EncodedTarget;
        }
    }

    /// Notes each view its prepare step had, and whether every view its pass drew had been
    /// prepared first.
    private sealed class RecordingSceneOverlay : ISceneOverlay
    {
        public List<uint> Prepared { get; } = [];
        public int Renders { get; private set; }
        public bool EveryRenderPrepared { get; private set; } = true;

        public void PrepareOverlay(ICommandEncoder encoder, SceneOverlayView view) =>
            Prepared.Add(view.ViewportWidth);

        public SceneOverlayView LastView { get; private set; }

        public void Render(IRenderPassEncoder encoder, SceneOverlayView view)
        {
            LastView = view;
            Renders++;
            EveryRenderPrepared = EveryRenderPrepared && Prepared.Contains(view.ViewportWidth);
        }
    }

    /// Eight cubes sharing a mesh and a material collapse into ONE instanced draw, so the
    /// pipeline count does not grow with the crowd.
    [Fact]
    public void ARunSharingAMeshAndMaterialBatches()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();

        using ExtractedScene scene = new ExtractedScene();
        for (int n = 0; n < 8; n++)
        {
            MeshRenderData data = scene.Add<MeshRenderData>();
            data.World = Float4x4.Identity();
            data.WorldCenter = new Float3(n, 0, 0);
            data.WorldRadius = 1.0f;
            data.Color = new Color(n / 8.0f, 0.5f, 0.5f, 1.0f);
            data.Mesh = cube;
            data.Material = material;
            data.Category = RenderCategories.Opaque;
        }

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(20.0f),
            new ViewSettings(), fixture.ColorView, TextureFormat.BGRA8Unorm, 256, 256);
        frame.End();

        // The instanced permutation is ONE pipeline for all eight.
        Assert.True(fixture.PsoCache!.Size >= 1);
    }

    /// A view with nothing in it still declares its passes and clears; it must not fault, and
    /// it must build no pipeline at all, there being no material to build one from.
    [Fact]
    public void AnEmptyViewStillComposesAndBuildsNothing()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        using ExtractedScene scene = new ExtractedScene();

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, new ViewCamera(), new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 64, 64);
        frame.End();

        Assert.Equal(0, fixture.PsoCache!.Size);
    }

    /// Past the threshold the emission FANS OUT across the job system, into one bundle per
    /// chunk from that chunk's own pool. Two frames, so the per frame pool reset is exercised
    /// as well: a worker's bundle has to outlive the submission that executes it.
    [Fact]
    public void ManyDistinctDrawsFanOutAcrossTheJobSystem()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        GlobalJobSystem.Init(4);
        try
        {
            using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!,
                fixture.Shaders!, fixture.PsoCache!, fixture.Materials!, 2);
            Assert.True(meshRenderer.Initialize().IsOk);

            RendererRegistry registry = new RendererRegistry();
            registry.Register(meshRenderer);
            using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

            StaticMesh cube = Primitives.Cube(1.0f);

            // Three hundred DISTINCT materials over one mesh, so nothing batches and every
            // draw resolves on its own, which is what puts the count over the threshold.
            using ExtractedScene scene = new ExtractedScene();
            for (int n = 0; n < 300; n++)
            {
                Material material = MakeLitMaterial();

                MeshRenderData data = scene.Add<MeshRenderData>();
                data.World = Float4x4.Identity();
                data.WorldCenter = new Float3(n, 0, 0);
                data.WorldRadius = 1.0f;
                data.Mesh = cube;
                data.Material = material;
                data.Category = RenderCategories.Opaque;
            }

            ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin(20.0f);
            for (uint f = 0; f < 2; f++)
            {
                frame.Begin(fixture.Encoder, f);
                _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
                    TextureFormat.BGRA8Unorm, 256, 256);

                // It must neither fault nor deadlock.
                frame.End();
            }

            Assert.True(fixture.PsoCache!.Size >= 1);
        }
        finally
        {
            GlobalJobSystem.Shutdown();
        }
    }

    /// An UNLIT material takes a different shader entirely, so this is what catches the
    /// forward path being the only one that compiles.
    [Fact]
    public void AnUnlitMaterialBuildsItsOwnPipeline()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreateUnlit("unlit");
        using ExtractedScene scene = MakeCubeScene(cube, material);

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(), new ViewSettings(),
            fixture.ColorView, TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        Assert.True(fixture.PsoCache!.Size >= 1);
    }

    /// The graph's resource inventory lists what a frame declared, which is what a debug view
    /// picker reads. The names repeat per view, so the inventory is DEDUPLICATED.
    [Fact]
    public void TheGraphInventoryListsWhatAFrameDeclared()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();
        using ExtractedScene scene = MakeCubeScene(cube, material);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();
        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        List<DebugResourceInfo> inventory = [];
        frame.CollectDebugResources(inventory);

        Assert.NotEmpty(inventory);

        bool sawDepth = false;
        foreach (DebugResourceInfo row in inventory)
        {
            Assert.True(row.Width > 0);
            Assert.True(row.Height > 0);
            if (row.Name == "forward.depth")
            {
                sawDepth = true;
            }
        }

        Assert.True(sawDepth);

        // TWO views declared their own depth under the same name, and it is listed ONCE.
        int depthRows = 0;
        foreach (DebugResourceInfo row in inventory)
        {
            if (row.Name == "forward.depth")
            {
                depthRows++;
            }
        }

        Assert.Equal(1, depthRows);
    }

    /// The bone pool starts SMALL and grows the frame that needs more.
    ///
    /// It used to reserve its 1M slot cap up front: 128 MB of staging plus a 128 MB device
    /// mirror, in a pool that is empty in any scene without skinning. Growth happens before
    /// the frame's block is allocated, so the frame that grows still skins everything.
    [Fact]
    public void TheBonePoolStartsSmallAndGrowsTheFrameThatNeedsMore()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        SkinnedMesh skinned = MakeSkinnedTriangle();
        Material material = MakeLitMaterial();

        // Casters dedupe by their bone palette's IDENTITY, so each needs its own.
        // Forty of sixty four bones, current and previous slab, is 5120: over the initial 4096.
        Float4x4[][] palettes = new Float4x4[Casters][];

        using ExtractedScene scene = new ExtractedScene();
        List<MeshRenderData> items = [];
        for (int c = 0; c < Casters; c++)
        {
            palettes[c] = new Float4x4[Bones];
            for (int b = 0; b < Bones; b++)
            {
                palettes[c][b] = Float4x4.Identity();
            }

            MeshRenderData data = scene.Add<MeshRenderData>();
            data.World = Float4x4.Identity();
            data.Mesh = skinned;
            data.Material = material;
            data.Category = RenderCategories.Opaque;
            data.WorldRadius = 1.0f;
            data.BoneMatrices = palettes[c];
            items.Add(data);
        }

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();

        // Nothing is reserved before the first frame: PrepareFrame is what sizes the rings.
        Assert.Equal(0u, meshRenderer.BonePoolSlotsPerFrame);

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        frame.End();

        // Grew to the next power of two.
        Assert.Equal(8192u, meshRenderer.BonePoolSlotsPerFrame);

        frame.Begin(fixture.Encoder, 1);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        frame.End();

        // And the next frame keeps it.
        Assert.Equal(8192u, meshRenderer.BonePoolSlotsPerFrame);

        // A scene that FITS never grows it.
        using MeshRenderer small = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(small.Initialize().IsOk);

        RendererRegistry smallRegistry = new RendererRegistry();
        smallRegistry.Register(small);
        using RenderFrame smallFrame = new RenderFrame(fixture.Device!, smallRegistry, 2);

        using ExtractedScene one = new ExtractedScene();
        MeshRenderData data0 = one.Add<MeshRenderData>();
        data0.World = Float4x4.Identity();
        data0.Mesh = skinned;
        data0.Material = material;
        data0.Category = RenderCategories.Opaque;
        data0.WorldRadius = 1.0f;
        data0.BoneMatrices = palettes[0];

        smallFrame.Begin(fixture.Encoder, 0);
        _ = smallFrame.AddView(one, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        smallFrame.End();

        // A scene that fits left it alone.
        Assert.Equal(MeshRenderer.InitialBonePoolSlots, small.BonePoolSlotsPerFrame);

        // Two scenes in one frame (editor pages side by side): both skinned, not only the last
        // drawn. Uploaded one scene at a time, each upload lost the one before it, and every
        // page but the last drew its creatures in their bind pose.
        //
        // A skeleton of its own, in neither of the scenes above.
        Float4x4[] otherPalette = new Float4x4[Bones];
        for (int b = 0; b < Bones; b++)
        {
            otherPalette[b] = Float4x4.Identity();
        }

        using ExtractedScene other = new ExtractedScene();
        MeshRenderData otherData = other.Add<MeshRenderData>();
        otherData.World = Float4x4.Identity();
        otherData.Mesh = skinned;
        otherData.Material = material;
        otherData.Category = RenderCategories.Opaque;
        otherData.WorldRadius = 1.0f;
        otherData.BoneMatrices = otherPalette;
        smallFrame.Begin(fixture.Encoder, 1);
        _ = smallFrame.AddView(one, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        _ = smallFrame.AddView(other, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        smallFrame.End();
        Assert.True(small.IsSkinUploaded(palettes[0]));
        Assert.True(small.IsSkinUploaded(otherPalette));

        // Each item carries its slot from the upload, which the passes read in place of the
        // map: its own palette's, the previous palette right after the current one.
        Assert.True(data0.BoneSlotted);
        Assert.True(otherData.BoneSlotted);
        Assert.NotEqual(data0.BoneBase, otherData.BoneBase);
        Assert.Equal(data0.BoneBase + Bones, data0.PrevBoneBase);
        Assert.Equal(otherData.BoneBase + Bones, otherData.PrevBoneBase);

        // And when the second scene is the one that makes the pool grow, the first is not lost
        // with the old pool: the pool is sized for both before either is written.
        using MeshRenderer grower = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(grower.Initialize().IsOk);
        RendererRegistry growerRegistry = new RendererRegistry();
        growerRegistry.Register(grower);
        using RenderFrame growerFrame = new RenderFrame(fixture.Device!, growerRegistry, 2);
        growerFrame.Begin(fixture.Encoder, 0);
        _ = growerFrame.AddView(other, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);

        // Forty casters.
        _ = growerFrame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        growerFrame.End();
        Assert.Equal(8192u, grower.BonePoolSlotsPerFrame);

        // The first scene's, drawn before the growth.
        Assert.True(grower.IsSkinUploaded(otherPalette));
        for (int c = 0; c < Casters; c++)
        {
            Assert.True(grower.IsSkinUploaded(palettes[c]));
        }
    }

    /// The caster list asks the DATA what it is, never the renderer id.
    ///
    /// With an external renderer registered FIRST it holds id nought, which is the terrain
    /// probe's shape and any embedding that adds its own renderer before the built in one. The
    /// old id gate then narrowed junk data to mesh data: it counted the two junk items as
    /// animated casters and missed the real skinned one.
    [Fact]
    public void TheCasterListAsksTheDataWhatItIsNotTheRendererId()
    {
        // The stamp: the base is Generic, mesh data and everything derived from it is Mesh.
        RenderData generic = new RenderData();
        MeshRenderData mesh = new MeshRenderData();
        MultiMeshRenderData multi = new MultiMeshRenderData();
        JunkRenderData junkStamp = new JunkRenderData();
        Assert.Equal(RenderDataKind.Generic, generic.Kind);
        Assert.Equal(RenderDataKind.Mesh, mesh.Kind);

        // A subclass inherits the stamp; an external renderer's data is Generic.
        Assert.Equal(RenderDataKind.Mesh, multi.Kind);
        Assert.Equal(RenderDataKind.Generic, junkStamp.Kind);

        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);

        // The EXTERNAL one registers first, so it holds nought and the mesh renderer does not.
        InertOpaqueRenderer external = new InertOpaqueRenderer();
        RendererRegistry registry = new RendererRegistry();
        registry.Register(external);
        registry.Register(meshRenderer);
        Assert.Equal(0, external.RendererId);
        Assert.Equal(1, meshRenderer.RendererId);

        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);

        SkinnedMesh skinned = MakeSkinnedTriangle();
        Material material = MakeLitMaterial();
        Float4x4[] palette = new Float4x4[8];
        for (int b = 0; b < 8; b++)
        {
            palette[b] = Float4x4.Identity();
        }

        // Two junk casters from the external renderer, and one skinned mesh caster.
        using ExtractedScene scene = new ExtractedScene();
        for (int i = 0; i < 2; i++)
        {
            JunkRenderData junk = scene.Add<JunkRenderData>();
            junk.Category = RenderCategories.Opaque;
            junk.RendererId = external.RendererId;
            junk.WorldCenter = new Float3(i, 0.0f, 0.0f);
            junk.WorldRadius = 1.0f;
        }

        MeshRenderData data = scene.Add<MeshRenderData>();
        data.World = Float4x4.Identity();
        data.Mesh = skinned;
        data.Material = material;
        data.Category = RenderCategories.Opaque;
        data.RendererId = meshRenderer.RendererId;
        data.BoneMatrices = palette;
        data.WorldRadius = 1.0f;

        DirectionalShadow shadow = new DirectionalShadow
        {
            Direction = Normalized(new Float3(0.3f, -1.0f, 0.2f)),
            Valid = true,
        };

        scene.SetDirectionalShadow(shadow);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();
        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        // All three are casters, on the base fields alone; exactly the skinned MESH is
        // animated.
        Assert.Equal(3, frame.ShadowCasterCount(scene));
        Assert.Equal(1, frame.MovingShadowCasterCount(scene));
    }

    /// A caster that moves, appears or goes counts as moving while the scene has cached
    /// shadows, so the cached tiles it touches redraw where it is and where it was: a door
    /// swinging by a torch drops its shut shadow. Only skinned casters counted before.
    [Fact]
    public void ACasterThatMovesAppearsOrGoesCountsAsMovingForCachedShadows()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        InertOpaqueRenderer external = new InertOpaqueRenderer();
        RendererRegistry registry = new RendererRegistry();
        registry.Register(external);
        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);

        // A door and a wall (plain casters, no bones) by a torch whose shadow is cached.
        using ExtractedScene scene = new ExtractedScene();
        JunkRenderData door = scene.Add<JunkRenderData>();
        JunkRenderData wall = scene.Add<JunkRenderData>();
        ulong id = 7;
        foreach (RenderData data in (RenderData[])[door, wall])
        {
            data.Category = RenderCategories.Opaque;
            data.RendererId = external.RendererId;
            data.WorldRadius = 1.0f;
            data.EntityId = id++;
        }

        wall.WorldCenter = new Float3(3.0f, 1.5f, 0.0f);
        LocalShadowCaster torch = new LocalShadowCaster
        {
            Type = 1,
            PositionWS = new Float3(1.0f, 1.5f, 1.0f),
            Range = 6.0f,
            IsStatic = true,
        };

        scene.AddLocalShadowCaster(torch);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();

        // Both new to the cache, then still.
        Assert.Equal(2, Render());
        Assert.Equal(0, Render());

        // The door swings, then stops.
        door.WorldCenter = new Float3(0.5f, 1.0f, 0.5f);
        Assert.Equal(1, Render());
        Assert.Equal(0, Render());

        // Gone from the casters.
        door.CastShadows = false;
        Assert.Equal(1, Render());
        Assert.Equal(0, Render());

        int Render()
        {
            frame.Begin(fixture.Encoder, 0);
            _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
                TextureFormat.BGRA8Unorm, 128, 128);
            frame.End();
            return frame.MovingShadowCasterCount(scene);
        }
    }

    /// A posed caster drawn from a mesh scene redraws the cached shadow tiles under it every
    /// frame. A character animating in place keeps its sphere, so the mesh scene reports no
    /// change of it; its pose still changes, so the cached (static) tiles it touches are drawn
    /// again each frame, as for every skinned caster among the items.
    [Fact]
    public void APosedCasterInAMeshSceneRedrawsTheCachedShadowTilesUnderItEveryFrame()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);

        SkinnedMesh skinned = MakeSkinnedTriangle();
        skinned.Bounds = AABB.FromCenterExtents(new Float3(1.0f, 0.0f, 0.0f),
            new Float3(1.0f, 0.5f, 0.5f));
        Material material = MakeLitMaterial();
        Material?[] slots = [material];
        Float4x4[] palette = new Float4x4[8];
        for (int b = 0; b < 8; b++)
        {
            palette[b] = Float4x4.Identity();
        }

        MeshScene meshes = new MeshScene();
        try
        {
            MeshObjectDescription description = new MeshObjectDescription
            {
                Mesh = skinned,
                Materials = slots,
                Skinned = true,
            };

            MeshObjectHandle walker = meshes.Add(description, Float4x4.Identity(),
                skinned.Bounds);
            meshes.SetPose(walker, new MeshPose(palette, palette, 8));

            using ExtractedScene scene = new ExtractedScene();
            LocalShadowCaster spot = new LocalShadowCaster
            {
                Type = 2,
                PositionWS = new Float3(1.0f, 4.0f, 0.0f),
                DirectionWS = new Float3(0.0f, -1.0f, 0.0f),

                // Its tile is cached: only moving casters draw it again.
                IsStatic = true,
            };

            scene.AddLocalShadowCaster(spot);

            ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();
            for (uint f = 0; f < 3; f++)
            {
                // Last frame's changes are done with: the walker has not moved.
                meshes.BeginFrame();
                frame.Begin(fixture.Encoder, f % 2);
                RenderView view = frame.AddView(scene, camera, new ViewSettings(),
                    fixture.ColorView, TextureFormat.BGRA8Unorm, 128, 128);
                Assert.NotNull(view);
                view.SetMeshScene(meshes);
                frame.End();
            }

            // The posed caster moves every frame.
            Assert.Equal(1, frame.MovingShadowCasterCount(scene));
        }
        finally
        {
            // The renderer keeps the scene's buffer by the scene: let go of it before the
            // scene goes.
            meshRenderer.ForgetMeshScene(meshes);
        }
    }

    /// The shadow passes draw the scene's caster list, which the camera does not cull, so the
    /// rings must be sized for the casters and not only the view's draws. Each view draws its
    /// own cascades from its scene's casters: two views of one scene with three casters is six.
    [Fact]
    public void TheRenderersAreToldEveryViewsShadowCasters()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        CapturingRenderer capture = new CapturingRenderer();
        RendererRegistry registry = new RendererRegistry();
        registry.Register(capture);
        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);

        using ExtractedScene scene = new ExtractedScene();
        for (int i = 0; i < 3; i++)
        {
            JunkRenderData junk = scene.Add<JunkRenderData>();
            junk.Category = RenderCategories.Opaque;
            junk.RendererId = capture.RendererId;
            junk.WorldCenter = new Float3(i * 4.0f, 0.0f, 0.0f);
            junk.WorldRadius = 1.0f;
        }

        DirectionalShadow shadow = new DirectionalShadow
        {
            Direction = Normalized(new Float3(0.3f, -1.0f, 0.2f)),
            Valid = true,
        };

        scene.SetDirectionalShadow(shadow);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();
        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        Assert.Equal(3, frame.ShadowCasterCount(scene));
        Assert.Equal(6u, capture.ShadowCasterDraws);
    }

    /// The rings hold the larger of the views' draws and the casters, in every pass.
    [Fact]
    public void TheInstanceRingsHoldTheLargerOfDrawsAndCasters()
    {
        // 150 draws in view, 330 casters, 4 cascades and 2 local tiles, a probe face and a
        // pick.
        Assert.Equal(330u * (2 + 6 + 2), MeshRenderer.InstanceSlotsPerFrame(150, 330, 6, 2));
        Assert.Equal(400u * (2 + 4), MeshRenderer.InstanceSlotsPerFrame(400, 10, 4, 0));
        Assert.Equal(0u, MeshRenderer.InstanceSlotsPerFrame(0, 0, 4, 0));
    }

    /// A view's between frame state follows its history key, not its place in the frame's
    /// list: a render texture drawn on alternate frames before the main view moved the main
    /// view between places 0 and 1 every frame, so it read the other view's camera and TAA
    /// history.
    [Fact]
    public void AViewKeepsItsHistorySlotByItsKeyWhereverItFallsInTheFrame()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        RendererRegistry registry = new RendererRegistry();
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        frame.Begin(fixture.Encoder, 0);

        // The main view, alone.
        uint main = frame.HistorySlotFor(1001, 0, out bool fresh);
        Assert.True(fresh);
        frame.End();

        frame.Begin(fixture.Encoder, 1);

        // A render texture, drawn first.
        uint side = frame.HistorySlotFor(2002, 0, out fresh);
        Assert.True(fresh);
        Assert.NotEqual(main, side);

        // Now second: the same slot.
        Assert.Equal(main, frame.HistorySlotFor(1001, 1, out fresh));
        Assert.False(fresh);
        frame.End();

        frame.Begin(fixture.Encoder, 0);

        // First again, still the same.
        Assert.Equal(main, frame.HistorySlotFor(1001, 0, out fresh));
        Assert.False(fresh);
        frame.End();

        // Every slot taken: a new key takes the one gone stale longest ago (the side view's),
        // never one in use, and is told it is fresh.
        for (uint f = 0; f <= RenderFrame.HistoryStaleFrames; f++)
        {
            frame.Begin(fixture.Encoder, f % 2);
            _ = frame.HistorySlotFor(1001, 0, out fresh);
            for (ulong k = 0; k < 6; k++)
            {
                _ = frame.HistorySlotFor(5000 + k, (uint)(k + 1), out fresh);
            }

            frame.End();
        }

        frame.Begin(fixture.Encoder, 0);
        _ = frame.HistorySlotFor(1001, 0, out fresh);
        uint newcomer = frame.HistorySlotFor(9009, 1, out fresh);
        Assert.True(fresh);
        Assert.Equal(side, newcomer);
        frame.End();

        // More views in one frame than ever before: each takes a slot of its own, none shared.
        const uint Many = 20;
        frame.Begin(fixture.Encoder, 1);
        uint[] slots = new uint[Many];
        for (uint v = 0; v < Many; v++)
        {
            slots[v] = frame.HistorySlotFor(7000 + v, v, out fresh);
            Assert.True(fresh);
        }

        frame.End();
        for (uint a = 0; a < Many; a++)
        {
            for (uint b = a + 1; b < Many; b++)
            {
                Assert.NotEqual(slots[a], slots[b]);
            }
        }

        frame.Begin(fixture.Encoder, 0);
        for (uint v = 0; v < Many; v++)
        {
            Assert.Equal(slots[v], frame.HistorySlotFor(7000 + v, v, out fresh));
            Assert.False(fresh);
        }

        frame.End();
    }

    /// A cut: the same view drawn from another camera keeps its slot, but what the slot holds
    /// is the last shot, so the view starts fresh; the next frame from the new camera carries
    /// on.
    [Fact]
    public void AViewDrawnFromAnotherCameraStartsItsHistoryFresh()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        RendererRegistry registry = new RendererRegistry();
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        frame.Begin(fixture.Encoder, 0);
        uint slot = frame.HistorySlotFor(1001, 0, out bool fresh, 11);
        Assert.True(fresh);
        frame.End();

        frame.Begin(fixture.Encoder, 1);

        // The same camera: carries on.
        Assert.Equal(slot, frame.HistorySlotFor(1001, 0, out fresh, 11));
        Assert.False(fresh);
        frame.End();

        frame.Begin(fixture.Encoder, 0);

        // Another camera: a cut.
        Assert.Equal(slot, frame.HistorySlotFor(1001, 0, out fresh, 22));
        Assert.True(fresh);
        frame.End();

        frame.Begin(fixture.Encoder, 1);

        // The new camera carries on.
        Assert.Equal(slot, frame.HistorySlotFor(1001, 0, out fresh, 22));
        Assert.False(fresh);
        frame.End();

        frame.Begin(fixture.Encoder, 0);

        // The host's own camera: a cut too.
        Assert.Equal(slot, frame.HistorySlotFor(1001, 0, out fresh, 0));
        Assert.True(fresh);
        frame.End();
    }

    /// Instances whose per slot materials differ beyond the first draw in runs of their own: an
    /// instanced run extended while the mesh and slot 0's material matched, and drew every
    /// instance with its head's slot materials.
    [Fact]
    public void InstancesWhoseSlotMaterialsDifferBeyondTheFirstDrawApart()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material body = MakeLitMaterial();
        Material red = MakeLitMaterial();
        Material blue = MakeLitMaterial();
        Material?[] redSlots = [body, red];
        Material?[] blueSlots = [body, blue];

        ulong alike = DrawsOf(false, 0);
        ulong mixed = DrawsOf(true, 1);

        // Drawn at all, and the blue slotted cubes draw in a run of their own.
        Assert.True(alike > 0);
        Assert.True(mixed > alike);

        // Draw calls of a frame of eight cubes: one mesh, slot 0 shared, slot 1 red or blue
        // per cube.
        ulong DrawsOf(bool mix, uint frameIndex)
        {
            using ExtractedScene scene = new ExtractedScene();
            for (int n = 0; n < 8; n++)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.World = Float4x4.Translation(new Float3(n - 4.0f, 0, 0));
                data.WorldCenter = new Float3(n - 4.0f, 0, 0);
                data.WorldRadius = 1.0f;
                data.Mesh = cube;
                data.Material = body;
                data.SubmeshMaterials = (mix && ((n % 2) == 1)) ? blueSlots : redSlots;
                data.SortBatchKey = SortKeys.BatchKey(data.Mesh, data.Material,
                    data.SubmeshMaterials);
                data.Category = RenderCategories.Opaque;
            }

            ulong before = fixture.Device!.Counters().Draws;
            frame.Begin(fixture.Encoder, frameIndex);
            _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(20.0f),
                new ViewSettings(), fixture.ColorView, TextureFormat.BGRA8Unorm, 256, 256);
            frame.End();
            return fixture.Device!.Counters().Draws - before;
        }
    }

    /// Skinned and unskinned instances of one mesh draw in runs of their own: a run took its
    /// skinning from its head, so a still instance in a skinned run drew skinned at bone base
    /// 0, and a skinned one in a still run drew unposed.
    [Fact]
    public void SkinnedAndStillInstancesOfOneMeshDrawInRunsOfTheirOwn()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();
        Float4x4[] pose = [Float4x4.Identity()];

        ulong alike = DrawsOf(false, 0);
        ulong mixed = DrawsOf(true, 1);

        // Drawn at all, and the posed half draws in a run of its own.
        Assert.True(alike > 0);
        Assert.True(mixed > alike);

        ulong DrawsOf(bool mix, uint frameIndex)
        {
            using ExtractedScene scene = new ExtractedScene();
            for (int n = 0; n < 8; n++)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.World = Float4x4.Translation(new Float3(n - 4.0f, 0, 0));
                data.WorldCenter = new Float3(n - 4.0f, 0, 0);
                data.WorldRadius = 1.0f;
                data.Mesh = cube;
                data.Material = material;
                bool skinned = mix && (n >= 4);
                data.BoneMatrices = skinned ? pose : default;
                data.SortBatchKey = SortKeys.BatchKey(data.Mesh, data.Material)
                    ^ (skinned ? 1u : 0u);
                data.Category = RenderCategories.Opaque;
            }

            ulong before = fixture.Device!.Counters().Draws;
            frame.Begin(fixture.Encoder, frameIndex);
            _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(20.0f),
                new ViewSettings(), fixture.ColorView, TextureFormat.BGRA8Unorm, 256, 256);
            frame.End();
            return fixture.Device!.Counters().Draws - before;
        }
    }

    /// Every depth like pass takes the material's cull mode: shadow casters and the camera
    /// prepass always culled back faces, so a double sided card cast no shadow seen from behind
    /// and a front culled material cast from the wrong side.
    [Fact]
    public void DepthPassesCullAsTheMaterialDoes()
    {
        RenderRecordContext context = new RenderRecordContext();
        Material card = new MaterialBuilder("card").Shader("forward")
            .VertexLayout(VertexLayoutType.Mesh).DoubleSided().Build();
        Material inside = new MaterialBuilder("inside").Shader("forward")
            .VertexLayout(VertexLayoutType.Mesh).Cull(CullModeConfig.Front).Build();
        Material solid = MakeLitMaterial();
        foreach (bool pick in (bool[])[false, true])
        {
            // Both faces.
            Assert.Equal(CullModeConfig.None,
                MeshRenderer.DepthLikeFor(context, card, pick).Config.CullMode);
            Assert.Equal(CullModeConfig.Front,
                MeshRenderer.DepthLikeFor(context, inside, pick).Config.CullMode);
            Assert.Equal(CullModeConfig.Back,
                MeshRenderer.DepthLikeFor(context, solid, pick).Config.CullMode);
        }

        // Through a frame: the card's prepass is a pipeline of its own, not the solid one's.
        using RenderFrameFixture fixture = new RenderFrameFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);
        StaticMesh cube = Primitives.Cube(1.0f);

        int solidOnly = Render(false, 0);
        int withCard = Render(true, 1);

        // The card's forward pipeline and its prepass one: the prepass was the solid one's
        // (culled back) before, so the card added only one.
        Assert.True(withCard >= solidOnly + 2);

        int Render(bool withTheCard, uint frameIndex)
        {
            using ExtractedScene scene = new ExtractedScene();
            for (int n = 0; n < (withTheCard ? 2 : 1); n++)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.World = Float4x4.Translation(new Float3(n * 2.0f, 0, 0));
                data.WorldCenter = new Float3(n * 2.0f, 0, 0);
                data.WorldRadius = 1.0f;
                data.Mesh = cube;
                data.Material = (n == 0) ? solid : card;
                data.SortBatchKey = SortKeys.BatchKey(data.Mesh, data.Material);
                data.Category = RenderCategories.Opaque;
            }

            frame.Begin(fixture.Encoder, frameIndex);
            _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(20.0f),
                new ViewSettings(), fixture.ColorView, TextureFormat.BGRA8Unorm, 256, 256);
            frame.End();
            return fixture.PsoCache!.Size;
        }
    }

    /// One cube, one material, opaque.
    private static ExtractedScene MakeCubeScene(StaticMesh mesh, Material material)
    {
        ExtractedScene scene = new ExtractedScene();
        MeshRenderData data = scene.Add<MeshRenderData>();
        data.World = Float4x4.Identity();
        data.Mesh = mesh;
        data.Material = material;
        data.Category = RenderCategories.Opaque;
        data.WorldRadius = 1.0f;
        return scene;
    }

    private static Material MakeLitMaterial() =>
        new MaterialBuilder("lit").Shader("forward").VertexLayout(VertexLayoutType.Mesh)
            .Build();

    /// A skinned triangle: one joint per vertex, which is all the pool cares about.
    private static SkinnedMesh MakeSkinnedTriangle()
    {
        SkinnedMesh mesh = new SkinnedMesh();
        for (uint i = 0; i < 3; i++)
        {
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(i, 0.0f, 0.0f),
                new Float3(0.0f, 1.0f, 0.0f), new Float2(0.0f, 0.0f), 0xFFFFFFFF,
                new Float3(1.0f, 0.0f, 0.0f)));

            VertexSkinning skin = VertexSkinning.Create();
            skin.Joints[0] = (ushort)i;
            skin.Joints[1] = 0;
            skin.Joints[2] = 0;
            skin.Joints[3] = 0;
            skin.Weights = new Float4(1.0f, 0.0f, 0.0f, 0.0f);
            mesh.Skinning.Add(skin);
        }

        mesh.Indices.Resize(3);
        mesh.Indices.AddTriangle(0, 1, 2);
        return mesh;
    }
}
