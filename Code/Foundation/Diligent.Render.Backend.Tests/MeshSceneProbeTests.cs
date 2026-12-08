using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The mesh scene's batch path against the item path, on real devices: a few cubes of three
/// meshes and five materials on a ground, one behind the camera, two half faded, two split by
/// category (a blended half and an opaque one, an opaque half and a masked one), two with a
/// colour of their own, two of one skinned mesh in poses of their own, under a sun that casts
/// their shadows, drawn once from the view's items and once from a retained mesh scene holding
/// the same meshes (only the items it does not draw, the blended halves, made beside it, as
/// extraction makes them with a mesh scene). The two images are the same, shadows and all; the
/// picks over a grid of pixels name the same entities; and an empty mesh scene draws none of
/// those meshes and picks none of them, so the items really were left out. A second scene, the
/// same cubes moved, draws in the same frames into a target of its own from a mesh scene of its
/// own, and matches its items too.
public sealed class MeshSceneProbeTests
{
    private const uint Size = 128;

    /// Picks over a grid of this many pixels a side.
    private const uint PickGrid = 8;

    private const int CubeCount = 15;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AViewDrawnFromAMeshScenesBatchesMatchesTheViewDrawnFromItsItems(
        ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        ProbeImage? items = Render(fixture, DrawPath.Items, true);
        ProbeImage? batched = Render(fixture, DrawPath.Batched, true);
        ProbeImage? empty = Render(fixture, DrawPath.Empty, true);
        ProbeImage? unshadowed = Render(fixture, DrawPath.Items, false);
        Assert.True(items != null, $"{kind}: the items frame rendered");
        Assert.True(batched != null, $"{kind}: the batched frame rendered");
        Assert.True(empty != null, $"{kind}: the empty scene frame rendered");
        Assert.True(unshadowed != null, $"{kind}: the unshadowed frame rendered");

        string report = $"{kind}: lit items {items!.Lit}, batched {batched!.Lit}, "
            + $"empty {empty!.Lit}";

        // The cubes are on screen.
        Assert.True(items.Lit > Size * Size / 20, report);

        // The cubes' shadows show on the ground.
        int shadowed = Differing(items, unshadowed!);
        Assert.True(shadowed > 100,
            $"{report}, {shadowed} channels differ from the unshadowed frame");

        // Every pick answered, the same entity under each pixel either way, and some cubes hit.
        Assert.True(items.PicksAnswered == PickGrid * PickGrid,
            $"{report}, {items.PicksAnswered} item picks answered");
        Assert.True(batched.PicksAnswered == PickGrid * PickGrid,
            $"{report}, {batched.PicksAnswered} batched picks answered");

        int hits = 0;
        for (uint p = 0; p < PickGrid * PickGrid; p++)
        {
            Assert.True(batched.PickIndex[p] == items.PickIndex[p],
                $"{report}, pick {p}: batched index {batched.PickIndex[p]}, items "
                + $"{items.PickIndex[p]}");
            Assert.True(batched.PickGeneration[p] == items.PickGeneration[p],
                $"{report}, pick {p}: batched generation {batched.PickGeneration[p]}, items "
                + $"{items.PickGeneration[p]}");
            if (items.PickIndex[p] != 0)
            {
                hits++;
            }
        }

        Assert.True(hits > 10, $"{report}, {hits} picks hit");

        // The same image, pixel for pixel within a step of rounding, shadows included.
        int differing = Differing(items, batched);
        Assert.True(differing == 0, $"{report}, {differing} channels differ");

        // The second scene, drawn in the same frames from its own mesh scene: its own image, the
        // same both ways.
        int otherDiffering = Differing(items.OtherRgba, batched.OtherRgba);
        Assert.True(otherDiffering == 0,
            $"{report}, {otherDiffering} channels of the second scene differ");

        int moved = Differing(items.Rgba, items.OtherRgba);
        Assert.True(moved > 100,
            $"{report}, {moved} channels differ between the two scenes");
        Assert.True(batched.Lit == items.Lit, report);

        // The items the batch path draws were left out, and out of the pick pass too.
        Assert.True(empty.Lit == 0, report);

        int emptyHits = 0;
        for (uint p = 0; p < PickGrid * PickGrid; p++)
        {
            if (empty.PickIndex[p] != 0)
            {
                emptyHits++;
            }
        }

        Assert.True(emptyHits == 0, $"{report}, {emptyHits} picks hit an empty mesh scene");
    }

