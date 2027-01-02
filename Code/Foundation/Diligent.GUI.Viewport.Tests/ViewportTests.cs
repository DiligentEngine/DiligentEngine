// Not Diligent.GUI.Viewport.Tests: that would make Diligent.GUI.Viewport a namespace beside the
// Viewport class it tests.

namespace Diligent.GUI.ViewportTests;

using System;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Graphics;
using Diligent.Graphics.Null;
using Diligent.RHI;
using Diligent.Shell.Null;
using Xunit;
using CoreMath = Diligent.Core.Math;

/// A null shell and device, the two VG shaders every draw needs, a host on them, and a 320 by 200
/// viewport in the main window's root (800 by 600), hosted.
internal sealed class ViewportBed : IDisposable
{
    public ViewportBed()
    {
        Shell = new NullShell();
        Device = NullGraphics.CreateDevice(2).Value;
        Vs = MakeModule(Device.Raw!);
        Fs = MakeModule(Device.Raw!);
        Main = Device.CreateRenderWindow(Shell.MainWindow!, RenderWindowDesc.Create()).Value;
        VgShaderSet shaders = new VgShaderSet
        {
            Vertex = Vs,
            Fragment = Fs,
        };

        Host = new GuiHost(Device, Shell, null, shaders);
        ((NullWindow)Shell.MainWindow!).Resize(800, 600);
        Root = new SceneRoot(Host.Context);
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Viewport = new Viewport();
        Viewport.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(320.0f);
            s.Height = LayoutLength.Px(200.0f);
        });

        Root.AddChild(Viewport);
        Host.AttachWindow(Main, Root);
        Viewport.HostIn(Host);
    }

    public NullShell Shell { get; }

    public GraphicsDevice Device { get; }

    public ShaderModuleHandle Vs { get; private set; }

    public ShaderModuleHandle Fs { get; private set; }

    public RenderWindow Main { get; }

    public GuiHost Host { get; }

    public SceneRoot Root { get; }

    /// Null once a test has disposed it.
    public Viewport? Viewport { get; set; }

    /// A module of four dummy bytes (the Null backend compiles nothing), the caller destroys.
    public static ShaderModuleHandle MakeModule(IDevice device)
    {
        ShaderModuleDesc desc = new ShaderModuleDesc
        {
            Code = new byte[4],
            EntryPoint = "main",
        };

        Result<ShaderModuleHandle> module = device.CreateShaderModule(desc);
        return module.IsOk ? module.Value : ShaderModuleHandle.Invalid;
    }

    /// One frame of the windows: the host's update, then each rendered, then the device's turn.
    public void Frame(RenderWindow first, RenderWindow? second = null)
    {
        Host.Update(1.0f / 60.0f);
        RenderWindow?[] windows = [first, second];
        foreach (RenderWindow? window in windows)
        {
            if (window == null)
            {
                continue;
            }

            FrameContext frame = window.BeginFrame();
            Assert.True(frame.Valid);
            Host.RenderWindow(ref frame);
            window.EndFrame(ref frame);
        }

        Device.AdvanceFrame();
    }

    public void Dispose()
    {
        // The viewport and root before the host (which holds the root, and with it the viewport,
        // until it goes), the host before the window it drew, the window before the device, the
        // device after the modules it made.
        Viewport?.Dispose();
        Root.Dispose();
        Host.Dispose();
        Main.Dispose();
        ShaderModuleHandle fs = Fs;
        Device.Raw!.DestroyShaderModule(ref fs);
        Fs = fs;
        ShaderModuleHandle vs = Vs;
        Device.Raw.DestroyShaderModule(ref vs);
        Vs = vs;
        Device.Dispose();
    }
}

/// The Viewport widget hosted on GuiHost, on the Null RHI backend and the null shell: bound to the
/// renderer of the window its node is in, its targets at the node's device pixels and its colour
/// target registered with that renderer, its drawing recorded on that window's frame (a clear when
/// it has none), bound again when its node moves to another window, and let go when it leaves;
/// what a game in a panel needs: a clear once outside drawing stops, the colour target's twin
/// view, hosted text input, and the pointer mapped into the content's own resolution.
public class ViewportHostingTests
{
    [Fact]
    public void BoundToItsWindowsRendererItsTargetsAtTheNodesDevicePixelsItsDrawingRecorded()
    {
        using ViewportBed bed = new ViewportBed();
        int renders = 0;
        bed.Viewport!.OnRender = (viewport, encoder, frameIndex) =>
        {
            renders++;
            Assert.True(viewport.IsReady);
        };

        bed.Frame(bed.Main);
        Assert.Equal(bed.Shell.MainWindow!.Id, bed.Viewport.WindowId);
        Assert.True(bed.Viewport.IsReady);
        Assert.Equal(320u, bed.Viewport.RenderWidth);
        Assert.Equal(200u, bed.Viewport.RenderHeight);

        // On the window's frame.
        Assert.Equal(1, renders);
        Assert.NotNull(bed.Viewport.Mouse);
        bed.Frame(bed.Main);

        // Live content: every frame.
        Assert.Equal(2, renders);

        // At twice the density, twice the pixels.
        bed.Host.UiScale = 2.0f;
        bed.Frame(bed.Main);
        Assert.Equal(640u, bed.Viewport.RenderWidth);
        Assert.Equal(400u, bed.Viewport.RenderHeight);
    }

