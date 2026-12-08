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

/// The depth convention (reverse-Z: Projection, Depth, depth.hlsli) proven at the pixel: three
/// scenes through the FULL RenderFrame chain on real devices, read back and asserted.
///  - ordering: a near cube over a far cube, the nearer wins the centre whatever the draw
///    order, and a pixel nothing touched keeps the clear (the far plane stays the far plane);
///  - precision: a red face 0.02 units in front of a grey wall NINE HUNDRED units away, with a
///    0.1 near plane. Under standard-Z that gap is a fraction of a float ulp at depth ~1 and
///    the two z-fight into speckle; under reverse-Z it is thousands of ulps and the face is
///    solid red. This is the whole reason for the convention, so it is the test that must never
///    go green by accident;
///  - shadows: a sun over a cube on a plane; the cascade's ortho projection, the caster side
///    hardware bias (its sign flipped with the convention), the sampler compare and the
///    receiver side bias all have to agree for the plane to read lit beside the cube and dark
///    in its shadow.
public sealed class ReverseZProbeTests
{
    private const uint Size = 128;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void NearerWinsDistanceKeepsItsPrecisionAndShadowsAgree(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        // Ordering.
        {
            SceneSpec spec = OrderingScene();
            CapturedImage? image = RenderScene(fixture, spec);
            Assert.True((image != null) && image.Valid,
                $"{kind}: the ordering scene rendered");

            double red = CentreFraction(image!, 6, RedDominant);
            double blue = CentreFraction(image, 6, BlueDominant);
            Assert.True(red > 0.99,
                $"{kind} ordering: the near cube wins the centre, red {red}");
            Assert.True(blue == 0.0,
                $"{kind} ordering: no far cube at the centre, blue {blue}");

            // The far cube is bigger: it shows around the near one.
            Assert.True(BlueDominant(image.At(Size / 2, (Size / 2) - 20)),
                $"{kind}: the far cube above");
            Assert.True(BlueDominant(image.At(Size / 2, (Size / 2) + 20)),
                $"{kind}: the far cube below");

            // A corner nothing reached keeps the clear: the far plane is still the far plane.
            Span<byte> corner = image.At(1, 1);
            Assert.True(corner[0] + corner[1] + corner[2] == 0,
                $"{kind}: the corner kept the clear");
        }

        // Precision at distance: solid red, no wall bleeding through the 0.02 gap.
        {
            SceneSpec spec = PrecisionScene();
            CapturedImage? image = RenderScene(fixture, spec);
            Assert.True((image != null) && image.Valid,
                $"{kind}: the precision scene rendered");

            double red = CentreFraction(image!, 16, RedDominant);
            Assert.True(red > 0.999,
                $"{kind} precision: the face 0.02 in front of a wall 900 out is solid red, "
                + $"got {red}");
        }

        // Shadows.
        {
            SceneSpec spec = ShadowScene();
            CapturedImage? image = RenderScene(fixture, spec);
            Assert.True((image != null) && image.Valid,
                $"{kind}: the shadow scene rendered");

            uint row = Size / 2;
            uint litX = PixelX(spec.Camera, new Float3(-2.4f, -1.0f, 0.0f));
            uint shadowX = PixelX(spec.Camera, new Float3(2.4f, -1.0f, 0.0f));
            uint lit = image!.Luma(litX, row);
            uint shadowed = image.Luma(shadowX, row);
            Assert.True(lit > 150,
                $"{kind} shadows: the sun reaches the open plane, lit {lit} at x {litX}");
            Assert.True(lit < 765,
                $"{kind} shadows: not saturated, so the ratio means something");
            Assert.True(shadowed * 2 < lit,
                $"{kind} shadows: the plane in the cube's shadow gets ambient only, shadowed "
                + $"{shadowed} at x {shadowX} vs lit {lit}");

            // No acne: the lit side is uniformly lit along the row; a wrong bias sign speckles
            // it.
            uint darkest = 765;
            for (uint x = litX - 6; x <= litX + 6; x++)
            {
                darkest = System.Math.Min(darkest, image.Luma(x, row));
            }

            Assert.True(darkest * 10 > lit * 8,
                $"{kind} shadows: no acne on the lit side, darkest {darkest} vs lit {lit}");
        }
    }

    /// Renders `spec` raw, no tonemap, no TAA, no AO, and reads the LDR pixels back.
    private static CapturedImage? RenderScene(BackendProbeFixture fixture, SceneSpec spec)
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

        ShadowSystem? shadows = null;
        if (spec.Sun)
        {
            shadows = new ShadowSystem(device, 2);
            if (ShadowSystem.Initialize().IsError)
            {
                shadows.Dispose();
                return null;
            }
        }