    /// A box's world sphere radius, as extraction and the mesh scene measure it.
    private static float WorldBoundsRadiusOf(AABB local, Float4x4 world)
    {
        float sx = Diligent.Core.Math.Length(new Float3(world[0, 0], world[0, 1],
            world[0, 2]));
        float sy = Diligent.Core.Math.Length(new Float3(world[1, 0], world[1, 1],
            world[1, 2]));
        float sz = Diligent.Core.Math.Length(new Float3(world[2, 0], world[2, 1],
            world[2, 2]));
        return Diligent.Core.Math.Length(local.Extents())
            * System.Math.Max(sx, System.Math.Max(sy, sz));
    }

    /// A cube whose every vertex follows bone 0: its palette moves it.
    private static SkinnedMesh SkinnedCube(float size)
    {
        SkinnedMesh skinned = new SkinnedMesh();
        StaticMesh cube = Primitives.Cube(size);

        VertexSkinning one = VertexSkinning.Create();
        one.Weights = new Float4(1, 0, 0, 0);

        foreach (StaticMeshVertex vertex in cube.Vertices)
        {
            skinned.Vertices.Add(vertex);
            skinned.Skinning.Add(one);
        }

        skinned.Indices.Resize(cube.Indices.Count);
        for (uint k = 0; k < cube.Indices.Count; k++)
        {
            skinned.Indices.Add(cube.Indices.Get(k));
        }

        skinned.Bounds = cube.Bounds;
        skinned.SubMeshes.Add(new SubMesh(0, (int)cube.Indices.Count, 0,
            PrimitiveType.Triangles));
        return skinned;
    }

