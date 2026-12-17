using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.DX12;
using Diligent.RHI.TestSupport;
using Diligent.RHI.Vulkan;
using Diligent.RHI.WebGPU;
using Diligent.Shaders;
using Diligent.Shaders.Pipeline;
using Diligent.Shaders.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.Math;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Integration.Shaders;

/// A surface shader renders as the engine's own does: the built-in PBR written as a lit surface
/// shader (Data/Tests/Shaders/surface_pbr), cooked by the shader pipeline into its forward, depth
/// and pick programs, draws a lit, windy sphere on a ground the same as `forward` draws them, on
/// REAL GPU backends. The test allows a rounding step, since the two programs compute the same
/// lighting in a different order (the surface samples every texture before the cut-out test) and
/// another driver may round the last bit differently, nothing more.
public class SurfaceEquivalenceProbeTests
{
    private const uint Size = 160;
    private const string SurfaceName = "surface_pbr";

    private enum Backend
    {
        Vulkan,
        WebGpu,
        Dx12,
    }

    [Fact]
    public void TheBuiltInPbrAsASurfaceRendersAsForwardDoesWindAndShadowIncluded()
    {
        using (ShaderCompiler compiler = new ShaderCompiler())
        {
            if (compiler.Initialize().IsError)
            {
                Assert.Skip("no DXC runtime");
                return;
            }
        }

        ForEachBackend(CookSurfacePbr(string.Empty), Probe);
    }

    /// A surface shader's properties read from the material table draw what its materials' own
    /// buffers draw: in Surface(), in a Vertex() that reads them, and in the sway. The ball, less rough than the
    /// floor, is raised by a different amount, so constants missing from the vertex stage would move
    /// it.
    [Fact]
    public void ItsPropertiesFromTheMaterialTableDrawWhatItsOwnBufferDraws()
    {
        using (ShaderCompiler compiler = new ShaderCompiler())
        {
            if (compiler.Initialize().IsError)
            {
                Assert.Skip("no DXC runtime");
                return;
            }
        }

        ShaderCheck cooked = CookSurfacePbr(string.Empty, false,
            "\nvoid Vertex(inout VertexInput v) {\n"
            + "    v.position.y += Roughness * 0.5 + BaseColor.r * 0.25;\n"
            + "}\n");
        ForEachBackend(cooked, TableProbe);
    }