    [Fact]
    public void WithNothingToDrawItClearsHiddenItRecordsNothing()
    {
        using ViewportBed bed = new ViewportBed();
        bed.Frame(bed.Main);

        // Cleared to its colour, sampled by the GUI.
        Assert.True(bed.Viewport!.IsReady);
        int renders = 0;
        bed.Viewport.OnRender = (viewport, encoder, frameIndex) => renders++;
        bed.Viewport.Visible = false;
        bed.Frame(bed.Main);
        Assert.Equal(0, renders);
    }

    [Fact]
    public void DrawnOutsideOnRenderItsPictureIsKeptMadeAgainItClearsUntilItIsDrawn()
    {
        using ViewportBed bed = new ViewportBed();
        bed.Frame(bed.Main);
        Assert.True(bed.Viewport!.IsReady);

        // Nothing defined yet: cleared, ready to sample.
        Assert.Equal(1u, bed.Viewport.ClearCount);
        Assert.Equal(ResourceState.ShaderRead, bed.Viewport.ColorState);
        bed.Frame(bed.Main);

        // What it holds is kept.
        Assert.Equal(1u, bed.Viewport.ClearCount);

        // A renderer with its own frame draws it, from the state it was in, and leaves it to
        // sample.
        bed.Viewport.ColorState = ResourceState.RenderTarget;
        bed.Viewport.ColorState = ResourceState.ShaderRead;
        bed.Frame(bed.Main);

        // Not cleared over.
        Assert.Equal(1u, bed.Viewport.ClearCount);

        // Made again at another size: undefined until something draws it.
        bed.Viewport.EditLayoutStyle(s => s.Width = LayoutLength.Px(400.0f));
        bed.Frame(bed.Main);
        Assert.Equal(400u, bed.Viewport.RenderWidth);
        Assert.Equal(2u, bed.Viewport.ClearCount);
    }

    [Fact]
    public void MovedToAnotherWindowItIsBoundThereTakenOutOfEveryWindowItLetsGo()
    {
        using ViewportBed bed = new ViewportBed();
        Result<Diligent.Shell.IWindow> second =
            bed.Shell.WindowManager.CreateWindow(Diligent.Shell.WindowSettings.Create());
        Assert.True(second.IsOk);
        using RenderWindow other =
            bed.Device.CreateRenderWindow(second.Value, RenderWindowDesc.Create()).Value;
        SceneRoot otherRoot = new SceneRoot(bed.Host.Context);
        bed.Host.AttachWindow(other, otherRoot);
        bed.Frame(bed.Main, other);
        Assert.Equal(bed.Shell.MainWindow!.Id, bed.Viewport!.WindowId);

        int renders = 0;
        bed.Viewport.OnRender = (viewport, encoder, frameIndex) => renders++;
        bed.Viewport.RemoveFromParent();

        // A panel floated into a window of its own.
        otherRoot.AddChild(bed.Viewport);
        bed.Frame(bed.Main, other);
        Assert.Equal(second.Value.Id, bed.Viewport.WindowId);

        // On the other window's frame only.
        Assert.Equal(1, renders);

        bed.Viewport.RemoveFromParent();
        bed.Frame(bed.Main, other);
        Assert.Equal(0u, bed.Viewport.WindowId);
        Assert.Equal(1, renders);
        bed.Host.DetachWindow(other);
    }