    /// Fills `scene` with `cubes` moved by `shift`, their entities numbered from `firstEntity`,
    /// under a sun that casts shadows when `sunShadows`; on the batched path `meshes` holds the
    /// same meshes. Each cube's two slots go in its own slot array, which its items point at.
    private static bool Fill(ExtractedScene scene, MeshScene meshes, ReadOnlySpan<Cube> cubes,
        DrawPath path, bool sunShadows, ushort rendererId, Float3 shift, ulong firstEntity)
    {
        ulong entity = firstEntity;

        // A skinned cube's posed bounds: room for the pose.
        AABB posedBox = new AABB(new Float3(-1.4f, -1.4f, -1.4f),
            new Float3(1.4f, 1.4f, 1.4f));

        scene.SetAmbient(new Float3(0.2f, 0.2f, 0.2f));

        GpuLight sun = new GpuLight
        {
            Type = 0.0f,
            DirectionWS = Diligent.Core.Math.Normalized(new Float3(0.6f, -1.0f, 0.3f)),
            Intensity = 3.0f,
            ShadowIndex = sunShadows ? 0.0f : -1.0f,
            ShadowStrength = 1.0f,
        };

        scene.AddLight(sun);

        if (sunShadows)
        {
            DirectionalShadow shadow = new DirectionalShadow
            {
                Direction = sun.DirectionWS,
                Valid = true,
            };

            scene.SetDirectionalShadow(shadow);
        }

        for (int c = 0; c < cubes.Length; c++)
        {
            Cube cube = cubes[c];
            Float4x4 world = Float4x4.Translation(cube.At + shift);
            ulong entityId = EntityTag.Pack((uint)entity, 3);

            // The Beef pointed each item at a window of one shared slot array; in C# each cube
            // carries its own, which the Memory keeps alive.
            Material?[] slots = (cube.Second != null)
                ? [cube.Material, cube.Second]
                : [cube.Material];

            // An item per category its slots draw in, as extraction splits a mesh.
            ushort first = RenderCategories.MeshSlotCategory(cube.Material, cube.Fade);
            ushort[] categories = [first, first];
            int categoryCount = 1;
            if ((cube.Second != null)
                && (RenderCategories.MeshSlotCategory(cube.Second, cube.Fade) != first))
            {
                categories[categoryCount++] =
                    RenderCategories.MeshSlotCategory(cube.Second, cube.Fade);
            }

            for (int k = 0; k < categoryCount; k++)
            {
                // A blended half stays an item: only what the batches take is checked gone.
                if ((path == DrawPath.Empty)
                    && (categories[k] == RenderCategories.Transparent))
                {
                    continue;
                }

                // On the batched path, as extraction does with a mesh scene, only the items it
                // does not draw (a blended half) are made: nothing may lean on the others.
                if ((path == DrawPath.Batched)
                    && (categories[k] != RenderCategories.Transparent))
                {
                    continue;
                }

                MeshRenderData data = scene.Add<MeshRenderData>();
                data.World = world;
                data.Mesh = cube.Mesh;
                data.Material = cube.Material;
                if (slots.Length > 1)
                {
                    data.SubmeshMaterials = slots;
                }

                data.CategorySlots = categoryCount > 1;
                data.RendererId = rendererId;
                data.Category = categories[k];
                data.Fade = cube.Fade;
                data.WorldCenter = Diligent.Core.Math.TransformPoint(cube.Mesh!.Bounds.Center(), world);
                data.WorldRadius = Diligent.Core.Math.Length(cube.Mesh.Bounds.Extents());
                data.WorldBounds = Diligent.Core.Math.TransformAABB(cube.Mesh.Bounds, world);
                data.SortBatchKey = SortKeys.BatchKey(cube.Mesh, cube.Material,
                    data.SubmeshMaterials);
                data.EntityId = entityId;

                if (cube.Pose != null)
                {
                    data.BoneMatrices = cube.Pose;
                    data.PreviousBoneMatrices = cube.Pose;

                    // Posed bounds, as extraction gives a skinned mesh: room for the pose.
                    data.WorldRadius = WorldBoundsRadiusOf(posedBox, world);
                    data.WorldBounds = Diligent.Core.Math.TransformAABB(posedBox, world);
                }

                if (cube.Overrides != null)
                {
                    data.Overrides = cube.Overrides;
                    data.OverrideVersion = 1;
                }
            }

            if (path == DrawPath.Batched)
            {
                MeshObjectDescription description = new MeshObjectDescription
                {
                    Mesh = cube.Mesh,
                    Materials = slots,
                    EntityId = entityId,
                    Category = first,
                    Fade = cube.Fade,
                    Skinned = cube.Pose != null,
                };

                if (cube.Overrides != null)
                {
                    description.Overrides = cube.Overrides;
                    description.OverrideVersion = 1;
                }

                MeshObjectHandle handle = meshes.Add(description, world, cube.Mesh!.Bounds);
                if (!handle.IsAssigned)
                {
                    return false;
                }

                if (cube.Pose != null)
                {
                    meshes.SetPose(handle, new MeshPose(cube.Pose, cube.Pose, 1));

                    // Posed bounds, as the feeder gives a skinned mesh: room for the pose.
                    meshes.SetTransform(handle, world, posedBox);
                }
            }

            entity++;
        }

        return true;
    }