        try
        {
            using RenderFrame frame = new RenderFrame(device, registry, 2, null, null,
                shadows);

            using ExtractedScene scene = new ExtractedScene();

            // Flat white ambient lights the unlit scenes; the sun scene keeps it dim so the lit
            // plane does not saturate and the shadow is readable as a ratio.
            scene.SetAmbient(spec.Sun ? new Float3(0.05f, 0.05f, 0.05f)
                : new Float3(1.0f, 1.0f, 1.0f));

            foreach (Item item in spec.Items)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.World = item.World;
                data.WorldCenter = item.Center;
                data.WorldRadius = item.Radius;
                data.Mesh = item.Mesh;
                data.Material = item.Material;
                data.Category = RenderCategories.Opaque;
            }

            if (spec.Sun)
            {
                GpuLight sun = new GpuLight
                {
                    // Directional.
                    Type = 0.0f,
                    DirectionWS = Diligent.Core.Math.Normalized(spec.SunDirection),
                    Color = new Float3(1, 1, 1),
                    Intensity = 1.5f,

                    // Shadowed, as the extraction marks it.
                    ShadowIndex = 0.0f,
                };

                scene.AddLight(sun);

                DirectionalShadow ds = new DirectionalShadow
                {
                    Direction = sun.DirectionWS,
                    Valid = true,
                };

                scene.SetDirectionalShadow(ds);
            }