    /// A masked surface's depth and pick pixel stages run its Surface() at the view's camera and
    /// time, read from the shadow view's buffer: the layout must give that buffer to the pixel
    /// stage too. Vulkan with validation on, as a dissolve found it (a validation error the
    /// driver tolerates; WebGPU refuses such a pipeline). The cut ball is gone, and so is its
    /// shadow.
    [Fact]
    public void AMaskedSurfacesShadowRunsItsCutOutUnderValidation()
    {
        using (ShaderCompiler compiler = new ShaderCompiler())
        {
            if (compiler.Initialize().IsError)
            {
                Assert.Skip("no DXC runtime");
                return;
            }
        }

        ShaderCheck cooked = CookSurfacePbr(string.Empty, true);
        if (!VulkanRhi.CreateBackend(true).TryGetValue(out IBackend? backend))
        {
            Assert.Skip("no Vulkan");
            return;
        }

        try
        {
            IDevice? device = RhiTestSupport.MakeTestDevice(backend);
            if (device == null)
            {
                Assert.Skip("no Vulkan device");
                return;
            }

            int errorsBefore = VulkanRhi.ValidationErrorCount;
            List<byte> whole = [];
            RenderScene(device, cooked, true, whole);
            List<byte> cut = [];
            RenderScene(device, cooked, true, cut, true);
            device.Destroy();
            Assert.Equal(errorsBefore, VulkanRhi.ValidationErrorCount);
            Assert.Equal((int)(Size * Size * 4), whole.Count);
            Assert.Equal(whole.Count, cut.Count);

            // The ball covers a good part of the frame; cut away, the ground shows there instead.
            uint changed = 0;
            for (int i = 0; i < whole.Count; i += 4)
            {
                int d = 0;
                for (int c = 0; c < 3; c++)
                {
                    d = System.Math.Max(d, System.Math.Abs(whole[i + c] - cut[i + c]));
                }

                if (d > 8)
                {
                    changed++;
                }
            }

            Assert.True(changed > (Size * Size / 20), $"{changed} pixels changed");
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Two cut-outs of one mesh, one under its cut-off everywhere and one over it, which the shadow
    /// draws together from the material table: each keeps its own threshold and its own sway, in
    /// the surface's depth program and in the built-in one, as from buffers of their own.
    [Fact]
    public void CutOutsDrawnTogetherInAShadowEachKeepTheirOwnThresholdAndSway()
    {
        using (ShaderCompiler compiler = new ShaderCompiler())
        {
            if (compiler.Initialize().IsError)
            {
                Assert.Skip("no DXC runtime");
                return;
            }
        }

        ForEachBackend(CookSurfacePbr(string.Empty), CutOutTableProbe);
    }

    /// Glass balls one behind another, the middle one from the material table and the others from
    /// buffers of their own, then all from the table: blended farthest first either way.
    [Fact]
    public void GlassBlendsInDepthOrderFromTheMaterialTableAndBesideIt()
    {
        using (ShaderCompiler compiler = new ShaderCompiler())
        {
            if (compiler.Initialize().IsError)
            {
                Assert.Skip("no DXC runtime");
                return;
            }
        }

        ForEachBackend(CookSurfacePbr(string.Empty), GlassTableProbe);
    }

    private static void ForEachBackend(ShaderCheck cooked,
        Action<IDevice, ShaderCheck, Backend> probe)
    {
        foreach (Backend kind in new[] { Backend.Vulkan, Backend.WebGpu, Backend.Dx12 })
        {
            IBackend? backend = CreateBackend(kind);
            if (backend == null)
            {
                continue;
            }

            IDevice? device = RhiTestSupport.MakeTestDevice(backend);
            if (device != null)
            {
                probe(device, cooked, kind);
                device.Destroy();
            }

            backend.Destroy();
        }
    }

    private static IBackend? CreateBackend(Backend kind)
    {
        switch (kind)
        {
            case Backend.Vulkan:
                return VulkanRhi.CreateBackend(false).TryGetValue(out IBackend? vulkan)
                    ? vulkan
                    : null;

            case Backend.WebGpu:
                return WebGpuRhi.CreateBackend().TryGetValue(out IBackend? webgpu)
                    ? webgpu
                    : null;

            case Backend.Dx12:
                // No DX12 off Windows, where the Beef guarded the whole arm out with its
                // platform define; the C# backend is one assembly with a run time floor.
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
                {
                    return null;
                }

                return DxRhi.CreateBackend(false).TryGetValue(out IBackend? dx12) ? dx12 : null;

            default:
                return null;
        }
    }

    /// The surface PBR's programs, checked as the shader cook proves them: every variant.
    /// `timedAlpha`: the cut-out also reads Time() (the depth and pick views' clock), through a
    /// factor that is always one but that the compiler cannot fold, as a dissolve does; otherwise
    /// the depth pixel stage reads nothing of the view's buffer and its layout goes untested.
    /// `appended` follows the surface's text.
    private static ShaderCheck CookSurfacePbr(string library, bool timedAlpha = false,
        string appended = "")
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, dataRoot);
        library = CorePath.Join(dataRoot, "Engine/Shaders");
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(
            CorePath.Join(dataRoot, "Tests/Shaders/surface_pbr/surface_pbr.hlsl"), bytes).IsOk);
        string text = System.Text.Encoding.UTF8.GetString([.. bytes]);
        if (timedAlpha)
        {
            const string AlphaLine =
                "surface.alpha  = input.color.a * BaseColor.a * albedoTex.a;";
            Assert.Contains(AlphaLine, text, StringComparison.Ordinal);
            text = text.Replace(AlphaLine,
                "surface.alpha  = input.color.a * BaseColor.a * albedoTex.a * step(-1.0, Time());",
                StringComparison.Ordinal);
        }