    /// The frame drawn by `path`, the sun casting shadows when `sunShadows`, or null when it
    /// could not be built.
    private static ProbeImage? Render(BackendProbeFixture fixture, DrawPath path,
        bool sunShadows)
    {
        IDevice device = fixture.Device!;
        ShaderSystem shaders = fixture.Shaders!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            return null;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache,
            materials, 2);
        if (meshRenderer.Initialize().IsError)
        {
            return null;
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using ShadowSystem shadows = new ShadowSystem(device, 2);
        if (ShadowSystem.Initialize().IsError)
        {
            return null;
        }

        // Declared BEFORE the frame, so disposed after it: the readback buffers outlive the
        // graph.
        using PickSystem pick = new PickSystem(device);
        using RenderFrame frame = new RenderFrame(device, registry, 2, null, null, shadows);
        frame.SetPick(pick);

        StaticMesh small = Primitives.Cube(0.8f);
        StaticMesh large = Primitives.Cube(1.4f);
        Material warm = MaterialPresets.CreatePbr("scene.warm",
            new Float4(0.9f, 0.5f, 0.2f, 1), 0.0f, 0.8f);
        Material cool = MaterialPresets.CreatePbr("scene.cool",
            new Float4(0.2f, 0.5f, 0.9f, 1), 0.0f, 0.8f);

        // Masked, fully opaque: it draws whole, in the masked category.
        Material masked = MaterialPresets.CreatePbr("scene.masked",
            new Float4(0.3f, 0.8f, 0.3f, 1), 0.0f, 0.8f);
        masked.Pipeline.BlendMode = BlendMode.Masked;

        StaticMesh ground = Primitives.Plane(30.0f, 30.0f);
        Material grey = MaterialPresets.CreatePbr("scene.ground",
            new Float4(0.7f, 0.7f, 0.7f, 1), 0.0f, 0.9f);

        // A cube of two submeshes, half each, for meshes whose slots draw in two categories.
        StaticMesh pane = Primitives.Cube(0.9f);
        pane.SubMeshes.Clear();
        pane.SubMeshes.Add(new SubMesh(0, 18, 0, PrimitiveType.Triangles));
        pane.SubMeshes.Add(new SubMesh(18, 18, 1, PrimitiveType.Triangles));

        Material glass = MaterialPresets.CreatePbr("scene.glass",
            new Float4(0.3f, 0.9f, 0.4f, 0.5f), 0.0f, 0.3f);
        glass.Pipeline.BlendMode = BlendMode.AlphaBlend;
        glass.Pipeline.DepthMode = DepthMode.ReadOnly;

        Material cutout = MaterialPresets.CreatePbr("scene.cutout",
            new Float4(0.9f, 0.9f, 0.3f, 1), 0.0f, 0.6f);
        cutout.Pipeline.BlendMode = BlendMode.Masked;

        MaterialPropertyOverride reddish = new MaterialPropertyOverride
        {
            Size = 16,
            Name = "BaseColor",
            Value = new Float4(0.9f, 0.1f, 0.1f, 1.0f),
        };

        MaterialPropertyOverride greenish = reddish;
        greenish.Value = new Float4(0.1f, 0.9f, 0.1f, 1.0f);

        MaterialPropertyOverride[] reddishOverrides = [reddish];
        MaterialPropertyOverride[] greenishOverrides = [greenish];

        SkinnedMesh skinnedCube = SkinnedCube(0.7f);

        // Two poses of one skinned mesh: one lifted and turned, one pushed aside.
        Float4x4[] firstPose =
        [
            Float4x4.RotationY(0.6f) * Float4x4.Translation(new Float3(0.0f, 0.5f, 0.0f)),
        ];

        Float4x4[] secondPose = [Float4x4.Translation(new Float3(0.4f, 0.0f, 0.0f))];

        Cube[] cubes =
        [
            new Cube(small, warm, new Float3(-2.0f, -1.0f, -6.0f)),
            new Cube(small, warm, new Float3(0.0f, -1.0f, -6.0f)),
            new Cube(small, masked, new Float3(2.0f, -1.0f, -6.0f)),
            new Cube(large, warm, new Float3(-1.5f, 1.2f, -8.0f)),
            new Cube(large, cool, new Float3(1.5f, 1.2f, -8.0f)),

            // Behind the camera.
            new Cube(small, warm, new Float3(0.0f, 0.0f, 20.0f)),
            new Cube(ground, grey, new Float3(0.0f, -1.6f, -8.0f)),

            // Half faded, then the same batch with its own fade.
            new Cube(small, cool, new Float3(-0.6f, 0.6f, -5.0f), 0.5f),
            new Cube(small, cool, new Float3(0.9f, 0.4f, -5.0f), 0.25f),

            // Blended and opaque, then opaque and masked.
            new Cube(pane, glass, new Float3(-2.4f, 0.8f, -6.0f), 0.0f, warm),
            new Cube(pane, cool, new Float3(2.4f, 0.8f, -6.0f), 0.0f, cutout),

            // Its own colour, and another.
            new Cube(small, warm, new Float3(-1.0f, -0.2f, -4.5f), 0.0f, null,
                reddishOverrides),
            new Cube(small, warm, new Float3(1.0f, -0.2f, -4.5f), 0.0f, null,
                greenishOverrides),

            // Skinned, and its own pose.
            new Cube(skinnedCube, cool, new Float3(-3.0f, -0.6f, -7.0f), 0.0f, null, null,
                firstPose),
            new Cube(skinnedCube, cool, new Float3(3.0f, -0.6f, -7.0f), 0.0f, null, null,
                secondPose),
        ];

        // Two scenes in one frame, each with its own mesh scene, drawn into targets of their
        // own: the second is the same cubes moved, less the first, so its objects' indices are
        // not the first scene's and a grouping one scene's view made cannot draw the other's.
        using ExtractedScene scene = new ExtractedScene();
        MeshScene meshes = new MeshScene();
        if (!Fill(scene, meshes, cubes, path, sunShadows, meshRenderer.RendererId,
            new Float3(0, 0, 0), 1))
        {
            return null;
        }

        using ExtractedScene otherScene = new ExtractedScene();
        MeshScene otherMeshes = new MeshScene();
        if (!Fill(otherScene, otherMeshes, cubes.AsSpan(1), path, sunShadows,
            meshRenderer.RendererId, new Float3(0.7f, 0.3f, -1.0f), 100))
        {
            return null;
        }

        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0, 0, -1),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 0, 0),
            FarZ = 100.0f,
        };

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "meshscene.target",
        };

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return null;
        }

        textureDesc.Label = "meshscene.other";
        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle otherTarget))
        {
            device.DestroyTexture(ref target);
            return null;
        }

        try
        {
            if (!device.CreateTextureView(target, viewDesc).TryGetValue(
                out TextureViewHandle targetView))
            {
                return null;
            }

            if (!device.CreateTextureView(otherTarget, viewDesc).TryGetValue(
                out TextureViewHandle otherView))
            {
                return null;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool))
            {
                return null;
            }

            if (!device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                return null;
            }

            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            // The Beef keyed each viewport by the address of a local; in C# ViewportKey is an
            // object, so an instance of one stands for that identity.
            object viewportKey = new object();
            object otherKey = new object();

            ViewSettings settings = new ViewSettings
            {
                ViewportKey = viewportKey,
                Clear = ClearColor.Black,
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
            };

            settings.Post.TaaEnabled = false;
            settings.Post.BloomEnabled = false;

            ViewSettings otherSettings = settings;
            otherSettings.ViewportKey = otherKey;
            otherSettings.TargetTexture = otherTarget;

            ProbeImage result = new ProbeImage();

            uint[] picks = new uint[PickGrid * PickGrid];
            bool[] answered = new bool[PickGrid * PickGrid];
            PickResult pickResult = new PickResult();

            for (uint p = 0; p < PickGrid * PickGrid; p++)
            {
                int x = (int)((p % PickGrid * (Size / PickGrid)) + (Size / PickGrid / 2));
                int y = (int)((p / PickGrid * (Size / PickGrid)) + (Size / PickGrid / 2));
                picks[p] = pick.Request(viewportKey, new PickRect(x, y, 1, 1));
                if (picks[p] == PickSystem.InvalidRequest)
                {
                    return null;
                }
            }

            try
            {
                // Frame nought declares the pick passes and frame two's Begin retires them:
                // four frames in all.
                for (uint i = 0; i < 4; i++)
                {
                    if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                    {
                        return null;
                    }

                    settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                        : ResourceState.CopySrc;
                    otherSettings.TargetCurrentState = settings.TargetCurrentState;
                    frame.Begin(encoder!, i % 2);

                    for (uint p = 0; p < PickGrid * PickGrid; p++)
                    {
                        if (answered[p] || !pick.TryTakeResult(picks[p], pickResult))
                        {
                            continue;
                        }

                        answered[p] = true;
                        result.PicksAnswered++;
                        if (pickResult.Hits.Count != 0)
                        {
                            result.PickIndex[p] = pickResult.Hits[0].EntityIndex + 1;
                            result.PickGeneration[p] = pickResult.Hits[0].Generation;
                        }
                    }

                    RenderView view = frame.AddView(scene, camera, settings, targetView,
                        TextureFormat.RGBA8Unorm, Size, Size);
                    RenderView other = frame.AddView(otherScene, camera, otherSettings,
                        otherView, TextureFormat.RGBA8Unorm, Size, Size);

                    if (path != DrawPath.Items)
                    {
                        view.SetMeshScene(meshes);
                        other.SetMeshScene(otherMeshes);
                    }

                    frame.End();
                    meshes.BeginFrame();
                    otherMeshes.BeginFrame();

                    ICommandBuffer[] buffers = [encoder.Finish()];
                    queue.Submit(buffers, fence!, (ulong)i + 1);
                    _ = fence!.Wait((ulong)i + 1, ulong.MaxValue);
                    pool.DestroyEncoder(ref encoder);
                }

                CapturedImage otherImage = RhiTestSupport.Readback(device, otherTarget, Size,
                    Size);
                CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
                device.WaitIdle();

                if (!otherImage.Valid || !image.Valid)
                {
                    return null;
                }

                result.OtherRgba.AddRange(otherImage.Rgba);
                result.Rgba.AddRange(image.Rgba);

                for (uint y = 0; y < Size; y++)
                {
                    for (uint x = 0; x < Size; x++)
                    {
                        if (image.Luma(x, y) > 30)
                        {
                            result.Lit++;
                        }
                    }
                }

                device.DestroyFence(ref fence);
                device.DestroyCommandPool(ref pool);
                device.DestroyTextureView(ref otherView);
                device.DestroyTextureView(ref targetView);
                return result;
            }
            finally
            {
                // The renderer keeps the scene's buffer by the scene: let go of it before the
                // scene goes.
                meshRenderer.ForgetMeshScene(meshes);
                meshRenderer.ForgetMeshScene(otherMeshes);
            }
        }
        finally
        {
            device.DestroyTexture(ref otherTarget);
            device.DestroyTexture(ref target);
        }
    }

    /// How many channels of the two images differ by more than a step of rounding.
    private static int Differing(List<byte> a, List<byte> b)
    {
        int differing = 0;
        for (int i = 0; i < a.Count; i++)
        {
            int difference = a[i] - b[i];
            if ((difference > 2) || (difference < -2))
            {
                differing++;
            }
        }

        return differing;
    }

    /// How many channels of the two frames' first views differ by more than a step of rounding.
    private static int Differing(ProbeImage a, ProbeImage b) => Differing(a.Rgba, b.Rgba);

    private enum DrawPath
    {
        /// Every cube drawn from the view's items.
        Items,

        /// The same cubes drawn from a mesh scene's batches.
        Batched,

        /// A mesh scene with nothing in it: the cubes' items are still left out (blended halves,
        /// which stay items, are not added).
        Empty,
    }

    /// A frame read back: its pixels, how many of them are lit, and each grid pixel's pick.
    private sealed class ProbeImage
    {
        public List<byte> Rgba { get; } = [];

        /// The second scene's view, drawn in the same frames.
        public List<byte> OtherRgba { get; } = [];

        public uint Lit { get; set; }

        /// Each grid pixel's nearest entity: its index plus one (nought for none) and
        /// generation.
        public uint[] PickIndex { get; } = new uint[PickGrid * PickGrid];

        public uint[] PickGeneration { get; } = new uint[PickGrid * PickGrid];

        public uint PicksAnswered { get; set; }
    }

    private readonly struct Cube
    {
        public Cube(StaticMesh mesh, Material material, Float3 at, float fade = 0.0f,
            Material? second = null, MaterialPropertyOverride[]? overrides = null,
            Float4x4[]? pose = null)
        {
            Mesh = mesh;
            Material = material;
            At = at;
            Fade = fade;
            Second = second;
            Overrides = overrides;
            Pose = pose;
        }

        public StaticMesh? Mesh { get; }

        public Material? Material { get; }

        public Float3 At { get; }

        /// Above nought: dissolved by the screen door dither, drawn masked.
        public float Fade { get; }

        /// A second slot: the pane's other half.
        public Material? Second { get; }

        /// One property of its own, or null.
        public MaterialPropertyOverride[]? Overrides { get; }

        /// A skinned cube's palette (one bone), and the frame before's, or null.
        public Float4x4[]? Pose { get; }
    }
}