    /// Added in the port: a fixed resolution holds the targets at its size whatever the node's,
    /// is kept while nothing is bound, and OnResized hears each time the targets are made again;
    /// let go, the targets follow the node again.
    [Fact]
    public void AFixedResolutionHoldsTheTargetsAtItsSizeAndOnResizedHearsEachRemake()
    {
        using ViewportBed bed = new ViewportBed();
        int resizes = 0;
        uint lastWidth = 0;
        uint lastHeight = 0;
        bed.Viewport!.OnResized = (width, height) =>
        {
            resizes++;
            lastWidth = width;
            lastHeight = height;
        };

        // Not bound yet: the size kept, nothing made.
        bed.Viewport.SetFixedResolution(128, 64);
        Assert.Equal(128u, bed.Viewport.RenderWidth);
        Assert.Equal(64u, bed.Viewport.RenderHeight);
        Assert.False(bed.Viewport.IsReady);
        Assert.Equal(0, resizes);

        // Bound: made at its own size.
        bed.Frame(bed.Main);
        Assert.True(bed.Viewport.IsReady);
        Assert.Equal(1, resizes);
        Assert.Equal(128u, lastWidth);
        Assert.Equal(64u, lastHeight);
        TextureDesc? desc = bed.Device.Raw!.Describe(bed.Viewport.ColorTexture);
        Assert.NotNull(desc);
        Assert.Equal(128u, desc.Value.Width);
        Assert.Equal(64u, desc.Value.Height);

        // A capture copies it out.
        Assert.True(desc.Value.Usage.HasFlag(TextureUsage.CopySrc));

        // The node's pixels change, its own size does not.
        bed.Host.UiScale = 2.0f;
        bed.Frame(bed.Main);
        Assert.Equal(128u, bed.Viewport.RenderWidth);
        Assert.Equal(1, resizes);

        // The node's device pixels again, from its next placing.
        bed.Viewport.SetFixedResolution(0, 0);
        bed.Frame(bed.Main);
        Assert.Equal(640u, bed.Viewport.RenderWidth);
        Assert.Equal(400u, bed.Viewport.RenderHeight);
        Assert.Equal(2, resizes);
        Assert.Equal(640u, lastWidth);
    }

    /// Added in the port: the targets are made in the viewport's formats, RGBA16Float and
    /// Depth32Float by default, and made again when they change (and not when they do not).
    [Fact]
    public void NewFormatsMakeTheTargetsAgainInThem()
    {
        using ViewportBed bed = new ViewportBed();
        bed.Frame(bed.Main);
        Assert.Equal(TextureFormat.RGBA16Float, bed.Viewport!.ColorFormat);
        Assert.Equal(TextureFormat.Depth32Float, bed.Viewport.DepthFormat);
        Assert.Equal(
            TextureFormat.RGBA16Float,
            bed.Device.Raw!.Describe(bed.Viewport.ColorTexture)!.Value.Format);
        int resizes = 0;
        bed.Viewport.OnResized = (width, height) => resizes++;

        bed.Viewport.SetFormats(TextureFormat.RGBA8Unorm, TextureFormat.Depth24PlusStencil8);
        Assert.Equal(1, resizes);
        Assert.True(bed.Viewport.IsReady);
        Assert.Equal(TextureFormat.RGBA8Unorm, bed.Viewport.ColorFormat);
        Assert.Equal(TextureFormat.Depth24PlusStencil8, bed.Viewport.DepthFormat);
        Assert.Equal(
            TextureFormat.RGBA8Unorm,
            bed.Device.Raw.Describe(bed.Viewport.ColorTexture)!.Value.Format);

        // At the size it had.
        Assert.Equal(320u, bed.Viewport.RenderWidth);

        // The same: nothing made.
        bed.Viewport.SetFormats(TextureFormat.RGBA8Unorm, TextureFormat.Depth24PlusStencil8);
        Assert.Equal(1, resizes);
        bed.Frame(bed.Main);
        Assert.Equal(1, resizes);
    }

    /// Added in the port: a viewport that goes takes itself out of its host, so the host's next
    /// frame never reaches it (ASan read a freed one here).
    [Fact]
    public void AViewportThatGoesLeavesItsHost()
    {
        using ViewportBed bed = new ViewportBed();
        int renders = 0;
        bed.Viewport!.OnRender = (viewport, encoder, frameIndex) => renders++;
        bed.Frame(bed.Main);
        Assert.Equal(1, renders);
        bed.Viewport.RemoveFromParent();

        // WHERE THE BEEF DROPPED ITS LAST REFERENCE, which ran its destructor, the port disposes
        // it: either way it leaves the host, and the host's next frame never reaches it.
        bed.Viewport.Dispose();
        bed.Viewport = null;
        bed.Frame(bed.Main);
        Assert.Equal(1, renders);
    }