            TextureDesc textureDesc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = Size,
                Height = Size,
                Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
                Label = "reversez.target",
            };

            if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
            {
                return null;
            }

            try
            {
                if (!device.CreateTextureView(target, new TextureViewDesc
                {
                    Format = TextureFormat.RGBA8Unorm,
                }).TryGetValue(out TextureViewHandle targetView))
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

                ViewSettings settings = new ViewSettings
                {
                    Clear = ClearColor.Black,
                    TargetTexture = target,
                    TargetFinalState = ResourceState.CopySrc,
                };

                settings.Post.TaaEnabled = false;
                settings.Post.BloomEnabled = false;

                for (uint i = 0; i < 2; i++)
                {
                    if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                    {
                        return null;
                    }

                    settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                        : ResourceState.CopySrc;
                    frame.Begin(encoder!, i % 2);
                    _ = frame.AddView(scene, spec.Camera, settings, targetView,
                        TextureFormat.RGBA8Unorm, Size, Size);
                    frame.End();

                    ICommandBuffer[] buffers = [encoder.Finish()];
                    queue.Submit(buffers, fence!, (ulong)i + 1);
                    _ = fence!.Wait((ulong)i + 1, ulong.MaxValue);
                    pool.DestroyEncoder(ref encoder);
                }

                CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
                device.WaitIdle();

                device.DestroyFence(ref fence);
                device.DestroyCommandPool(ref pool);
                device.DestroyTextureView(ref targetView);
                return image;
            }
            finally
            {
                device.DestroyTexture(ref target);
            }
        }
        finally
        {
            shadows?.Dispose();
        }
    }

    private static Item Cube(float size, Float3 at, string name, Float4 color) => new Item
    {
        Mesh = Primitives.Cube(size),
        Material = MaterialPresets.CreatePbr(name, color, 0.0f, 0.9f),
        World = Float4x4.Translation(at),
        Center = at,
        Radius = size,
    };

    /// A plane, built in XZ facing +Y, rotated to face +Z, toward a camera looking down -Z.
    private static Item WallFacingCamera(float extent, Float3 at, string name, Float4 color) =>
        new Item
        {
            Mesh = Primitives.Plane(extent, extent),
            Material = MaterialPresets.CreatePbr(name, color, 0.0f, 0.9f),
            World = Float4x4.RotationX(1.57079633f) * Float4x4.Translation(at),
            Center = at,
            Radius = extent,
        };

    private static Item Ground(float extent, float y, string name, Float4 color) => new Item
    {
        Mesh = Primitives.Plane(extent, extent),
        Material = MaterialPresets.CreatePbr(name, color, 0.0f, 0.9f),
        World = Float4x4.Translation(new Float3(0.0f, y, 0.0f)),
        Center = new Float3(0.0f, y, 0.0f),
        Radius = extent,
    };

    /// The pixel column a world point lands on through the camera. X only: the y convention
    /// differs per backend, which the orientation probe owns; every probe here samples along one
    /// screen row.
    private static uint PixelX(ViewCamera camera, Float3 world)
    {
        Float4 clip = new Float4(world.X, world.Y, world.Z, 1.0f)
            * (camera.View * camera.Projection);
        float ndcX = clip.X / clip.W;
        return (uint)Diligent.Core.Math.Clamp(((ndcX * 0.5f) + 0.5f) * Size, 0.0f, Size - 1);
    }

    private static bool RedDominant(CapturedImage image, uint x, uint y)
    {
        Span<byte> p = image.At(x, y);
        return (p[0] > 100) && (p[0] > p[1] * 2) && (p[0] > p[2] * 2);
    }

    private static bool BlueDominant(CapturedImage image, uint x, uint y)
    {
        Span<byte> p = image.At(x, y);
        return (p[2] > 100) && (p[2] > p[0] * 2) && (p[2] > p[1] * 2);
    }

    private static bool BlueDominant(ReadOnlySpan<byte> p) =>
        (p[2] > 100) && (p[2] > p[0] * 2) && (p[2] > p[1] * 2);

    /// The fraction of the pixels in the centred square of `half` half extent that satisfy the
    /// predicate.
    ///
    /// The Beef passed a delegate taking the pixel POINTER; a Span cannot cross a lambda
    /// boundary in C#, so the predicate takes the image and the coordinates instead.
    private static double CentreFraction(CapturedImage image, uint half,
        Func<CapturedImage, uint, uint, bool> pred)
    {
        uint hits = 0;
        uint total = 0;
        for (uint y = (Size / 2) - half; y < (Size / 2) + half; y++)
        {
            for (uint x = (Size / 2) - half; x < (Size / 2) + half; x++)
            {
                total++;
                if (pred(image, x, y))
                {
                    hits++;
                }
            }
        }

        return (double)hits / total;
    }

    /// Near red cube, far blue cube, the far one ADDED after the near one: a renderer that lost
    /// its depth test, or compares the wrong way, shows blue at the centre.
    private static SceneSpec OrderingScene()
    {
        SceneSpec spec = new SceneSpec();

        // Near cube 0.6 wide, front face 2.7 out: ~19% of the half height around the centre.
        // Far cube 3 wide, front face 6.5 out: ~40%, so a row 20 pixels off centre is far cube
        // only and the corners see nothing.
        spec.Items.Add(Cube(0.6f, new Float3(0, 0, -3.0f), "rz.near",
            new Float4(1.0f, 0.05f, 0.05f, 1)));
        spec.Items.Add(Cube(3.0f, new Float3(0, 0, -8.0f), "rz.far",
            new Float4(0.05f, 0.05f, 1.0f, 1)));
        spec.Camera.View = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0, 0, -1),
            new Float3(0, 1, 0));
        spec.Camera.Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f);
        spec.Camera.Position = new Float3(0, 0, 0);
        spec.Camera.FarZ = 100.0f;
        return spec;
    }

    /// A grey wall 900 units out, a red cube whose FRONT face sits 0.02 units in front of it,
    /// the rest of the cube behind the wall. The centre of the view is that face.
    private static SceneSpec PrecisionScene()
    {
        SceneSpec spec = new SceneSpec();
        const float WallZ = -900.0f;
        const float Gap = 0.02f;
        const float CubeSize = 400.0f;

        spec.Items.Add(WallFacingCamera(4000.0f, new Float3(0, 0, WallZ), "rz.wall",
            new Float4(0.6f, 0.6f, 0.6f, 1)));
        spec.Items.Add(Cube(CubeSize,
            new Float3(0, 0, WallZ + Gap - (CubeSize * 0.5f)), "rz.face",
            new Float4(1.0f, 0.05f, 0.05f, 1)));
        spec.Camera.View = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0, 0, -1),
            new Float3(0, 1, 0));
        spec.Camera.Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 2000.0f);
        spec.Camera.Position = new Float3(0, 0, 0);
        spec.Camera.FarZ = 2000.0f;
        return spec;
    }

    /// A cube floating over a ground plane, lit by a sun slanting toward +X: the shadow falls on
    /// the plane beside the cube, x in [0.4, 3.6]; the plane at -x is lit.
    private static SceneSpec ShadowScene()
    {
        SceneSpec spec = new SceneSpec();
        spec.Items.Add(Ground(40.0f, -1.0f, "rz.ground", new Float4(0.8f, 0.8f, 0.8f, 1)));
        spec.Items.Add(Cube(1.6f, new Float3(0, 1.0f, 0), "rz.caster",
            new Float4(0.8f, 0.8f, 0.8f, 1)));
        spec.Sun = true;
        spec.SunDirection = new Float3(1.0f, -1.0f, 0.0f);

        // Straight down from 12 units up; screen x follows world x.
        spec.Camera.View = Float4x4.LookAtRH(new Float3(0, 12.0f, 0.001f),
            new Float3(0, 0, 0), new Float3(0, 0, -1));
        spec.Camera.Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f);
        spec.Camera.Position = new Float3(0, 12.0f, 0.001f);
        spec.Camera.FarZ = 100.0f;
        return spec;
    }

    private sealed class Item
    {
        public StaticMesh? Mesh;
        public Material? Material;
        public Float4x4 World = Float4x4.Identity();
        public Float3 Center = new Float3(0, 0, 0);
        public float Radius = 1.0f;
    }

    private sealed class SceneSpec
    {
        public List<Item> Items { get; } = [];

        public ViewCamera Camera;

        /// A shadow casting directional light, which needs the ShadowSystem.
        public bool Sun;

        public Float3 SunDirection = new Float3(0, -1, 0);
    }
}