        text += appended;
        ShaderCheckOptions options = new ShaderCheckOptions
        {
            ShaderLibrary = library,
        };

        ShaderCheck check = new ShaderCheck();
        check.Run(text, "surface_pbr.hlsl", options);
        string errors = string.Empty;
        foreach (ShaderDiagnostic error in check.Errors)
        {
            errors += "\n" + error.Format();
        }

        Assert.True(check.IsOk, errors);

        // The engine's vertex stages sway every surface shader by its material's Wind group, so
        // its programs declare WIND.
        Assert.NotEmpty(check.Programs);
        Assert.True(check.Programs[0].VertexMask.HasFlag(ShaderFlags.Wind));
        return check;
    }

    /// The forward PBR material the scene uses, or the same values on the surface PBR, laid out
    /// by its properties block (forward's, at forward's offsets); both sway by the same Wind
    /// group, through the engine's vertex stages, which both programs' WIND variants run.
    private static Material PbrMaterial(string name, Float4 color, float metallic, float roughness,
        bool surface, ShaderCheck cooked, ShaderEffect wind, float windStrength)
    {
        if (!surface)
        {
            Material forward = MaterialPresets.CreatePbr(name, color, metallic, roughness);
            forward.AddEffectGroup(wind);
            forward.SetDefaultFloat("Wind.Strength", windStrength);
            forward.SetDefaultFloat("Wind.Speed", 1.0f);
            forward.SetDefaultFloat("Wind.Height", 0.5f);
            return forward;
        }

        MaterialBuilder builder = new MaterialBuilder(name);
        _ = builder.Shader(SurfaceName);
        _ = builder.VertexLayout(VertexLayoutType.Mesh);
        foreach (ShaderProperty property in cooked.Block.Properties)
        {
            switch (property.Type)
            {
                case ShaderPropertyType.Float:
                    _ = builder.Float(property.Name, property.Value.X);
                    break;

                case ShaderPropertyType.Color:
                    _ = builder.Color(property.Name, property.Value);
                    break;

                case ShaderPropertyType.ColorHdr:
                    _ = builder.ColorHdr(property.Name, property.Value);
                    break;

                case ShaderPropertyType.Texture:
                    _ = builder.Texture(property.Name);
                    break;

                case ShaderPropertyType.Sampler:
                    _ = builder.Sampler(property.Name);
                    break;

                default:
                    Assert.Fail(
                        "surface_pbr declares a property kind this test does not lay out");
                    break;
            }
        }

        _ = builder.Effect(wind);
        Material material = builder.Build();
        material.SetDefaultColor("BaseColor", color);
        material.SetDefaultFloat("Metallic", metallic);
        material.SetDefaultFloat("Roughness", roughness);
        material.SetDefaultFloat("Wind.Strength", windStrength);
        material.SetDefaultFloat("Wind.Speed", 1.0f);
        material.SetDefaultFloat("Wind.Height", 0.5f);

        // Laid out as forward's: the values mean the same on both.
        Assert.True(material.FindProperty("EmissiveColor", out MaterialPropertyDef emissive));
        Assert.Equal(32u, emissive.Offset);
        Assert.True(material.FindProperty("AlphaCutoff", out MaterialPropertyDef cutoff));
        Assert.Equal(56u, cutoff.Offset);
        material.DepthShaderName = SurfaceName + ShaderSource.DepthProgramSuffix;
        material.PickShaderName = SurfaceName + ShaderSource.PickProgramSuffix;
        return material;
    }

    /// The scene drawn twice at one time (the second frame's previous time equals its own) and
    /// read back. Empty when the frame could not be built. `cutOut` makes the ball a masked
    /// material whose alpha is under its cut-off everywhere, so its depth and shadow draws run
    /// the surface's own pixel stage and cut the whole ball away. `table` false takes MATERIAL_TABLE
    /// out of the surface programs' lattices: their materials' constants, and their wind, then
    /// come from buffers of their own. `ballWind` is the ball's sway. `beside` adds a second masked
    /// ball of the same mesh, over its cut-off and with a wind of its own. `retained` draws the same
    /// meshes from a mesh scene instead of as items. `glass` blends both balls, one behind the other
    /// with a third between them in the built-in shader, which reads the material table whether or
    /// not the surface does.
    private static void RenderScene(IDevice device, ShaderCheck cooked, bool surface,
        List<byte> outPixels, bool cutOut = false, bool table = true, float ballWind = 0.15f,
        bool beside = false, bool retained = false, bool glass = false)
    {
        NativeFileSystem dataMount = new NativeFileSystem(DataRoot.FindDataRoot());
        using ShaderSystemHost host = new ShaderSystemHost();
        if (host.Initialize(device, dataMount).IsError)
        {
            return;
        }

        ShaderSystem shaders = host.System!;
        foreach (ShaderCheckProgram program in cooked.Programs)
        {
            string name = SurfaceName + program.Suffix;
            ShaderFlags dropped = table ? ShaderFlags.None : ShaderFlags.MaterialTable;
            shaders.RegisterSource(name, Diligent.Shaders.ShaderStage.Vertex, program.Text,
                program.VertexEntryPoint, program.VertexMask & ~dropped);
            shaders.RegisterSource(name, Diligent.Shaders.ShaderStage.Fragment, program.Text,
                program.FragmentEntryPoint, program.FragmentMask & ~dropped);
        }

        if (surface)
        {
            // The surface programs resolve: the draws below are the surface shader's, not a
            // fallback (a missing program would skip the draw, and the images would differ).
            Assert.True(shaders.GetVariant(SurfaceName, Diligent.Shaders.ShaderStage.Fragment,
                ShaderFlags.GBuffer).IsValid);
            Assert.True(shaders.GetVariant("surface_pbr.depth", Diligent.Shaders.ShaderStage.Vertex,
                ShaderFlags.None).IsValid);
            if (cutOut)
            {
                // The cut-out's own depth pixel stage: what the shadow and the prepass run.
                Assert.True(shaders.GetVariant("surface_pbr.depth", Diligent.Shaders.ShaderStage.Fragment,
                    ShaderFlags.AlphaTest).IsValid);
            }
        }

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache, materials,
            2);
        if (meshRenderer.Initialize().IsError)
        {
            return;
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        // The shadow maps: without them the frame records no shadow pass at all.
        using ShadowSystem shadows = new ShadowSystem(device, 2);
        if (ShadowSystem.Initialize().IsError)
        {
            return;
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, null, shadows);

        StaticMesh sphere = Primitives.Sphere(1.0f, 48, 24);
        StaticMesh ground = Primitives.Plane(8.0f, 8.0f);
        ShaderEffect? wind = shaders.EffectForFlag(ShaderFlags.Wind);
        Assert.NotNull(wind);

        Material ball = PbrMaterial("ball", new Float4(0.8f, 0.3f, 0.2f, 1.0f), 0.2f, 0.4f,
            surface, cooked, wind, ballWind);

        // Stays put.
        Material floor = PbrMaterial("floor", new Float4(0.7f, 0.7f, 0.7f, 1.0f), 0.0f, 0.8f,
            surface, cooked, wind, 0.0f);
        ball.SetDefaultFloat4("EmissiveColor", new Float4(0.05f, 0.02f, 0.0f, 1.0f));
        if (cutOut)
        {
            ball.SetDefaultFloat4("BaseColor", new Float4(0.8f, 0.3f, 0.2f, 0.1f));
            ball.Pipeline.BlendMode = BlendMode.Masked;
        }

        if (glass)
        {
            ball.SetDefaultFloat4("BaseColor", new Float4(0.8f, 0.3f, 0.2f, 0.5f));
            ball.Pipeline.BlendMode = BlendMode.AlphaBlend;
        }

        ushort blended = glass ? RenderCategories.Transparent : RenderCategories.Masked;
        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(0.15f, 0.15f, 0.18f));
        MeshRenderData b = scene.Add<MeshRenderData>();
        b.World = Float4x4.Translation(new Float3(0.0f, 1.3f, -6.0f));
        b.Mesh = sphere;
        b.Material = ball;

        // As extraction sets it.
        b.SortBatchKey = SortKeys.BatchKey(sphere, ball);
        b.Category = (cutOut || glass) ? blended : RenderCategories.Opaque;
        if (beside)
        {
            Material other = PbrMaterial("other", new Float4(0.2f, 0.6f, 0.3f, 0.9f), 0.1f, 0.6f,
                surface, cooked, wind, 0.5f);
            other.Pipeline.BlendMode = glass ? BlendMode.AlphaBlend : BlendMode.Masked;
            MeshRenderData o = scene.Add<MeshRenderData>();
            o.World = Float4x4.Translation(new Float3(1.8f, 1.3f, -6.5f));
            o.Mesh = sphere;
            o.Material = other;
            o.SortBatchKey = SortKeys.BatchKey(sphere, other);
            o.Category = blended;
            if (glass)
            {
                o.World = Float4x4.Translation(new Float3(0.9f, 1.3f, -7.5f));
                Material between = PbrMaterial("between", new Float4(0.1f, 0.2f, 0.9f, 0.6f),
                    0.0f, 0.5f, false, cooked, wind, 0.0f);
                between.Pipeline.BlendMode = BlendMode.AlphaBlend;
                MeshRenderData m = scene.Add<MeshRenderData>();
                m.World = Float4x4.Translation(new Float3(0.5f, 1.3f, -6.8f));
                m.Mesh = sphere;
                m.Material = between;
                m.SortBatchKey = SortKeys.BatchKey(sphere, between);
                m.Category = blended;
            }
        }

        MeshRenderData g = scene.Add<MeshRenderData>();
        g.World = Float4x4.Translation(new Float3(0.0f, 0.0f, -6.0f));
        g.Mesh = ground;
        g.Material = floor;
        g.SortBatchKey = SortKeys.BatchKey(ground, floor);
        g.Category = RenderCategories.Opaque;

        // Their bounds as extraction gives them, which the shadow is fitted to.
        foreach (RenderData? item in scene.Items)
        {
            MeshRenderData mesh = (MeshRenderData)item!;
            AABB local = mesh.Mesh!.Bounds;
            mesh.WorldBounds = new AABB(TransformPoint(local.Min, mesh.World),
                TransformPoint(local.Max, mesh.World));
            mesh.WorldCenter = TransformPoint(local.Center(), mesh.World);
            mesh.WorldRadius = 0.5f * Length(local.Max - local.Min);
        }

        MeshScene? meshes = null;
        if (retained)
        {
            meshes = new MeshScene();
            ulong entity = 1;
            foreach (RenderData? item in scene.Items)
            {
                MeshRenderData mesh = (MeshRenderData)item!;
                MeshObjectDescription description = new MeshObjectDescription
                {
                    Mesh = mesh.Mesh,
                    Materials = new[] { mesh.Material },
                    Category = mesh.Category,
                    EntityId = entity++,
                };
                Assert.True(meshes.Add(description, mesh.World, mesh.Mesh!.Bounds).IsAssigned);
            }

            scene.Reset();
            scene.SetAmbient(new Float3(0.15f, 0.15f, 0.18f));
        }

        GpuLight sun = new GpuLight
        {
            Type = 0.0f,
            DirectionWS = Normalized(new Float3(0.4f, -1.0f, -0.3f)),
            Intensity = 3.0f,
            ShadowIndex = 0.0f,
            ShadowStrength = 1.0f,
        };

        scene.AddLight(sun);
        DirectionalShadow shadow = new DirectionalShadow
        {
            Direction = sun.DirectionWS,
            Valid = true,
        };

        scene.SetDirectionalShadow(shadow);

        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 2.5f, 0), new Float3(0, 0.8f, -6),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 2.5f, 0),
            FarZ = 100.0f,
        };

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "surface.target",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return;
        }

        TextureViewHandle targetView = TextureViewHandle.Invalid;
        ICommandPool? pool = null;
        IFence? fence = null;
        try
        {
            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            if (!device.CreateTextureView(target, viewDesc).TryGetValue(out targetView))
            {
                return;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(out pool))
            {
                return;
            }

            if (!device.CreateFence(0).TryGetValue(out fence))
            {
                return;
            }

            IQueue? queue = device.GetQueue(QueueType.Graphics);
            if (queue == null)
            {
                return;
            }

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
                if (!pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return;
                }

                settings.TargetCurrentState = (i == 0)
                    ? ResourceState.Undefined
                    : ResourceState.CopySrc;

                // Mid-sway: the sphere's top has moved.
                frame.SetTime(1.25f);
                meshes?.BeginFrame();
                frame.Begin(encoder, i % 2);
                RenderView view = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8Unorm, Size, Size);
                if (meshes != null)
                {
                    view.SetMeshScene(meshes);
                }

                frame.End();
                ICommandBuffer? commandBuffer = encoder.Finish();
                if (commandBuffer == null)
                {
                    pool.DestroyEncoder(ref encoder);
                    return;
                }

                ICommandBuffer[] buffers = [commandBuffer];
                queue.Submit(buffers, fence, (ulong)i + 1);
                _ = fence.Wait((ulong)i + 1, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
            }

            // The glass's middle ball is in the table either way.
            if (surface && !glass)
            {
                // The constants are in the table exactly when the programs read them there.
                Assert.Equal(table, meshRenderer.Materials.RowCount > 0);
            }

            CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
            device.WaitIdle();
            if (image.Valid)
            {
                outPixels.AddRange(image.Rgba);
            }
        }
        finally
        {
            if (fence != null)
            {
                device.DestroyFence(ref fence);
            }

            if (pool != null)
            {
                device.DestroyCommandPool(ref pool);
            }

            if (targetView.IsValid)
            {
                device.DestroyTextureView(ref targetView);
            }

            device.DestroyTexture(ref target);
        }
    }

    /// The surface programs reading their values from the material table against the same ones
    /// reading each material's own buffers, the ball still and swaying, which does move it.
    private static void TableProbe(IDevice device, ShaderCheck cooked, Backend kind)
    {
        List<List<byte>> tables = [];
        foreach (float wind in new[] { 0.0f, 0.4f })
        {
            List<byte> buffer = [];
            RenderScene(device, cooked, true, buffer, false, false, wind);
            List<byte> table = [];
            RenderScene(device, cooked, true, table, false, true, wind);
            Assert.Equal((int)(Size * Size * 4), buffer.Count);
            Assert.Equal(buffer.Count, table.Count);
            Assert.True(LitPixels(buffer) > (Size * Size / 4),
                $"{kind}: the scene fills the frame");
            int worst = WorstDifference(buffer, table);
            Assert.True(worst <= 1, $"{kind}, wind {wind}: another picture ({worst})");
            tables.Add(table);
        }

        Assert.True(WorstDifference(tables[0], tables[1]) > 8, $"{kind}: the ball sways");
    }

    private static void CutOutTableProbe(IDevice device, ShaderCheck cooked, Backend kind)
    {
        List<byte> buffer = [];
        RenderScene(device, cooked, true, buffer, true, false, beside: true);
        List<byte> table = [];
        RenderScene(device, cooked, true, table, true, true, beside: true);
        List<byte> builtIn = [];
        RenderScene(device, cooked, false, builtIn, true, true, beside: true);
        List<byte> alone = [];
        RenderScene(device, cooked, true, alone, true, true);
        foreach (List<byte> image in new[] { buffer, table, builtIn, alone })
        {
            Assert.Equal((int)(Size * Size * 4), image.Count);
        }

        int worst = WorstDifference(buffer, table);
        Assert.True(worst <= 1, $"{kind}: the table draws another picture ({worst})");
        int worstBuiltIn = WorstDifference(builtIn, table);
        Assert.True(worstBuiltIn <= 3, $"{kind}: not the built-in's picture ({worstBuiltIn})");
        Assert.True(WorstDifference(alone, table) > 8, $"{kind}: the second ball does draw");

        // From a mesh scene the second ball takes the first's draws, with its own material's values;
        // from buffers of their own each ball is resolved by itself.
        List<byte> retainedBuffer = [];
        RenderScene(device, cooked, true, retainedBuffer, true, false, beside: true,
            retained: true);
        Assert.Equal(buffer.Count, retainedBuffer.Count);
        int worstItems = WorstDifference(retainedBuffer, buffer);
        Assert.True(worstItems <= 1, $"{kind}: a mesh scene draws other than items ({worstItems})");
        foreach (bool surface in new[] { true, false })
        {
            List<byte> retained = [];
            RenderScene(device, cooked, surface, retained, true, true, beside: true,
                retained: true);
            Assert.Equal(buffer.Count, retained.Count);
            int worstKind = WorstDifference(retained, retainedBuffer);
            Assert.True(worstKind <= (surface ? 1 : 3),
                $"{kind}, surface {surface}: a kind draws another picture ({worstKind})");
        }
    }

    private static void GlassTableProbe(IDevice device, ShaderCheck cooked, Backend kind)
    {
        List<byte> buffer = [];
        RenderScene(device, cooked, true, buffer, table: false, beside: true, glass: true);
        List<byte> table = [];
        RenderScene(device, cooked, true, table, table: true, beside: true, glass: true);
        List<byte> alone = [];
        RenderScene(device, cooked, true, alone, table: true, beside: false, glass: true);
        foreach (List<byte> image in new[] { buffer, table, alone })
        {
            Assert.Equal((int)(Size * Size * 4), image.Count);
        }

        int worst = WorstDifference(buffer, table);
        Assert.True(worst <= 1, $"{kind}: the table blends another picture ({worst})");
        Assert.True(WorstDifference(alone, table) > 8,
            $"{kind}: the balls behind do show through");
    }

    /// The pixels a scene covers (not the black clear).
    private static uint LitPixels(List<byte> image)
    {
        uint lit = 0;
        for (int i = 0; i < image.Count; i += 4)
        {
            lit += ((image[i] + image[i + 1] + image[i + 2]) > 15) ? 1u : 0u;
        }

        return lit;
    }

    /// The largest channel difference between two pictures.
    private static int WorstDifference(List<byte> a, List<byte> b)
    {
        int worst = 0;
        for (int i = 0; i < a.Count; i++)
        {
            worst = ((i % 4) == 3) ? worst : int.Max(worst, int.Abs(a[i] - b[i]));
        }

        return worst;
    }

    private static void Probe(IDevice device, ShaderCheck cooked, Backend kind)
    {
        List<byte> forward = [];
        RenderScene(device, cooked, false, forward);
        List<byte> surface = [];
        RenderScene(device, cooked, true, surface);
        Assert.Equal((int)(Size * Size * 4), forward.Count);
        Assert.Equal(forward.Count, surface.Count);

        // Pixels the scene covers (not the black clear), the largest channel difference, and the
        // pixels off by more than rounding.
        uint lit = 0;
        uint worst = 0;
        uint differing = 0;
        for (int i = 0; i < forward.Count; i += 4)
        {
            uint luma = (uint)forward[i] + forward[i + 1] + forward[i + 2];
            if (luma > 15)
            {
                lit++;
            }

            uint d = 0;
            for (int c = 0; c < 3; c++)
            {
                d = System.Math.Max(d,
                    (uint)System.Math.Abs(forward[i + c] - surface[i + c]));
            }

            worst = System.Math.Max(worst, d);
            if (d > 2)
            {
                differing++;
            }
        }

        Assert.True(lit > (Size * Size / 4), $"{kind}: the scene fills the frame");
        Assert.True(worst <= 3, $"{kind}: rounding, not a different picture ({worst})");
        Assert.True(differing <= (Size * Size / 200), $"{kind}: {differing} pixels differ");
    }
}
