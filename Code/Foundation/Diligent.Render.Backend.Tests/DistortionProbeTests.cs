using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The distortion layer on a real device: a draw that writes an offset moves the picture behind
/// it by that much, and an offset that lands on something in front of the distortion leaves the
/// pixel as it was, while one that lands on something behind it, however near, still bends.
///
/// The scene is a wall split red on the left and green on the right, seen straight on. A test
/// renderer draws one distortion plane across the whole view, a little in front of the wall,
/// writing a rightward offset of a quarter of the image. Only horizontal offsets are used, so the
/// answer does not depend on which way a backend stores its rows.
public sealed class DistortionProbeTests
{
    private const uint Size = 64;

    /// A quarter of the image to the right, in its texture coordinates.
    private const float Offset = 0.25f;

    private const float CameraZ = 5.0f;

    /// A pixel left of the middle, on the red half, whose offset lands on the green half.
    private const uint ProbeX = 24;

    [Fact]
    public void ADistortionMovesThePictureBehindItByItsOffset()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Span<byte> still = Probe(fixture, Draw.None, nearQuad: false);
        Assert.True((still[0] > 100) && (still[1] < 50), $"undistorted, red ({still[0]}, {still[1]})");

        Span<byte> bent = Probe(fixture, Draw.Plane, nearQuad: false);
        Assert.True((bent[1] > 100) && (bent[0] < 50), $"distorted, green ({bent[0]}, {bent[1]})");
    }

    /// A blue quad in front of the distortion covers the point the probe's offset lands on. Its
    /// colour must not be pulled into the pixel, which shows the wall further back.
    [Fact]
    public void AnOffsetLandingOnSomethingNearerLeavesThePixelAsItWas()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Span<byte> guarded = Probe(fixture, Draw.Plane, nearQuad: true);
        Assert.True(guarded[2] < 50, $"no blue pulled in ({guarded[2]})");
        Assert.True((guarded[0] > 100) && (guarded[1] < 50),
            $"the pixel's own red ({guarded[0]}, {guarded[1]})");
    }

    /// The green half stands half a unit nearer than the red, still behind the distortion plane,
    /// as a floor sloping toward the camera stands nearer at the bottom of the view than a ring
    /// lying on it. The offset lands on something nearer than what the pixel shows, but behind
    /// what distorts, so the picture still moves.
    [Fact]
    public void AnOffsetLandingOnSomethingNearerButBehindTheDistortionStillBends()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Span<byte> bent = Probe(fixture, Draw.Plane, nearQuad: false, greenNearer: true);
        Assert.True((bent[1] > 100) && (bent[0] < 50), $"distorted, green ({bent[0]}, {bent[1]})");
    }

    /// A camera facing sprite reading its picture as an offset map, pointing right, moves the
    /// picture by its strength in world units on the sprite: 1.15 units at four units from the
    /// camera is a quarter of this view, from the red half onto the green.
    [Fact]
    public void ASpriteReadingItsPictureAsAnOffsetMapMovesThePicture()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Span<byte> bent = Probe(fixture, Draw.OffsetMap, nearQuad: false);
        Assert.True((bent[1] > 100) && (bent[0] < 50), $"distorted, green ({bent[0]}, {bent[1]})");
    }

    /// A ring sprite whose centre is left of the probe, with the probe on its ring, pushes the
    /// probe's picture outward, to the right, onto the green half.
    [Fact]
    public void ARingPushesThePictureAwayFromItsCentre()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Span<byte> bent = Probe(fixture, Draw.Ring, nearQuad: false);
        Assert.True((bent[1] > 100) && (bent[0] < 50), $"pushed out, green ({bent[0]}, {bent[1]})");
    }

    /// A swirl whose centre is straight above the probe turns the probe's picture counter
    /// clockwise about it, which below the centre is to the right, onto the green half. Read
    /// with up and down swapped, it would turn left and stay red.
    [Fact]
    public void ASwirlTurnsThePictureAboutItsCentre()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Span<byte> bent = Probe(fixture, Draw.Swirl, nearQuad: false);
        Assert.True((bent[1] > 100) && (bent[0] < 50), $"turned, green ({bent[0]}, {bent[1]})");
    }

    /// What distorts in a probe.
    private enum Draw
    {
        None,

        /// The test renderer's plane over the whole view.
        Plane,

        /// Sprites, a world unit in front of the wall, facing the camera.
        OffsetMap,
        Ring,
        Swirl,
    }

    /// Renders the scene and answers the probe pixel's bytes.
    private static Span<byte> Probe(BackendProbeFixture fixture, Draw draw, bool nearQuad,
        bool greenNearer = false)
    {
        IDevice device = fixture.Device!;

        using PipelineStateCache psoCache = new PipelineStateCache(fixture.Shaders!, device);
        using MaterialSystem materials = new MaterialSystem();
        Assert.False(materials.Initialize(device).IsError);

        using MeshRenderer meshRenderer = new MeshRenderer(device, fixture.Shaders!, psoCache,
            materials, 2);
        Assert.False(meshRenderer.Initialize().IsError);

        Float4x4 view = Float4x4.LookAtRH(new Float3(0, 0, CameraZ), new Float3(0, 0, 0),
            new Float3(0, 1, 0));
        Float4x4 projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f);

        // The plane a world unit in front of the wall, as the backend's depth sees it.
        Float4 clip = new Float4(0, 0, 1.0f, 1.0f) * (view * projection);
        using OffsetRenderer offsetRenderer = new OffsetRenderer(device, fixture.Shaders!,
            clip.Z / clip.W, Offset);

        using SpriteRenderer spriteRenderer = new SpriteRenderer(device, fixture.Shaders!, 2);
        Assert.False(spriteRenderer.Initialize().IsError);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        registry.Register(offsetRenderer);
        registry.Register(spriteRenderer);

        using TonemapPass tonemap = new TonemapPass(device, fixture.Shaders!, 2);
        Assert.False(tonemap.Initialize().IsError);
        using DistortionPass distortion = new DistortionPass(device, fixture.Shaders!);
        Assert.False(distortion.Initialize().IsError);

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);
        frame.SetDistortion(distortion);

        MakeTexture(device, TextureFormat.RGBA8UnormSrgb, 255, 255, out TextureHandle white,
            out TextureViewHandle whiteView);

        // An offset map pointing right: red full, green at the half that means nothing.
        MakeTexture(device, TextureFormat.RGBA8Unorm, 255, 128, out TextureHandle rightward,
            out TextureViewHandle rightwardView);
        try
        {
            Material Unlit(string name, Float4 colour)
            {
                Material material = MaterialPresets.CreateUnlit(name, colour);
                material.SetDefaultTexture("AlbedoMap", whiteView);
                return material;
            }

            StaticMesh wallHalf = Primitives.Quad(3.0f, 6.0f);
            StaticMesh small = Primitives.Quad(0.6f, 0.6f);
            using ExtractedScene scene = new ExtractedScene();

            void Add(StaticMesh mesh, Float3 at, Material material)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.World = Float4x4.Translation(at);
                data.WorldCenter = at;
                data.WorldRadius = 4.0f;
                data.Mesh = mesh;
                data.Material = material;
                data.Category = RenderCategories.Opaque;
            }

            Add(wallHalf, new Float3(-1.5f, 0, 0), Unlit("probe.red", new Float4(1, 0, 0, 1)));
            Add(wallHalf, new Float3(1.5f, 0, greenNearer ? 0.5f : 0.0f),
                Unlit("probe.green", new Float4(0, 1, 0, 1)));

            // Two world units in front of the wall, so nearer than the distortion plane, and
            // over the point the probe's offset lands on and not over the probe itself.
            if (nearQuad)
            {
                Add(small, new Float3(0.5f, 0, 2.0f), Unlit("probe.blue",
                    new Float4(0, 0, 1, 1)));
            }

            if (draw == Draw.Plane)
            {
                SpriteRenderData plane = scene.Add<SpriteRenderData>();
                plane.WorldCenter = new Float3(0, 0, 1.0f);
                plane.WorldRadius = 10.0f;
                plane.Category = RenderCategories.Distortion;
                plane.RendererId = offsetRenderer.RendererId;
            }

            // The probe's point on the sprites' plane: at four units from the camera, the view's
            // half width is 4 tan 30 degrees, and the probe is 0.22 of it left of the middle.
            const float probeX = -0.508f;
            void Sprite(Float3 at, float size, Distortion distortion, TextureViewHandle picture)
            {
                SpriteRenderData sprite = scene.Add<SpriteRenderData>();
                sprite.WorldCenter = at;
                sprite.WorldRadius = size;
                sprite.Size = new Float2(size, size);
                sprite.Category = RenderCategories.Distortion;
                sprite.RendererId = spriteRenderer.RendererId;
                sprite.Texture = picture;
                sprite.Distortion = distortion;
            }

            if (draw == Draw.OffsetMap)
            {
                Sprite(new Float3(0, 0, 1.0f), 10.0f, new Distortion
                {
                    Shape = DistortionShape.Texture,
                    Strength = 1.15f,
                }, rightwardView);
            }

            // Four units across, so the probe, one unit from the centre, sits halfway out.
            if (draw == Draw.Ring)
            {
                Sprite(new Float3(probeX - 1.0f, 0, 1.0f), 4.0f, new Distortion
                {
                    Shape = DistortionShape.Ring,
                    Strength = 1.15f,
                    Radius = 0.5f,
                    Width = 0.25f,
                }, TextureViewHandle.Invalid);
            }

            if (draw == Draw.Swirl)
            {
                Sprite(new Float3(probeX, 1.0f, 1.0f), 4.0f, new Distortion
                {
                    Shape = DistortionShape.Swirl,
                    Strength = 1.15f,
                }, TextureViewHandle.Invalid);
            }

            ViewCamera camera = new ViewCamera
            {
                View = view,
                Projection = projection,
                Position = new Float3(0, 0, CameraZ),
            };

            CapturedImage image = Render(device, frame, scene, camera);
            Assert.True(image.Valid);
            byte[] pixel = image.At(ProbeX, Size / 2).ToArray();
            return pixel;
        }
        finally
        {
            device.WaitIdle();
            device.DestroyTextureView(ref whiteView);
            device.DestroyTexture(ref white);
            device.DestroyTextureView(ref rightwardView);
            device.DestroyTexture(ref rightward);
        }
    }

    /// A 2 x 2 texture of one colour, red and green as given, blue nought or full with red, and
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

    /// Draws each of its items as one triangle over the whole view at a fixed depth, writing a
    /// fixed offset: the least a distortion draw can be, so the probe tests the layer and not a
    /// shape.
    private sealed class OffsetRenderer : Renderer, IDisposable
    {
        private static readonly ushort[] Categories = [RenderCategories.Distortion];

        private readonly IDevice m_device;
        private readonly Shaders.ShaderSystem m_shaders;
        private readonly string m_shaderName;
        private PipelineLayoutHandle m_layout = PipelineLayoutHandle.Invalid;
        private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
        private BufferHandle m_indices = BufferHandle.Invalid;

        public unsafe OffsetRenderer(IDevice device, Shaders.ShaderSystem shaders, float depth,
            float offset)
        {
            m_device = device;
            m_shaders = shaders;
            m_shaderName = "probe_distortion_offset";

            string depthText = depth.ToString("R", CultureInfo.InvariantCulture);
            string offsetText = offset.ToString("R", CultureInfo.InvariantCulture);
            m_shaders.RegisterSource(m_shaderName, Shaders.ShaderStage.Vertex,
                "float4 main(uint vid : SV_VertexID) : SV_Position {\n"
                + "    float2 raw = float2((vid << 1) & 2, vid & 2);\n"
                + $"    return float4(raw * 2.0 - 1.0, {depthText}, 1.0);\n"
                + "}\n", "main");
            m_shaders.RegisterSource(m_shaderName, Shaders.ShaderStage.Fragment,
                "float4 main(float4 pos : SV_Position) : SV_Target {\n"
                + $"    return float4({offsetText}, 0.0, 0.0, pos.z);\n"
                + "}\n", "main");

            Assert.True(m_device.CreatePipelineLayout(new PipelineLayoutDesc())
                .TryGetValue(out m_layout));

            Assert.True(m_device.CreateBuffer(new BufferDesc
            {
                Size = sizeof(ushort) * 3,
                Usage = BufferUsage.Index | BufferUsage.CopyDst,
                Memory = MemoryLocation.CpuToGpu,
                Label = "probe.distortion.indices",
            }).TryGetValue(out m_indices));
            void* mapped = m_device.Map(m_indices);
            Assert.True(mapped != null);
            ReadOnlySpan<ushort> indices = [0, 1, 2];
            indices.CopyTo(new Span<ushort>(mapped, 3));
            m_device.Unmap(m_indices);
        }

        public override ReadOnlySpan<ushort> SupportedCategories => Categories;

        public override void Resolve(RenderRecordContext context, ReadOnlySpan<DrawItem> items,
            List<ResolvedDraw> outDraws)
        {
            if (!m_pipeline.IsValid)
            {
                m_pipeline = MakePipeline(context.ColorFormat, context.DepthFormat);
            }

            foreach (DrawItem _ in items)
            {
                outDraws.Add(new ResolvedDraw
                {
                    Pso = m_pipeline,
                    IndexBuffer = m_indices,
                    IndexFormat = IndexFormat.UInt16,
                    IndexCount = 3,
                });
            }
        }

        public void Dispose()
        {
            if (m_pipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_pipeline);
            }

            if (m_layout.IsValid)
            {
                m_device.DestroyPipelineLayout(ref m_layout);
            }

            if (m_indices.IsValid)
            {
                m_device.DestroyBuffer(ref m_indices);
            }
        }

        /// Into the offset image as every distortion draws, the offsets added and its depth kept
        /// in alpha, and depth tested without writing, so the scene in front hides it.
        private RenderPipelineHandle MakePipeline(TextureFormat colorFormat,
            TextureFormat depthFormat)
        {
            ShaderModuleHandle vertex = m_shaders.GetVariant(m_shaderName,
                Shaders.ShaderStage.Vertex, Shaders.ShaderFlags.None);
            ShaderModuleHandle fragment = m_shaders.GetVariant(m_shaderName,
                Shaders.ShaderStage.Fragment, Shaders.ShaderFlags.None);
            Assert.True(vertex.IsValid && fragment.IsValid, "the probe's shaders compile");

            RenderPipelineDesc desc = new RenderPipelineDesc
            {
                Layout = m_layout,
                Fragment = new FragmentState
                {
                    Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                    Targets = new ColorTargetState[]
                    {
                        new ColorTargetState
                        {
                            Format = colorFormat,
                            Blend = BlendState.AdditiveMaxAlpha,
                        },
                    },
                },
                DepthStencil = new DepthStencilState
                {
                    Format = depthFormat,
                    DepthTestEnabled = true,
                    DepthWriteEnabled = false,
                    DepthCompare = Depth.NearerOrEqual,
                },
                Label = "probe.distortion",
            };

            desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
            desc.Primitive.Topology = PrimitiveTopology.TriangleList;
            desc.Primitive.CullMode = CullMode.None;

            Assert.True(m_device.CreateRenderPipeline(desc).TryGetValue(
                out RenderPipelineHandle pipeline));
            return pipeline;
        }
    }
}
