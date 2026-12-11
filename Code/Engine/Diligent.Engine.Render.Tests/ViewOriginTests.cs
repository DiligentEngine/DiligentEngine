using Diligent.Core;
using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;

namespace Diligent.Engine.Render.Tests;

/// The view's position rides on a scene's snapshot before the providers extract into it, for
/// those that thin by distance (vegetation's fade). The camera was resolved only after
/// extraction, so a provider always read no origin and the fade never ran.
public sealed class ViewOriginTests
{
    [Fact]
    public void AProviderSeesTheViewsPositionOnTheSnapshot()
    {
        string dataRoot = DataRoot.FindDataRoot();
        if (dataRoot.Length == 0)
        {
            return;
        }

        NativeFileSystem mount = new NativeFileSystem(dataRoot);
        IBackend backend = NullRhi.CreateBackend();
        IDevice device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;

        TextureDesc textureDesc = TextureDesc.RenderTarget(TextureFormat.BGRA8Unorm, 64, 64, 1,
            "origin.color");
        TextureHandle target = device.CreateTexture(textureDesc).Value;
        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.BGRA8Unorm,
        };
        TextureViewHandle targetView = device.CreateTextureView(target, viewDesc).Value;
        ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool!.CreateEncoder().Value;

        // Made before the subsystem, so it outlives the subsystem's shutdown: the subsystem
        // keeps a mesh scene for each scene it draws and lets go of the scene's lists as it
        // shuts down.
        using Scene scene = new Scene("origin");
        using RenderSubsystem subsystem = new RenderSubsystem(device, 2, mount);
        subsystem.Init();

        // No shader compiler or pack on this machine: the renderer stays inert, nothing to
        // test.
        if (subsystem.Shaders == null)
        {
            return;
        }

        OriginProbe probe = new OriginProbe();
        subsystem.RegisterProvider(scene, probe);

        CameraOverride cameraOverride = new CameraOverride();
        cameraOverride.Camera.Position = new Float3(3.0f, 4.0f, 5.0f);
        cameraOverride.Camera.View = Float4x4.LookAtRH(new Float3(3, 4, 5), new Float3(0, 0, 0),
            new Float3(0, 1, 0));
        cameraOverride.Camera.Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f);

        subsystem.BeginRendering(encoder!, 0);
        subsystem.RenderScene(scene, targetView, TextureFormat.BGRA8Unorm, 64, 64, default,
            cameraOverride);
        subsystem.EndRendering();

        // The provider extracted, and the snapshot carried the view's position.
        Assert.True(probe.Asked);
        Assert.True(probe.HadOrigin);
        Assert.Equal(3.0f, probe.Origin.X);
        Assert.Equal(4.0f, probe.Origin.Y);
        Assert.Equal(5.0f, probe.Origin.Z);

        subsystem.Shutdown();
        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
        device.DestroyTextureView(ref targetView);
        device.DestroyTexture(ref target);
        device.Destroy();
        backend.Destroy();
    }

    /// A provider removed as its plugin unloads leaves every scene it was in; the others stay.
    [Fact]
    public void AProviderRemovedAsItsPluginUnloadsLeavesEverySceneItWasIn()
    {
        using NullDevice device = new NullDevice();
        using RenderSubsystem subsystem = new RenderSubsystem(device, 2, null);

        using Scene first = new Scene("first");
        using Scene second = new Scene("second");
        OriginProbe plugin = new OriginProbe();
        OriginProbe other = new OriginProbe();
        subsystem.RegisterProvider(first, plugin);
        subsystem.RegisterProvider(second, plugin);
        subsystem.RegisterProvider(first, other);
        subsystem.UnregisterProvider(plugin);
        Assert.False(subsystem.HasProvider(first, plugin));
        Assert.False(subsystem.HasProvider(second, plugin));

        // The others stay.
        Assert.True(subsystem.HasProvider(first, other));
    }

    /// Records what the snapshot said when it was asked to extract.
    private sealed class OriginProbe : IRenderDataProvider
    {
        public bool Asked { get; private set; }

        public bool HadOrigin { get; private set; }

        public Float3 Origin { get; private set; }

        public void ExtractRenderData(ExtractedScene snapshot)
        {
            Asked = true;
            HadOrigin = snapshot.HasViewOrigin;
            Origin = snapshot.ViewOrigin;
        }
    }
}
