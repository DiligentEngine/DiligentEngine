using System;
using Diligent.Core;
using Diligent.Graphics.Null;
using Diligent.Profiling;
using Diligent.RHI;

// NullSwapChain's fault hooks.
using Diligent.RHI.Null;
using Diligent.Shell;
using Diligent.Shell.Null;
using Xunit;

namespace Diligent.Graphics.Tests;

/// The render host over the null RHI and the null shell, with no GPU anywhere.
///
/// Headless is the point: device bring up, a window's frame begin and end, the frame in flight
/// ring, several windows in one frame, resize, and the skip paths are all questions about the
/// HOST's bookkeeping, and answering them on real hardware would say nothing more while making the
/// suite unrunnable on a machine without a GPU.
public class GraphicsHostTests
{
    [Fact]
    public void ADeviceComesUpOverTheNullBackend()
    {
        Assert.True(NullGraphics.CreateDevice().TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;

        Assert.NotNull(device.Raw);
        Assert.NotNull(device.GraphicsQueue);
        Assert.Equal(2u, device.FramesInFlight);
        Assert.Equal(0u, device.CurrentFrame);

        // What it runs on, as an About box names it.
        Assert.Equal("Null Device", device.AdapterName);
        Assert.Equal("Null", device.ApiName);
        Assert.Equal("Direct3D 12", GraphicsDevice.NameOf(DeviceType.DX12));
    }

    /// A frames-in-flight of zero would divide by zero on the first AdvanceFrame, so it is clamped
    /// to one rather than refused: asking for no pipelining is a coherent request, asking for a
    /// ring of length zero is not.
    [Fact]
    public void AZeroFrameRingIsClampedToOne()
    {
        Assert.True(NullGraphics.CreateDevice(0).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;

        Assert.Equal(1u, device.FramesInFlight);
        device.AdvanceFrame();

        // A ring of one never leaves slot zero.
        Assert.Equal(0u, device.CurrentFrame);
    }

    [Fact]
    public void AWindowRendersAndTheRingAdvances()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice(2).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;

        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;

        FrameContext frame0 = window.BeginFrame();
        Assert.True(frame0.Valid);
        Assert.Equal(0u, frame0.FrameIndex);
        Assert.Same(window, frame0.Window);
        Assert.NotNull(frame0.Encoder);
        Assert.True(frame0.BackbufferView.IsValid);
        window.EndFrame(ref frame0);
        device.AdvanceFrame();
        Assert.Equal(1u, device.CurrentFrame);

        // The next frame takes the next ring slot.
        FrameContext frame1 = window.BeginFrame();
        Assert.True(frame1.Valid);
        Assert.Equal(1u, frame1.FrameIndex);
        window.EndFrame(ref frame1);
        device.AdvanceFrame();

        // Wraps at two frames in flight.
        Assert.Equal(0u, device.CurrentFrame);

        // And the third wraps back to slot zero, which is where the fence wait that guards reuse
        // has to hold up.
        FrameContext frame2 = window.BeginFrame();
        Assert.True(frame2.Valid);
        Assert.Equal(0u, frame2.FrameIndex);
        window.EndFrame(ref frame2);
    }

    /// A window's swap chain asks for its sRGB or UNORM twin, and the frame hands the backbuffer's
    /// view in it alongside the plain one: that is what a UI blending encoded values draws through.
    [Fact]
    public void AFrameCarriesTheBackbuffersTwinView()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice(2).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;

        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;
        Assert.Equal(TextureFormats.SrgbTwin(window.Swap!.Format), window.Swap.AlternateViewFormat);

        FrameContext frame = window.BeginFrame();
        Assert.True(frame.Valid);
        Assert.True(frame.BackbufferAlternateView.IsValid);
        TextureViewDesc? described = device.Raw!.Describe(frame.BackbufferAlternateView);
        Assert.NotNull(described);
        Assert.Equal(TextureFormats.SrgbTwin(window.Swap.Format), described.Value.Format);

        // A view of the same backbuffer.
        Assert.Equal(frame.Backbuffer, device.Raw.TextureOf(frame.BackbufferAlternateView));
        window.EndFrame(ref frame);
    }

