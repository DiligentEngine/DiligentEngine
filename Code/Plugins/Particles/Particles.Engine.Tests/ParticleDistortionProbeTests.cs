using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.RHI.Vulkan;
using Diligent.Shaders;
using Diligent.VFS;
using Xunit;

namespace Particles.Tests;

/// Distorting particles on a real device. The scene is a ground split red to the west and
/// green to the east, seen from straight above; a particle lies a world unit over it. A probe
/// pixel on the red half reads green when the particle moves the picture east by more than the
/// probe's distance from the split. Only east-west offsets are used, so the answer does not
/// depend on which way a backend stores its rows.
///
/// Also two plain billboards in the same frame, one drawn before tonemap and one after it, each
/// probed over its own half: the one after keeps its authored colour, and fades into the ground
/// when it is soft, so it reads the scene's depth.
public sealed class ParticleDistortionProbeTests
{
    private const uint Size = 64;

    private const float CameraHeight = 5.0f;

    /// A pixel west of the middle, on the red half.
    private const uint ProbeX = 24;

    /// The probe's point on the plane a world unit over the ground: four units from the camera
    /// the view's half width is 4 tan 30 degrees, and the probe is 0.22 of it west of the middle.
    private const float ProbeWorldX = -0.508f;

    /// More than the probe's distance from the split, measured a world unit over the ground.
    private const float Strength = 1.15f;

    private enum Draw
    {
        None,

        /// A horizontal billboard ring, its centre west of the probe and the probe on its ring.
        Ring,

        /// A ribbon over the probe reading an eastward offset map along its length.
        Ribbon,

        /// Two half-red billboards flat over the ground: one over the probe drawn before
        /// tonemap, one over its mirror east of the split drawn after it.
        Colours,
    }

    /// The probe's mirror east of the split, on the green half.
    private const uint EastProbeX = Size - ProbeX;

    /// Both billboards in the one frame, so the alpha blend draws into the HDR colour and into
    /// the target in turn, each with a pipeline of its own.
    [Fact]
    public void ABillboardDrawnAfterTonemapKeepsItsColourAndIsStillSoft()
    {
        using Fixture fixture = new Fixture();
        if (!fixture.Ready)
        {
            Assert.Skip("no Vulkan device or no shaders here");
            return;
        }

        byte[] before = Probe(fixture, Draw.Colours, ProbeX);
        byte[] after = Probe(fixture, Draw.Colours, EastProbeX);
        string seen = $"before tonemap ({before[0]}, {before[1]}), after ({after[0]}, {after[1]})";

        // Linear 0.5 is 188 in sRGB, exactly, after tonemap; the tone map moves it before.
        Assert.True((after[0] >= 185) && (after[0] <= 191) && (after[1] < 5), seen);
        Assert.True((before[0] > 50) && ((before[0] < 180) || (before[0] > 196)), seen);

        // A unit over the ground with a fade band of four, it lets most of the green through.
        byte[] soft = Probe(fixture, Draw.Colours, EastProbeX, 4.0f);
        // Faded part way, by the ground's depth: with none it fades out.
        Assert.True((soft[0] < after[0] - 40) && (soft[0] > 50) && (soft[1] > 60),
            $"soft ({soft[0]}, {soft[1]})");
    }

    [Fact]
    public void AHorizontalBillboardRingPushesTheGroundAwayFromItsCentre()
    {
        using Fixture fixture = new Fixture();
        if (!fixture.Ready)
        {
            Assert.Skip("no Vulkan device or no shaders here");
            return;
        }

        byte[] still = Probe(fixture, Draw.None);
        Assert.True((still[0] > 100) && (still[1] < 50), $"undistorted, red ({still[0]}, {still[1]})");

        byte[] bent = Probe(fixture, Draw.Ring);
        Assert.True((bent[1] > 100) && (bent[0] < 50), $"pushed east, green ({bent[0]}, {bent[1]})");
    }

    /// The ribbon has no instance of its own: its frame on the screen comes from how its texture
    /// coordinate changes from pixel to pixel, which this checks the direction and size of.
    [Fact]
    public void ARibbonMovesTheGroundAlongItsOffsetMap()
    {
        using Fixture fixture = new Fixture();
        if (!fixture.Ready)
        {
            Assert.Skip("no Vulkan device or no shaders here");
            return;
        }

        byte[] bent = Probe(fixture, Draw.Ribbon);
        Assert.True((bent[1] > 100) && (bent[0] < 50), $"moved east, green ({bent[0]}, {bent[1]})");
    }

    /// `probeX` picks the pixel; `softDistance` softens the billboard drawn after tonemap.
    private static byte[] Probe(Fixture fixture, Draw draw, uint probeX = ProbeX,
        float softDistance = 0.0f)
    {
        IDevice device = fixture.Device!;
        Diligent.Shaders.ShaderSystem shaders = fixture.Host!.System!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        Assert.False(materials.Initialize(device).IsError);
        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache, materials, 2);
        Assert.False(meshRenderer.Initialize().IsError);
        using ParticleRenderer particleRenderer = new ParticleRenderer(device, shaders, 2);
        Assert.False(particleRenderer.Initialize().IsError);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        registry.Register(particleRenderer);