    /// Added in the port: the clear colour is authored (sRGB) and cleared with its linear value;
    /// alpha is coverage, not decoded.
    [Fact]
    public void TheClearColourIsAuthoredAndClearedWithItsLinearValue()
    {
        using Viewport viewport = new Viewport
        {
            ClearColor = new Color(0.5f, 0.25f, 1.0f, 0.75f),
        };

        ClearColor linear = viewport.LinearClearColor;
        Assert.True(CoreMath.Abs(linear.R - CoreMath.SrgbToLinear(0.5f)) < 1e-6f);
        Assert.True(CoreMath.Abs(linear.G - CoreMath.SrgbToLinear(0.25f)) < 1e-6f);
        Assert.True(CoreMath.Abs(linear.B - 1.0f) < 1e-6f);
        Assert.Equal(0.75f, linear.A);
    }

    [Fact]
    public void ItsInputMapsThroughTheFitItWasGivenAndTheSizeItRendersAt()
    {
        using ViewportBed bed = new ViewportBed();
        bed.Viewport!.SetFixedResolution(160, 160);
        bed.Frame(bed.Main);
        Diligent.Shell.InputSurface? surface = bed.Viewport.HostedSurface;
        Assert.NotNull(surface);
        Assert.Equal(FitMode.Stretch, surface.Fit.Mode);
        Assert.Equal(new Float2(160.0f, 160.0f), surface.Fit.ContentSize);
        Assert.Equal(320.0f, surface.Fit.Region.Width);
        bed.Viewport.FitMode = FitMode.Letterbox;
        bed.Frame(bed.Main);
        Assert.Equal(FitMode.Letterbox, surface.Fit.Mode);
    }

    [Fact]
    public void ContentDrawnOutsideThatStoppedIsClearedOnceOnRequestThenKept()
    {
        using ViewportBed bed = new ViewportBed();
        bed.Frame(bed.Main);
        Assert.Equal(1u, bed.Viewport!.ClearCount);

        // Drawn outside.
        bed.Viewport.ColorState = ResourceState.ShaderRead;
        bed.Viewport.ClearPicture();
        bed.Frame(bed.Main);
        Assert.Equal(2u, bed.Viewport.ClearCount);
        Assert.Equal(ResourceState.ShaderRead, bed.Viewport.ColorState);
        bed.Frame(bed.Main);

        // Kept.
        Assert.Equal(2u, bed.Viewport.ClearCount);
    }

    [Fact]
    public void AnSrgbTargetHasItsTwinViewAFloatOneHasNone()
    {
        using ViewportBed bed = new ViewportBed();
        bed.Frame(bed.Main);

        // RGBA16Float: no twin.
        Assert.False(bed.Viewport!.ColorAlternateView.IsValid);
        bed.Viewport.SetFormats(TextureFormat.RGBA8UnormSrgb, bed.Viewport.DepthFormat);
        bed.Frame(bed.Main);
        Assert.True(bed.Viewport.ColorAlternateView.IsValid);
    }

    [Fact]
    public void TheHostedContentsTextInputIsTheNodesThePointerMapsIntoTheContentsOwnResolution()
    {
        using ViewportBed bed = new ViewportBed();
        Assert.False(bed.Viewport!.WantsTextInput);
        bed.Viewport.SetHostedTextInputWanted(true);
        Assert.True(bed.Viewport.WantsTextInput);

        bed.Frame(bed.Main);
        Diligent.Shell.InputSurface? surface = bed.Viewport.HostedSurface;
        Assert.NotNull(surface);

        // The targets' own.
        Assert.True(Near(surface.Fit.ContentSize.X, 320.0f));
        bed.Viewport.SetContentResolution(1920, 1080, FitMode.Letterbox);
        bed.Frame(bed.Main);
        Assert.True(Near(surface.Fit.ContentSize.X, 1920.0f));
        Assert.True(Near(surface.Fit.ContentSize.Y, 1080.0f));
        Assert.Equal(FitMode.Letterbox, surface.Fit.Mode);

        // At a fixed resolution too: the region is the content's rectangle inside the drawn
        // targets. A tall screen in a wide node.
        bed.Viewport.SetFixedResolution(160, 200);
        bed.Viewport.FitMode = FitMode.Letterbox;
        bed.Frame(bed.Main);
        Rectangle region = surface.Fit.Region;
        Assert.Equal(FitMode.Stretch, surface.Fit.Mode);

        // The 160 by 200 targets drawn at 160 by 200, centred.
        Assert.True(Near(region.Width, 160.0f));

        // A 16:9 picture letterboxed across their width.
        Assert.True(Near(region.Height, 90.0f));
        Assert.True(Near(region.X, 80.0f));
    }

    private static bool Near(float a, float b) => CoreMath.Abs(a - b) < 1e-3f;
}