    /// Several windows are UNIFORM: they render in the same application frame at the same ring
    /// index, and the device advances once for all of them.
    [Fact]
    public void TwoWindowsRenderIndependentlyInOneFrame()
    {
        NullShell shell = new NullShell();
        Assert.True(shell.WindowManager.CreateWindow(WindowSettings.Create())
            .TryGetValue(out IWindow? second));

        Assert.True(NullGraphics.CreateDevice(2).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;

        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? a));
        using RenderWindow ownedA = a;
        Assert.True(device.CreateRenderWindow(second, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? b));
        using RenderWindow ownedB = b;

        FrameContext frameA = a.BeginFrame();
        FrameContext frameB = b.BeginFrame();
        Assert.True(frameA.Valid);
        Assert.True(frameB.Valid);

        // One ring index for the frame.
        Assert.Equal(frameB.FrameIndex, frameA.FrameIndex);
        Assert.NotSame(frameB.Window, frameA.Window);

        a.EndFrame(ref frameA);
        b.EndFrame(ref frameB);
        device.AdvanceFrame();

        // One advance for the whole frame.
        Assert.Equal(1u, device.CurrentFrame);
    }

    [Fact]
    public void SyncSizeRebuildsTheChainWhenTheWindowChanges()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice().TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;

        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;

        // Nothing has changed yet.
        Assert.False(window.SyncSize());

        ((NullWindow)shell.MainWindow!).Resize(1600, 900);

        // The change was picked up.
        Assert.True(window.SyncSize());
        Assert.Equal(1600u, window.Swap!.Width);
        Assert.Equal(900u, window.Swap.Height);

        // Stable again.
        Assert.False(window.SyncSize());
    }

    /// A frame describes the BACK BUFFER, not the live window.
    ///
    /// The two differ for exactly as long as a resize has not been synced, and every viewport and
    /// scissor downstream has to agree with the attachment actually being rendered into. Reporting
    /// the window's size instead puts them out of bounds, which on WebGPU drops the whole command
    /// buffer rather than the one call.
    [Fact]
    public void AFrameReportsTheBackbufferSizeNotTheWindowSize()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice().TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;

        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;

        uint oldWidth = window.Swap!.Width;
        uint oldHeight = window.Swap.Height;

        // Resized WITHOUT a SyncSize, so the chain is still at the old size.
        ((NullWindow)shell.MainWindow!).Resize(oldWidth + 320, oldHeight + 240);

        FrameContext frame = window.BeginFrame();
        Assert.True(frame.Valid);
        Assert.Equal(oldWidth, frame.Width);
        Assert.Equal(oldHeight, frame.Height);
        window.EndFrame(ref frame);
        device.AdvanceFrame();
    }

    /// A minimised window has no extent to render into, so the frame comes back invalid and ending
    /// it is a harmless no op: the caller skips the window and branches nowhere.
    [Fact]
    public void AMinimizedWindowYieldsAnInvalidFrame()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice().TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;

        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;

        ((NullWindow)shell.MainWindow!).SetMinimized(true);

        FrameContext frame = window.BeginFrame();
        Assert.False(frame.Valid);
        window.EndFrame(ref frame);
    }

    /// The desc follows the build config and the command line overrides it, so one binary can be
    /// debugged and measured without a rebuild.
    [Fact]
    public void ValidationFollowsTheBuildConfigAndTheCommandLineOverridesIt()
    {
        GraphicsDeviceDesc desc = GraphicsDeviceDesc.Create();
#if DEBUG

        // A dev build catches API misuse.
        Assert.True(desc.EnableValidation);
#else

        // An optimized build measures the real cost.
        Assert.False(desc.EnableValidation);
#endif
        bool configDefault = desc.EnableValidation;

        // No flag, and a null argument list: the default stands.
        string[] none = ["editor", "--vulkan"];
        Assert.Equal(configDefault, ValidationSelection.FromArguments(none, configDefault));
        Assert.Equal(configDefault, ValidationSelection.FromArguments(null, configDefault));

        string[] off = ["editor", "--no-gpu-validation"];
        Assert.False(ValidationSelection.FromArguments(off, true));
        string[] on = ["editor", "--gpu-validation"];
        Assert.True(ValidationSelection.FromArguments(on, false));

        // The last one given wins, and a longer argument sharing a prefix is not a match.
        string[] both = ["editor", "--gpu-validation", "--no-gpu-validation"];
        Assert.False(ValidationSelection.FromArguments(both, true));
        string[] prefix = ["editor", "--gpu-validation-extra"];
        Assert.False(ValidationSelection.FromArguments(prefix, false));
    }

    /// The one call every entry makes (the editor, the player, the samples): the player ignored
    /// --no-gpu-validation while the editor honoured it, so their frame times did not compare.
    [Fact]
    public void AnExecutablesDeviceTakesBothItsBackendAndItsValidationFlags()
    {
        string[] player = ["Diligent.Player", "--webgpu", "--no-gpu-validation"];
        GraphicsDeviceDesc desc = GraphicsDeviceDesc.FromArguments(player);
        Assert.Equal(BackendType.WebGPU, desc.Backend);
        Assert.False(desc.EnableValidation);

        string[] plain = ["Diligent.Player"];
        GraphicsDeviceDesc defaults = GraphicsDeviceDesc.FromArguments(plain);
        Assert.Equal(BackendType.Vulkan, defaults.Backend);

        // The config's.
        Assert.Equal(GraphicsDeviceDesc.Create().EnableValidation, defaults.EnableValidation);
    }

    /// The backend scan alongside it: it owns no argument but its own, and anything unrecognised
    /// leaves the fallback standing.
    [Fact]
    public void TheBackendComesFromTheCommandLineOrTheFallback()
    {
        string[] vulkan = ["editor", "--vk"];
        Assert.Equal(BackendType.Vulkan,
            BackendSelection.FromArguments(vulkan, BackendType.Null));
        string[] dx12 = ["editor", "--d3d12"];
        Assert.Equal(BackendType.DX12, BackendSelection.FromArguments(dx12, BackendType.Null));
        string[] webgpu = ["editor", "--wgpu"];
        Assert.Equal(BackendType.WebGPU, BackendSelection.FromArguments(webgpu, BackendType.Null));
        string[] none = ["editor", "--project", "Foo"];
        Assert.Equal(BackendType.Null, BackendSelection.FromArguments(none, BackendType.Null));
        Assert.Equal(BackendType.WebGPU,
            BackendSelection.FromArguments(null, BackendType.WebGPU));
    }

    /// A profiled frame start times the slot's fence and the image apart.
    [Fact]
    public void AProfiledFrameStartTimesTheSlotsFenceAndTheImageApart()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice(2).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;
        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;

        Profiler profiler = new Profiler();
        profiler.Arm();
        GlobalProfiler.Init(profiler);
        try
        {
            uint fences = 0;
            uint images = 0;

            // Three frames: the third reuses slot 0, so it waits that slot's fence.
            for (int n = 0; n < 3; n++)
            {
                profiler.BeginFrame();
                FrameContext frame = window.BeginFrame();
                Assert.True(frame.Valid);
                window.EndFrame(ref frame);
                device.AdvanceFrame();
                profiler.EndFrame();
                FrameRecord? record = profiler.LatestFrame;
                Assert.NotNull(record);
                foreach (ThreadFrame thread in record.Threads)
                {
                    foreach (ScopeEvent scopeEvent in thread.Scopes)
                    {
                        string name = profiler.NameOf(scopeEvent.Name);
                        fences += (name == "Render.Acquire.Fence") ? 1u : 0u;
                        images += (name == "Render.Acquire.Image") ? 1u : 0u;
                    }
                }
            }

            profiler.Disarm();

            // Every frame takes an image, and a slot used before waits its fence.
            Assert.Equal(3u, images);
            Assert.True((fences >= 1) && (fences <= 3));
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }

    /// A window that asks to pre-rotate, on a display that presents turned (a phone held
    /// landscape): the frame is the backbuffer, the window's size turned, and says the turn and
    /// the window's own size; the window is not made again for its backbuffer not matching its
    /// size. One that does not ask draws as the window stands.
    [Fact]
    public void APreRotatedWindowsFrameSaysItsTurnAndTheWindowsSize()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice(2).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;
        NullGraphics.SetDisplayTurn(device, ContentRotation.Quarter);
        ((NullWindow)shell.MainWindow!).Resize(2400, 1080);

        RenderWindowDesc desc = RenderWindowDesc.Create();
        desc.PreRotate = true;
        Assert.True(device.CreateRenderWindow(shell.MainWindow, desc)
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;

        // The window's size is what it was made at, turned or not.
        Assert.False(window.SyncSize());

        FrameContext frame = window.BeginFrame();
        Assert.True(frame.Valid);
        Assert.Equal(ContentRotation.Quarter, frame.PreRotation);
        Assert.Equal(1080u, frame.Width);
        Assert.Equal(2400u, frame.Height);
        Assert.Equal(2400u, frame.WindowWidth);
        Assert.Equal(1080u, frame.WindowHeight);
        window.EndFrame(ref frame);
        device.AdvanceFrame();

        // Turned upright: made again at the window's new size, still turned for the display.
        ((NullWindow)shell.MainWindow).Resize(1080, 2400);
        Assert.True(window.SyncSize());
        FrameContext upright = window.BeginFrame();
        Assert.True(upright.Valid);
        Assert.Equal(2400u, upright.Width);
        Assert.Equal(1080u, upright.WindowWidth);
        window.EndFrame(ref upright);
        device.AdvanceFrame();

        // A window that does not ask: drawn as it stands.
        Assert.True(device.CreateRenderWindow(shell.MainWindow, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? plainWindow));
        using RenderWindow ownedPlain = plainWindow;
        FrameContext plain = plainWindow.BeginFrame();
        Assert.True(plain.Valid);
        Assert.Equal(ContentRotation.None, plain.PreRotation);
        Assert.Equal(plain.WindowWidth, plain.Width);
        plainWindow.EndFrame(ref plain);
        device.AdvanceFrame();
    }

    /// Only a size change rebuilt the swap chain: one out of date at the window's size (a surface
    /// lost, a display change) failed every acquire, and the window stayed blank.
    [Fact]
    public void ASwapChainOutOfDateAtTheSameSizeIsMadeAgain()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice(2).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;
        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;
        NullSwapChain swap = Assert.IsType<NullSwapChain>(window.Swap);
        Assert.True(RenderOne(device, window));
        uint before = swap.Resizes;

        swap.NextAcquire = Result.Fail(ErrorCode.OutOfDate);

        // This frame is lost; the next makes it again, at the same size, and renders.
        Assert.False(RenderOne(device, window));
        Assert.True(RenderOne(device, window));
        Assert.Equal(before + 1, swap.Resizes);

        // Said by the present instead.
        swap.NextPresent = Result.Fail(ErrorCode.OutOfDate);
        Assert.True(RenderOne(device, window));
        Assert.True(RenderOne(device, window));
        Assert.Equal(before + 2, swap.Resizes);

        // Any other failure is not a reason to make it again.
        swap.NextAcquire = Result.Fail(ErrorCode.Unknown);
        Assert.False(RenderOne(device, window));
        Assert.True(RenderOne(device, window));
        Assert.Equal(before + 2, swap.Resizes);
    }

    /// SyncSize ignored Resize's result and took the new size as done: a failed rebuild was never
    /// tried again, and the window went on at a size its swap chain did not have.
    [Fact]
    public void ARebuildThatFailsKeepsTheOldChainAndIsTriedAgain()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice(2).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;
        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;
        NullSwapChain swap = Assert.IsType<NullSwapChain>(window.Swap);
        uint oldWidth = swap.Width;

        ((NullWindow)shell.MainWindow!).Resize(1600, 900);
        swap.NextResizeFails = true;

        // Failed: no resize happened, and the old chain stands.
        Assert.False(window.SyncSize());
        Assert.Equal(oldWidth, swap.Width);

        // The next frame tries again, succeeds, and renders.
        Assert.True(RenderOne(device, window));
        Assert.Equal(1600u, swap.Width);
    }

    /// A preference for vsync or an uncapped frame rate applies without a restart: the swap chain
    /// is made again in the new mode, and the window keeps rendering.
    [Fact]
    public void AWindowsPresentModeChangesAtOnceItsSwapChainMadeAgainInIt()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice(2).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;
        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;
        Assert.True(RenderOne(device, window));
        Assert.Equal(PresentMode.Fifo, window.PresentMode);

        Assert.True(window.SetPresentMode(PresentMode.Immediate));
        Assert.Equal(PresentMode.Immediate, window.PresentMode);
        NullSwapChain swap = Assert.IsType<NullSwapChain>(window.Swap);
        Assert.Equal(PresentMode.Immediate, swap.PresentMode);
        Assert.Equal(shell.MainWindow!.PixelWidth, swap.Width);
        Assert.True(RenderOne(device, window));

        // Marked, since a chain made again may land where the old one was.
        swap.NextResizeFails = true;
        Assert.True(window.SetPresentMode(PresentMode.Immediate));

        // The same mode again leaves the swap chain as it is.
        Assert.Same(swap, window.Swap);
        Assert.True(swap.NextResizeFails);
        swap.NextResizeFails = false;

        Assert.True(window.SetPresentMode(PresentMode.Fifo));
        Assert.Equal(PresentMode.Fifo,
            Assert.IsType<NullSwapChain>(window.Swap).PresentMode);
        Assert.True(RenderOne(device, window));
    }

    /// A surface without the mode (or a driver without tearing) refuses the swap chain: the window
    /// must not be left dark, so it is made again in its old mode.
    [Fact]
    public void APresentModeTheDeviceRefusesLeavesTheWindowInTheModeItHad()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice(2).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;
        NullDevice raw = Assert.IsType<NullDevice>(device.Raw);
        Assert.True(device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;

        raw.RefusePresentMode = true;
        raw.RefusedPresentMode = PresentMode.Immediate;
        Assert.False(window.SetPresentMode(PresentMode.Immediate));
        Assert.Equal(PresentMode.Fifo, window.PresentMode);
        Assert.NotNull(window.Swap);
        Assert.Equal(PresentMode.Fifo, Assert.IsType<NullSwapChain>(window.Swap).PresentMode);
        Assert.True(RenderOne(device, window));
    }

    /// No swap chain can be made for a window with no pixels, so the mode waits for the next frame
    /// that has some.
    [Fact]
    public void AMinimizedWindowTakesANewPresentModeWhenItIsShownAgain()
    {
        NullShell shell = new NullShell();
        Assert.True(NullGraphics.CreateDevice(2).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device;
        NullWindow native = (NullWindow)shell.MainWindow!;
        Assert.True(device.CreateRenderWindow(native, RenderWindowDesc.Create())
            .TryGetValue(out RenderWindow? window));
        using RenderWindow ownedWindow = window;
        uint width = native.Width;
        uint height = native.Height;

        native.Resize(0, 0);
        Assert.True(window.SetPresentMode(PresentMode.Mailbox));
        Assert.Equal(PresentMode.Mailbox, window.PresentMode);

        // Nothing to draw into yet.
        Assert.False(RenderOne(device, window));

        native.Resize(width, height);
        Assert.True(RenderOne(device, window));
        Assert.NotNull(window.Swap);
        Assert.Equal(PresentMode.Mailbox, Assert.IsType<NullSwapChain>(window.Swap).PresentMode);
    }

    [Fact]
    public void APresentModeIsFoundByItsNameAndNamedBack()
    {
        Assert.True(PresentModes.Find("vsync", out PresentMode vsync));
        Assert.Equal(PresentMode.Fifo, vsync);
        Assert.True(PresentModes.Find("mailbox", out PresentMode mailbox));
        Assert.Equal(PresentMode.Mailbox, mailbox);
        Assert.True(PresentModes.Find("immediate", out PresentMode immediate));
        Assert.Equal(PresentMode.Immediate, immediate);
        Assert.False(PresentModes.Find("uncapped", out _));

        // Names are kept as written.
        Assert.False(PresentModes.Find("VSync", out _));
        foreach (NamedPresentMode entry in PresentModes.Named)
        {
            Assert.Equal(entry.Name, PresentModes.Name(entry.Mode));
        }

        // Not offered by name.
        Assert.Equal("vsync", PresentModes.Name(PresentMode.FifoRelaxed));
    }

    /// One frame begun and ended; whether it rendered.
    private static bool RenderOne(GraphicsDevice device, RenderWindow window)
    {
        FrameContext frame = window.BeginFrame();
        bool valid = frame.Valid;
        window.EndFrame(ref frame);
        device.AdvanceFrame();
        return valid;
    }
}