        using TonemapPass tonemap = new TonemapPass(device, shaders, 2);
        Assert.False(tonemap.Initialize().IsError);
        using DistortionPass distortion = new DistortionPass(device, shaders);
        Assert.False(distortion.Initialize().IsError);
        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);
        frame.SetDistortion(distortion);

        // Straight down, with north (-Z) up the screen, so east (+X) is to the right.
        Float4x4 view = Float4x4.LookAtRH(new Float3(0, CameraHeight, 0), new Float3(0, 0, 0),
            new Float3(0, 0, -1));
        Float4x4 projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f);

        MakeTexture(device, TextureFormat.RGBA8UnormSrgb, 255, 255, out TextureHandle white,
            out TextureViewHandle whiteView);
        MakeTexture(device, TextureFormat.RGBA8Unorm, 255, 128, out TextureHandle eastward,
            out TextureViewHandle eastwardView);
        try
        {
            Material Unlit(string name, Float4 colour)
            {
                Material material = MaterialPresets.CreateUnlit(name, colour);
                material.SetDefaultTexture("AlbedoMap", whiteView);
                return material;
            }

            StaticMesh half = Primitives.Quad(3.0f, 6.0f);
            using ExtractedScene scene = new ExtractedScene();

            // The quad faces +Z; a quarter turn about X lays it face up.
            void Ground(Float3 at, Material material)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.World = Float4x4.RotationX(-MathF.PI * 0.5f) * Float4x4.Translation(at);
                data.WorldCenter = at;
                data.WorldRadius = 4.0f;
                data.Mesh = half;
                data.Material = material;
                data.Category = RenderCategories.Opaque;
            }

            Ground(new Float3(-1.5f, 0, 0), Unlit("probe.red", new Float4(1, 0, 0, 1)));
            Ground(new Float3(1.5f, 0, 0), Unlit("probe.green", new Float4(0, 1, 0, 1)));

            ParticleDistortionKeepAlive keep = new ParticleDistortionKeepAlive();
            if (draw == Draw.Ring)
            {
                // Four units across, so the probe, one unit from the centre, sits halfway out.
                keep.Instances =
                [
                    new ParticleBillboardInstance
                    {
                        Position = new Float3(ProbeWorldX - 1.0f, 1.0f, 0),
                        Width = 4.0f,
                        Height = 4.0f,
                        Mode = 2.0f,
                    },
                ];
                ParticleBillboardRenderData ring = scene.Add<ParticleBillboardRenderData>();
                ring.Category = RenderCategories.Distortion;
                ring.RendererId = particleRenderer.RendererId;
                ring.WorldCenter = new Float3(ProbeWorldX - 1.0f, 1.0f, 0);
                ring.WorldRadius = 3.0f;
                ring.Instances = keep.Instances;
                ring.Count = 1;
                ring.Texture = whiteView;
                ring.Blend = ParticleBlendMode.Distortion;
                ring.Distortion = new Distortion
                {
                    Shape = DistortionShape.Ring,
                    Strength = Strength,
                    Radius = 0.5f,
                    Width = 0.25f,
                };
            }

            if (draw == Draw.Colours)
            {
                for (int i = 0; i < 2; i++)
                {
                    Float3 at = new Float3((i == 0) ? ProbeWorldX : -ProbeWorldX, 1.0f, 0);
                    ParticleBillboardInstance[] one =
                    [
                        new ParticleBillboardInstance
                        {
                            Position = at,
                            Width = 0.6f,
                            Height = 0.6f,
                            Mode = 2.0f, // flat on the ground
                            SoftDistance = (i == 0) ? 0.0f : softDistance,
                            Color = new Float4(0.5f, 0, 0, 1), // linear
                            UvRect = new Float4(0, 0, 1, 1),
                        },
                    ];
                    ParticleBillboardRenderData data = scene.Add<ParticleBillboardRenderData>();
                    data.Category = (i == 0) ? RenderCategories.Transparent : RenderCategories.WorldUI;
                    data.RendererId = particleRenderer.RendererId;
                    data.WorldCenter = at;
                    data.WorldRadius = 1.0f;
                    data.Instances = one;
                    data.Count = 1;
                    data.Texture = whiteView;
                    data.Blend = ParticleBlendMode.Alpha;
                }
            }

            if (draw == Draw.Ribbon)
            {
                // Along +X, its u running east and its v across it, north to south.
                TrailVertex Corner(float x, float z, float u, float v) => new TrailVertex
                {
                    Position = new Float3(x, 1.0f, z),
                    TexCoord = new Float2(u, v),
                };

                TrailVertex west0 = Corner(-2.0f, -1.0f, 0, 0);
                TrailVertex west1 = Corner(-2.0f, 1.0f, 0, 1);
                TrailVertex east0 = Corner(1.0f, -1.0f, 1, 0);
                TrailVertex east1 = Corner(1.0f, 1.0f, 1, 1);
                keep.Vertices = [west0, west1, east0, east0, west1, east1];

                ParticleTrailRenderData ribbon = scene.Add<ParticleTrailRenderData>();
                ribbon.Category = RenderCategories.Distortion;
                ribbon.RendererId = particleRenderer.RendererId;
                ribbon.WorldCenter = new Float3(-0.5f, 1.0f, 0);
                ribbon.WorldRadius = 3.0f;
                ribbon.Vertices = keep.Vertices;
                ribbon.VertexCount = 6;
                ribbon.Texture = eastwardView;
                ribbon.Blend = ParticleBlendMode.Distortion;
                ribbon.Distortion = new Distortion
                {
                    Shape = DistortionShape.Texture,
                    Strength = Strength,
                };
            }

            ViewCamera camera = new ViewCamera
            {
                View = view,
                Projection = projection,
                Position = new Float3(0, CameraHeight, 0),
            };

            CapturedImage image = Render(device, frame, scene, camera);
            Assert.True(image.Valid);
            return image.At(probeX, Size / 2).ToArray();
        }
        finally
        {
            device.WaitIdle();
            device.DestroyTextureView(ref whiteView);
            device.DestroyTexture(ref white);
            device.DestroyTextureView(ref eastwardView);
            device.DestroyTexture(ref eastward);
        }
    }

    /// The arrays a render data borrows, held for the frame.
    private sealed class ParticleDistortionKeepAlive
    {
        public ParticleBillboardInstance[] Instances = [];
        public TrailVertex[] Vertices = [];
    }

    /// A 2 x 2 texture of one colour, red and green as given, blue full only with both, and
    /// alpha full. The caller destroys both.
    private static void MakeTexture(IDevice device, TextureFormat format, byte red, byte green,
        out TextureHandle texture, out TextureViewHandle view)
    {
        TextureDesc desc = new TextureDesc
        {
            Format = format,
            Width = 2,
            Height = 2,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "probe.texture",
        };

        Assert.True(device.CreateTexture(desc).TryGetValue(out texture));

        byte blue = (byte)((red == 255) && (green == 255) ? 255 : 0);
        byte[] pixels = new byte[2 * 2 * 4];
        for (int i = 0; i < 4; i++)
        {
            pixels[(i * 4) + 0] = red;
            pixels[(i * 4) + 1] = green;
            pixels[(i * 4) + 2] = blue;
            pixels[(i * 4) + 3] = 255;
        }

        IQueue queue = device.GetQueue(QueueType.Graphics, 0);
        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
        batch!.WriteTexture(texture, pixels, new TextureDataLayout
        {
            BytesPerRow = 2 * 4,
            RowsPerImage = 2,
        }, new Extent3D(2, 2, 1));
        Assert.False(batch.Submit().IsError);
        queue.DestroyTransferBatch(ref batch);
        Assert.True(device.CreateTextureView(texture, new TextureViewDesc
        {
            Format = format,
        }).TryGetValue(out view));
    }

    /// Two frames into a fresh sRGB target, read back.
    private static CapturedImage Render(IDevice device, RenderFrame frame, ExtractedScene scene,
        ViewCamera camera)
    {
        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "probe.target",
        };

        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target));

        try
        {
            Assert.True(device.CreateTextureView(target, new TextureViewDesc
            {
                Format = TextureFormat.RGBA8UnormSrgb,
            }).TryGetValue(out TextureViewHandle targetView));
            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            ViewSettings settings = new ViewSettings
            {
                Clear = new ClearColor(0, 0, 0, 1),
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
            };

            settings.Post.BloomEnabled = false;
            settings.Post.TaaEnabled = false;

            for (uint i = 0; i < 2; i++)
            {
                Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
                settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                    : ResourceState.CopySrc;
                frame.Begin(encoder!, i % 2);
                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8UnormSrgb, Size, Size);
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

    /// A Vulkan device and a shader system over the engine's data root with this plugin's data
    /// laid over it, as an application with the plugin reads them.
    private sealed class Fixture : IDisposable
    {
        public Fixture()
        {
            if (!VulkanRhi.CreateBackend(false).TryGetValue(out IBackend? backend))
            {
                return;
            }

            Backend = backend;
            Device = RhiTestSupport.MakeTestDevice(backend);
            if (Device == null)
            {
                return;
            }

            string dataRoot = DataRoot.FindDataRoot();
            if (string.IsNullOrEmpty(dataRoot))
            {
                return;
            }

            string pluginData = System.IO.Path.Join(System.IO.Path.GetDirectoryName(dataRoot),
                "Code", "Plugins", "Particles", "Data");
            Data = new LayeredFileSystem(new NativeFileSystem(dataRoot), "the data root");
            if (Data.AddLayer("particles", new NativeFileSystem(pluginData)).IsError)
            {
                return;
            }

            Host = new ShaderSystemHost();
            Ready = Host.Initialize(Device, Data).IsOk;
        }

        public IBackend? Backend { get; private set; }

        public IDevice? Device { get; private set; }

        public LayeredFileSystem? Data { get; }

        public ShaderSystemHost? Host { get; private set; }

        public bool Ready { get; }

        public void Dispose()
        {
            Host?.Shutdown();
            Host = null;

            Device?.Destroy();
            Device = null;

            Backend?.Destroy();
            Backend = null;
        }
    }
}
