namespace Diligent.Integration.Shaders;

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
using Diligent.Shaders.Pipeline;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

/// A mesh whose material has the Distortion blend, drawn with a distortion surface shader cooked
/// by the shader pipeline, moves the picture behind it on a real device. The scene is a wall split
/// red on the left and green on the right, seen straight on; a quad a world unit in front of it,
/// facing the camera, writes an offset along its tangent (to the right) of the material's
/// DistortionStrength in world units. A probe pixel on the red half reads green when the offset
/// carries it past the split, and stays red when the strength is nought.
public sealed class DistortionSurfaceProbeTests
{
    private const string ShaderName = "probe_shimmer";

    private const string Shimmer = """
        // surface: distortion
        properties
        {
            float DistortionStrength = 1 [0, 4];
        }
        void Surface(SurfaceInput input, inout SurfaceOutput surface) {
            surface.distortion = float2(1.0, 0.0);
        }
        """;

    private const uint Size = 64;

    private const float CameraZ = 5.0f;

    /// A pixel left of the middle, on the red half.
    private const uint ProbeX = 24;

    [Fact]
    public void ADistortionSurfaceMovesThePictureByItsMaterialsStrength()
    {
        if (!VulkanRhi.CreateBackend(false).TryGetValue(out IBackend? backend))
        {
            Assert.Skip("no Vulkan here");
            return;
        }

        IDevice? device = RhiTestSupport.MakeTestDevice(backend);
        if (device == null)
        {
            backend.Destroy();
            Assert.Skip("no Vulkan device here");
            return;
        }

        try
        {
            ShaderCheck cooked = Cook();

            // 1.15 world units at four from the camera is more than the probe's distance from
            // the split.
            byte[] bent = Probe(device, cooked, 1.15f);
            Assert.True((bent[1] > 100) && (bent[0] < 50), $"moved right, green ({bent[0]}, {bent[1]})");

            byte[] still = Probe(device, cooked, 0.0f);
            Assert.True((still[0] > 100) && (still[1] < 50), $"no strength, red ({still[0]}, {still[1]})");
        }
        finally
        {
            device.Destroy();
            backend.Destroy();
        }
    }

    private static ShaderCheck Cook()
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, dataRoot);
        ShaderCheck check = new ShaderCheck();
        check.Run(Shimmer, "probe_shimmer.hlsl", new ShaderCheckOptions
        {
            ShaderLibrary = CorePath.Join(dataRoot, "Engine/Shaders"),
            Depth = ShaderCheckDepth.BaseVariants,
        });
        string errors = string.Empty;
        foreach (ShaderDiagnostic error in check.Errors)
        {
            errors += "\n" + error.Format();
        }

        Assert.True(check.IsOk, errors);
        return check;
    }

    private static byte[] Probe(IDevice device, ShaderCheck cooked, float strength)
    {
        NativeFileSystem dataMount = new NativeFileSystem(DataRoot.FindDataRoot());
        using ShaderSystemHost host = new ShaderSystemHost();
        Assert.False(host.Initialize(device, dataMount).IsError);
        ShaderSystem shaders = host.System!;
        foreach (ShaderCheckProgram program in cooked.Programs)
        {
            string name = ShaderName + program.Suffix;
            shaders.RegisterSource(name, Diligent.Shaders.ShaderStage.Vertex, program.Text,
                program.VertexEntryPoint, program.VertexMask);
            shaders.RegisterSource(name, Diligent.Shaders.ShaderStage.Fragment, program.Text,
                program.FragmentEntryPoint, program.FragmentMask);
        }

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        Assert.False(materials.Initialize(device).IsError);
        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache, materials, 2);
        Assert.False(meshRenderer.Initialize().IsError);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using TonemapPass tonemap = new TonemapPass(device, shaders, 2);
        Assert.False(tonemap.Initialize().IsError);
        using DistortionPass distortion = new DistortionPass(device, shaders);
        Assert.False(distortion.Initialize().IsError);
        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);
        frame.SetDistortion(distortion);

        MakeWhiteTexture(device, out TextureHandle white, out TextureViewHandle whiteView);
        try
        {
            Material Unlit(string name, Float4 colour)
            {
                Material material = MaterialPresets.CreateUnlit(name, colour);
                material.SetDefaultTexture("AlbedoMap", whiteView);
                return material;
            }

            Material shimmer = new MaterialBuilder("shimmer")
                .Shader(ShaderName)
                .VertexLayout(VertexLayoutType.Mesh)
                .Blend(BlendMode.Distortion)
                .Float("DistortionStrength", strength)
                .Build();
            shimmer.SetDefaultFloat("DistortionStrength", strength);

            using ExtractedScene scene = new ExtractedScene();
            void Add(StaticMesh mesh, Float3 at, Material material)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.World = Float4x4.Translation(at);
                data.WorldCenter = at;
                data.WorldRadius = 6.0f;
                data.Mesh = mesh;
                data.Material = material;
                data.Category = RenderCategories.CategoryForMaterial(material);
            }

            StaticMesh wallHalf = Primitives.Quad(3.0f, 6.0f);
            Add(wallHalf, new Float3(-1.5f, 0, 0), Unlit("probe.red", new Float4(1, 0, 0, 1)));
            Add(wallHalf, new Float3(1.5f, 0, 0), Unlit("probe.green", new Float4(0, 1, 0, 1)));
            Add(Primitives.Quad(8.0f, 8.0f), new Float3(0, 0, 1.0f), shimmer);
            Assert.Equal(RenderCategories.Distortion, RenderCategories.CategoryForMaterial(shimmer));

            ViewCamera camera = new ViewCamera
            {
                View = Float4x4.LookAtRH(new Float3(0, 0, CameraZ), new Float3(0, 0, 0),
                    new Float3(0, 1, 0)),
                Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
                Position = new Float3(0, 0, CameraZ),
            };

            CapturedImage image = Render(device, frame, scene, camera);
            Assert.True(image.Valid);
            return image.At(ProbeX, Size / 2).ToArray();
        }
        finally
        {
            device.WaitIdle();
            device.DestroyTextureView(ref whiteView);
            device.DestroyTexture(ref white);
        }
    }

    private static void MakeWhiteTexture(IDevice device, out TextureHandle texture,
        out TextureViewHandle view)
    {
        TextureDesc desc = new TextureDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Width = 2,
            Height = 2,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "probe.white",
        };

        Assert.True(device.CreateTexture(desc).TryGetValue(out texture));
        byte[] pixels = new byte[2 * 2 * 4];
        Array.Fill(pixels, (byte)255);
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
            Format = TextureFormat.RGBA8UnormSrgb,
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
}
