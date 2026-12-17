using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.Textures.Resource;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Render.Tests;

/// A camera with a render texture target: never the screen camera, rendered at its texture's
/// aspect when active and on its interval, its target stored with the scene.
public sealed class TargetCameraTests
{
    [Fact]
    public void ACameraWithATargetIsNeverTheScreenCameraPrimaryOrNot()
    {
        using Targets targets = new Targets();
        using Scene scene = new Scene("camera_target_pick");
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();
        EntityHandle minimap = scene.CreateEntity("minimap");
        scene.SetLocalPosition(minimap, new Float3(0, 50, 0));

        // Primary by default.
        cameras.Add(minimap).Target.SetDirect(targets.Make(64, 64));
        EntityHandle player = scene.CreateEntity("player");
        scene.SetLocalPosition(player, new Float3(0, 2, 0));
        _ = cameras.Add(player);
        scene.UpdateTransforms();

        ViewCamera view = new ViewCamera();
        Assert.True(RenderExtract.ExtractPrimaryCamera(scene, ref view));

        // The player's camera, though the minimap comes first.
        Assert.True(IsNear(view.Position.Y, 2.0f));

        // The pick names its camera, so the render can tell a view drawn from another camera (a
        // cut).
        Assert.True(RenderExtract.ExtractPrimaryCamera(scene, ref view, out _,
            out EntityHandle picked));
        Assert.Equal(player, picked);

        // An asset target that has not loaded still marks the camera as a target camera.
        CameraComponent unloaded = new CameraComponent();
        unloaded.Target.Id = new Guid(0x1234, 0x5678, 0, [0, 0, 0, 0, 0, 0, 0, 0]);
        Assert.True(unloaded.HasTarget);
        Assert.False(new CameraComponent().HasTarget);
    }

    [Fact]
    public void TargetCamerasRenderAtTheirTexturesAspectActiveAndOnTheirInterval()
    {
        using Targets targets = new Targets();
        using Scene scene = new Scene("camera_targets");
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();

        EntityHandle map = scene.CreateEntity("map");
        scene.SetLocalPosition(map, new Float3(0, 40, 0));
        ref CameraComponent mapCamera = ref cameras.Add(map);
        mapCamera.Projection = CameraProjection.Orthographic;
        mapCamera.OrthoHeight = 30.0f;
        mapCamera.ClearColor = new Color(0.0f, 0.5f, 0.0f, 1.0f);
        Texture mapTexture = targets.Make(200, 100);
        mapCamera.Target.SetDirect(mapTexture);
        float mapNear = mapCamera.NearZ;
        float mapFar = mapCamera.FarZ;

        EntityHandle monitor = scene.CreateEntity("monitor");
        ref CameraComponent monitorCamera = ref cameras.Add(monitor);
        Texture monitorTexture = targets.Make(64, 64);
        monitorCamera.Target.SetDirect(monitorTexture);
        monitorCamera.TargetInterval = 3;

        // No target: the screen's camera, never collected.
        _ = cameras.Add(scene.CreateEntity("screen"));
        scene.UpdateTransforms();

        List<TargetCameraView> views = [];

        // Frame three: both are due.
        RenderExtract.CollectTargetCameras(scene, 3, views);
        Assert.Equal(2, views.Count);

        // Manager order, stable frame to frame.
        Assert.Same(mapTexture, views[0].Target);
        Assert.Same(monitorTexture, views[1].Target);

        // The map renders orthographic at its texture's 2:1 aspect, from where its entity is.
        Float4x4 expected = Float4x4.OrthographicRH(60.0f, 30.0f, mapNear, mapFar);
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                Assert.True(IsNear(views[0].Camera.Camera.Projection.M[r][c], expected.M[r][c]));
            }
        }

        Assert.True(IsNear(views[0].Camera.Camera.Position.Y, 40.0f));

        // Authored sRGB, decoded.
        Assert.True(IsNear(views[0].Camera.ClearColor.G, SrgbToLinear(0.5f)));

        // The monitor draws every third frame only.
        RenderExtract.CollectTargetCameras(scene, 4, views);
        Assert.Single(views);
        Assert.Same(mapTexture, views[0].Target);

        scene.SetActive(map, false);
        RenderExtract.CollectTargetCameras(scene, 6, views);
        Assert.Single(views);
        Assert.Same(monitorTexture, views[0].Target);

        // A target whose texture is gone (a failed load) is skipped, not drawn into.
        cameras.Edit(monitor).Target.SetDirect(null);
        RenderExtract.CollectTargetCameras(scene, 6, views);
        Assert.Empty(views);

        // An imported image (sampled, not a render target) and a depth texture are refused: the
        // camera draws into its target as a colour attachment, which every backend refuses them
        // as.
        TextureDesc imageDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Width = 64,
            Height = 64,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
        };
        cameras.Edit(monitor).Target.SetDirect(targets.MakeFrom(imageDesc));
        RenderExtract.CollectTargetCameras(scene, 6, views);

        // An imported image.
        Assert.Empty(views);

        cameras.Edit(monitor).Target.SetDirect(targets.MakeFrom(
            TextureDesc.RenderTarget(TextureFormat.Depth32Float, 64, 64)));
        RenderExtract.CollectTargetCameras(scene, 6, views);

        // A depth texture.
        Assert.Empty(views);
    }

    /// A render texture's view keys its history the same every frame, so its TAA and the other
    /// histories carry over; another texture, or the window's target, is another key.
    [Fact]
    public void ATargetViewKeysItsHistoryTheSameEveryFrame()
    {
        using Targets targets = new Targets();
        Texture first = targets.Make(64, 64);
        Texture second = targets.Make(64, 64);
        ulong a = RenderSubsystem.HistoryKeyFor(null, first.View, 7, 0, 0);

        // The same view, the same key.
        Assert.Equal(a, RenderSubsystem.HistoryKeyFor(null, first.View, 7, 0, 0));

        // Another texture's view, the window's target, another scene.
        Assert.NotEqual(a, RenderSubsystem.HistoryKeyFor(null, second.View, 7, 0, 0));
        Assert.NotEqual(a,
            RenderSubsystem.HistoryKeyFor(null, TextureViewHandle.Invalid, 7, 0, 0));
        Assert.NotEqual(a, RenderSubsystem.HistoryKeyFor(null, first.View, 8, 0, 0));
    }

    [Fact]
    public void TheTargetAndItsIntervalRoundTripWithTheScene()
    {
        Guid texture = new Guid(0xABCD, 0x1234, 0, [0, 0, 0, 0, 0, 0, 0, 0]);
        using Scene source = new Scene("camera_target_written");
        CameraComponentManager sourceCameras = source.AddSystem<CameraComponentManager>();
        ref CameraComponent written = ref sourceCameras.Add(source.CreateEntity("monitor"));
        written.Target.Id = texture;
        written.TargetInterval = 2;

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, source);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        using Scene loaded = new Scene("camera_target_read");
        CameraComponentManager cameras = loaded.AddSystem<CameraComponentManager>();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(1u, cameras.ComponentCount);
        ref readonly CameraComponent read = ref cameras.Get(cameras.Owners[0]);
        Assert.Equal(texture, read.Target.Id);
        Assert.Equal(2u, read.TargetInterval);
    }

    /// A caller points a camera at a render texture by id, as SetMesh points a mesh; a nil id
    /// gives the camera back to the screen, a texture assigned at run time included.
    [Fact]
    public void SetTargetPointsACameraAtATextureAndANilIdClearsIt()
    {
        using Targets targets = new Targets();
        using Scene scene = new Scene("camera_set_target");
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();
        EntityHandle entity = scene.CreateEntity("monitor");
        _ = cameras.Add(entity);
        Guid texture = new Guid(0x77, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0]);
        Assert.True(cameras.SetTarget(entity, texture));
        Assert.Equal(texture, cameras.Get(entity).Target.Id);
        Assert.True(cameras.Get(entity).HasTarget);

        cameras.Edit(entity).Target.SetDirect(targets.Make(32, 32));
        Assert.True(cameras.SetTarget(entity, Guid.Empty));

        // The screen's camera again.
        Assert.False(cameras.Get(entity).HasTarget);
        Assert.False(cameras.SetTarget(scene.CreateEntity("no camera"), texture));
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-4f;

    /// A null device and the render texture products made on it, torn down together.
    private sealed class Targets : IDisposable
    {
        private readonly List<Texture> m_textures = [];

        public Targets()
        {
            Backend = NullRhi.CreateBackend();
            Device = Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
        }

        public IBackend Backend { get; }

        public IDevice Device { get; }

        /// A live render texture product, the way the factory makes one.
        public Texture Make(uint width, uint height) =>
            MakeFrom(TextureDesc.RenderTarget(TextureFormat.RGBA8UnormSrgb, width, height));

        /// A texture made from `desc`, as an import or another product would be.
        public Texture MakeFrom(TextureDesc desc)
        {
            TextureHandle gpu = Device.CreateTexture(desc).Value;
            TextureViewHandle view = Device.CreateTextureView(gpu, new TextureViewDesc()).Value;
            Texture texture = new Texture();
            texture.Adopt(Device, gpu, view, SamplerHandle.Invalid, desc.Width, desc.Height,
                desc.Format, false);
            m_textures.Add(texture);
            return texture;
        }

        public void Dispose()
        {
            foreach (Texture texture in m_textures)
            {
                texture.Dispose();
            }

            m_textures.Clear();
            Device.Destroy();
            Backend.Destroy();
        }
    }
}
