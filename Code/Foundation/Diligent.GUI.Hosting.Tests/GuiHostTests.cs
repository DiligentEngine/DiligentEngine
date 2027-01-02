namespace Diligent.GUI.Hosting.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Graphics;
using Diligent.Graphics.Null;
using Diligent.RHI;
using Diligent.Shell.Null;
using Diligent.VG.SVG;
using Xunit;
using CoreMath = Diligent.Core.Math;

/// GuiHost on the Null RHI backend and the null shell: a window's root gets the window's size and
/// its own renderer; a root is drawn when it needs a frame and its last batch encoded again when
/// not; the baker serves every window's renderer and a detached window's forgets its bakes; a
/// window opened for a root through the application's opener, its events told by root, the root
/// under a screen point, and closed again. (The null shell injects no input: routing is checked by
/// the driven shell below.)
public class GuiHostTests
{
    [Fact]
    public void AWindowsRootTakesTheWindowsSizeAndARendererOfItsOwn()
    {
        using HostBed bed = new HostBed();
        SceneRoot root = bed.MakeRoot();
        bed.Host.AttachWindow(bed.Main, root);
        Assert.Equal(1, bed.Host.WindowCount);
        Assert.NotNull(bed.Host.RendererFor(bed.Main));
        Assert.Same(bed.Main, bed.Host.WindowFor(root));
        Diligent.Shell.IWindow window = bed.Shell.MainWindow!;
        Assert.True(HostingFixtures.Near(root.ViewportSize.X, window.Width));
        Assert.True(HostingFixtures.Near(root.ViewportSize.Y, window.Height));

        // Its skins bake.
        Assert.Same(bed.Host.Baker, bed.Host.Context.PictureBaker);

        // A resized window resizes its root.
        bed.MainWindow.Resize(640, 360);
        bed.Frame(bed.Main);
        Assert.True(HostingFixtures.Near(root.ViewportSize.X, 640.0f));
        Assert.True(HostingFixtures.Near(root.ViewportSize.Y, 360.0f));
    }

    [Fact]
    public void AWindowsMultisampledTargetsFollowTheBackbufferEachFrameDrawsIntoNotTheWindowAndNeverWait()
    {
        using HostBed bed = new HostBed();
        SceneRoot root = bed.MakeRoot();
        bed.Host.AttachWindow(bed.Main, root);
        bed.Frame(bed.Main);

        // The null device takes the multisampled pass.
        Assert.NotNull(bed.Host.PassTargetsFor(bed.Main));
        uint width = bed.Main.Swap!.Width;
        uint height = bed.Main.Swap.Height;
        Assert.True(bed.Host.PassTargetsFor(bed.Main)!.Matches(width, height));

        // Resized, the swapchain not yet (a live resize: the backbuffer lags the window). The
        // frame draws at the backbuffer's size, the targets with it.
        bed.MainWindow.Resize(640, 360);
        bed.Frame(bed.Main);
        Assert.Equal(width, bed.Main.Swap.Width);
        Assert.True(bed.Host.PassTargetsFor(bed.Main)!.Matches(width, height));

        // Nothing replaced.
        Assert.Equal(0, bed.Host.RetiredTargetsFor(bed.Main));

        // The swapchain catches up: new targets at its size, made without waiting for the GPU; the
        // old kept while the frames in flight (two) may still draw into them.
        Assert.True(bed.Main.SyncSize());
        bed.Frame(bed.Main);
        Assert.NotNull(bed.Host.PassTargetsFor(bed.Main));
        Assert.True(bed.Host.PassTargetsFor(bed.Main)!.Matches(640, 360));
        Assert.Equal(1, bed.Host.RetiredTargetsFor(bed.Main));
        bed.Frame(bed.Main);
        Assert.Equal(1, bed.Host.RetiredTargetsFor(bed.Main));
        bed.Frame(bed.Main);
        Assert.Equal(0, bed.Host.RetiredTargetsFor(bed.Main));
    }

    [Fact]
    public void SizePanesGivesTheRootsAResizedWindowsSizeBeforeTheFramesUpdate()
    {
        using HostBed bed = new HostBed();
        SceneRoot root = bed.MakeRoot();
        bed.Host.AttachWindow(bed.Main, root);
        bed.Frame(bed.Main);
        bed.MainWindow.Resize(700, 420);

        // An application's layout of its panes.
        bed.Host.SetPaneRegion(root, new Rectangle(0.0f, 0.0f, 500.0f, 420.0f));

        // What it lays out from is this frame's, not the last's.
        bed.Host.SizePanes();
        Assert.True(HostingFixtures.Near(root.ViewportSize.X, 500.0f));
        Assert.True(HostingFixtures.Near(root.ViewportSize.Y, 420.0f));
        ulong drawn = bed.Host.FramesDrawn;
        bed.Frame(bed.Main);

        // The new size is drawn.
        Assert.Equal(drawn + 1, bed.Host.FramesDrawn);
    }

    [Fact]
    public void ARootDrawsWhenItNeedsAFrameElseItsWindowEncodesTheLastBatchAgain()
    {
        using HostBed bed = new HostBed();
        SceneRoot root = bed.MakeRoot();
        Panel panel = new Panel();
        root.AddChild(panel);
        bed.Host.AttachWindow(bed.Main, root);
        bed.Frame(bed.Main);
        Assert.Equal(1ul, bed.Host.FramesDrawn);

        // Nothing changed.
        bed.Frame(bed.Main);
        Assert.Equal(1ul, bed.Host.FramesDrawn);
        Assert.Equal(1ul, bed.Host.FramesReused);

        // Something did.
        panel.Invalidate();
        bed.Frame(bed.Main);
        Assert.Equal(2ul, bed.Host.FramesDrawn);
    }

    [Fact]
    public void TheBakerServesEveryWindowAndADetachedWindowsRendererForgetsItsBakes()
    {
        using HostBed bed = new HostBed();
        Result<Diligent.Shell.IWindow> second =
            bed.Shell.WindowManager.CreateWindow(Diligent.Shell.WindowSettings.Create());
        Assert.True(second.IsOk);
        using RenderWindow other =
            bed.Device.CreateRenderWindow(second.Value, RenderWindowDesc.Create()).Value;
        SceneRoot mainRoot = bed.MakeRoot();
        SceneRoot otherRoot = bed.MakeRoot();
        bed.Host.AttachWindow(bed.Main, mainRoot);
        bed.Host.AttachWindow(other, otherRoot);
        Assert.Equal(2, bed.Host.WindowCount);
        Assert.NotNull(bed.Host.Baker);

        SVGDocument? document = HostingFixtures.LoadPicture(HostingFixtures.SquarePicture);
        Assert.NotNull(document);

        // Queued.
        Assert.Null(bed.Host.Baker.Baked(document, 16, 16));
        bed.Frame(bed.Main, other);
        Diligent.Image.ImageData? key = bed.Host.Baker.Baked(document, 16, 16);
        Assert.NotNull(key);
        Assert.True(bed.Host.RendererFor(bed.Main)!.IsExternalTextureRegistered(key));
        Assert.True(bed.Host.RendererFor(other)!.IsExternalTextureRegistered(key));

        Diligent.VG.Renderer.VGRenderer gone = bed.Host.RendererFor(other)!;
        bed.Host.DetachWindow(other);

        // WHERE THE BEEF COUNTED THE ROOT'S REFERENCES to show it was let go at once rather than
        // when the window goes, there is no count: that the host no longer holds it is the same
        // sentence, and the renderer forgetting its bakes is the other half.
        Assert.Equal(1, bed.Host.WindowCount);
        Assert.Null(bed.Host.WindowFor(otherRoot));

        // The payload lives until its window goes.
        Assert.False(gone.IsExternalTextureRegistered(key));
        Assert.True(bed.Host.RendererFor(bed.Main)!.IsExternalTextureRegistered(key));
        bed.Frame(bed.Main);
    }

    [Fact]
    public void AnOffscreenTargetDrawsARootAtItsOwnSizeTimedAndReadsItBack()
    {
        using HostBed bed = new HostBed();
        SceneRoot root = bed.MakeRoot();
        Panel panel = new Panel();
        root.AddChild(panel);
        using GuiOffscreen offscreen = new GuiOffscreen(bed.Host, 320, 200);
        Assert.True(offscreen.IsReady);
        Diligent.Image.Image picture = new Diligent.Image.Image();
        string folder = "scratch_gui_hosting";
        _ = Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "offscreen.png");
        try
        {
            Assert.True(offscreen.Picture(root, path, picture, out GuiOffscreen.Times times));
            Assert.True(File.Exists(path));
            Assert.True(HostingFixtures.Near(root.ViewportSize.X, 320.0f));
            Assert.True(HostingFixtures.Near(root.ViewportSize.Y, 200.0f));
            Assert.Equal(320u, picture.Width);
            Assert.Equal(200u, picture.Height);
            Assert.True(times.Draw >= 0.0);
            Assert.True(times.Gpu >= 0.0);

            // A frame of the root's, counted as a window's are.
            Assert.Equal(1u, root.LastFrameStats.FramesDrawn);

            // Again, nothing read back or written.
            Assert.True(offscreen.Draw(root));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void APaneIsAnotherRootOverARegionOfAWindowLaidOutAtItsSize()
    {
        using HostBed bed = new HostBed();
        bed.MainWindow.Resize(800, 600);
        SceneRoot root = bed.MakeRoot();
        SceneRoot pane = bed.MakeRoot();
        bed.Host.AttachWindow(bed.Main, root);
        bed.Host.SetPaneRegion(root, new Rectangle(0.0f, 0.0f, 600.0f, 600.0f));
        bed.Host.AddPane(bed.Main, pane, new Rectangle(600.0f, 0.0f, 200.0f, 600.0f));
        bed.Frame(bed.Main);
        Assert.True(HostingFixtures.Near(root.ViewportSize.X, 600.0f));
        Assert.True(HostingFixtures.Near(pane.ViewportSize.X, 200.0f));
        Assert.True(HostingFixtures.Near(pane.ViewportSize.Y, 600.0f));
        Assert.Same(bed.Main, bed.Host.WindowFor(pane));
        Assert.True(HostingFixtures.Near(bed.Host.PaneArea(pane).X, 600.0f));
        ulong drawn = bed.Host.FramesDrawn;
        bool overlaid = false;
        bed.Host.SetOverlay((overWindow, overContext) => overlaid = true);

        // The pane widened.
        bed.Host.SetPaneRegion(pane, new Rectangle(560.0f, 0.0f, 240.0f, 600.0f));
        bed.Host.SetPaneRegion(root, new Rectangle(0.0f, 0.0f, 560.0f, 600.0f));
        bed.Frame(bed.Main);
        Assert.Equal(drawn + 1, bed.Host.FramesDrawn);
        Assert.True(overlaid);
        Assert.True(HostingFixtures.Near(pane.ViewportSize.X, 240.0f));
        ulong before = bed.Host.FramesDrawn;

        // The same again, as a host's layout does each frame.
        bed.Host.SetPaneRegion(pane, new Rectangle(560.0f, 0.0f, 240.0f, 600.0f));
        bed.Frame(bed.Main);

        // Nothing to draw.
        Assert.Equal(before, bed.Host.FramesDrawn);
        bed.Host.RemovePane(pane);
        Assert.Null(bed.Host.WindowFor(pane));
        Assert.Same(bed.Main, bed.Host.WindowFor(root));
    }

    [Fact]
    public void AWindowOpenedForARootItsEventsToldByItsRootTheRootUnderAScreenPointClosedAgain()
    {
        using HostBed bed = new HostBed();
        SceneRoot mainRoot = bed.MakeRoot();
        bed.Host.AttachWindow(bed.Main, mainRoot);
        Assert.False(bed.Host.CanOpenWindows);
        SceneRoot stray = bed.MakeRoot();

        // No opener, no window.
        Assert.Null(bed.Host.OpenWindow(stray, Diligent.Shell.WindowSettings.Create()));

        NullWindowManager windows = bed.Windows;
        List<RenderWindow> opened = [];
        int closed = 0;
        GuiHost.WindowOpener opener = new GuiHost.WindowOpener
        {
            Open = asked =>
            {
                Result<Diligent.Shell.IWindow> made = windows.CreateWindow(asked);
                if (made.IsError)
                {
                    return null;
                }

                RenderWindow rendered =
                    bed.Device.CreateRenderWindow(made.Value, RenderWindowDesc.Create()).Value;
                opened.Add(rendered);
                return rendered;
            },

            Close = closing =>
            {
                closed++;
                windows.DestroyWindow(closing.Window);
            },
        };

        bed.Host.SetWindowOpener(opener);
        Assert.True(bed.Host.CanOpenWindows);

        // The null shell is no Wayland.
        Assert.True(bed.Host.PlacesWindows);

        Diligent.Shell.WindowSettings settings = Diligent.Shell.WindowSettings.Create();
        settings = settings with
        {
            Positioned = true,
            X = 1500,
            Y = 100,
            Width = 300,
            Height = 200,
        };

        SceneRoot second = bed.MakeRoot();
        RenderWindow? window = bed.Host.OpenWindow(second, settings);
        Assert.NotNull(window);
        Assert.Equal(2, bed.Host.WindowCount);
        Assert.Same(window, bed.Host.WindowFor(second));
        bed.Frame(bed.Main, window);
        Assert.True(HostingFixtures.Near(second.ViewportSize.X, 300.0f));

        // Where each root is on the screen.
        Assert.Same(
            second, bed.Host.RootAt(new Float2(1550.0f, 150.0f), out Float2 local));
        Assert.True(HostingFixtures.Near(local.X, 50.0f));
        Assert.True(HostingFixtures.Near(local.Y, 50.0f));
        Assert.Same(mainRoot, bed.Host.RootAt(new Float2(10.0f, 10.0f)));
        Assert.Null(bed.Host.RootAt(new Float2(-50.0f, -50.0f)));
        Assert.True(bed.Host.ToScreen(second, new Float2(5.0f, 6.0f), out Float2 screen));
        Assert.True(HostingFixtures.Near(screen.X, 1505.0f));
        Assert.True(HostingFixtures.Near(screen.Y, 106.0f));

        // The same, as its GUI's drags ask it.
        IRootPlaces? places = bed.Host.Context.RootPlaces;
        Assert.NotNull(places);
        Assert.Same(
            second.EventDispatcher,
            places.DispatcherAt(new Float2(1550.0f, 150.0f), out local));
        Assert.True(places.ToScreen(second.EventDispatcher, new Float2(5.0f, 6.0f), out screen));
        Assert.True(HostingFixtures.Near(screen.X, 1505.0f));

        // Overlapping, the window focused last is on top.
        window.Window.SetPosition(5, 5);
        windows.PostEvent(
            EventOf(Diligent.Shell.WindowEventType.FocusGained, window.Window.Id));
        bed.Frame(bed.Main, window);
        windows.ClearEvents();
        Assert.Same(second, bed.Host.RootAt(new Float2(50.0f, 50.0f)));
        windows.PostEvent(
            EventOf(Diligent.Shell.WindowEventType.FocusGained, bed.Main.Window.Id));
        bed.Frame(bed.Main, window);
        windows.ClearEvents();
        Assert.Same(mainRoot, bed.Host.RootAt(new Float2(50.0f, 50.0f)));

        // Its events, told by its root; a close asked for closes nothing by itself.
        List<Diligent.Shell.WindowEvent> told = [];
        SceneRoot? toldRoot = null;
        int alsoTold = 0;
        _ = bed.Host.AddWindowEventListener((byRoot, happened) =>
        {
            toldRoot = byRoot;
            told.Add(happened);
        });

        uint also = bed.Host.AddWindowEventListener((byRoot, happened) => alsoTold++);
        windows.PostEvent(
            EventOf(Diligent.Shell.WindowEventType.Moved, window.Window.Id, 40, 30));
        windows.PostEvent(
            EventOf(Diligent.Shell.WindowEventType.CloseRequested, window.Window.Id));

        // No window of its own.
        windows.PostEvent(EventOf(Diligent.Shell.WindowEventType.Moved, 999));
        bed.Frame(bed.Main, window);
        windows.ClearEvents();
        Assert.Equal(2, told.Count);
        Assert.Same(second, toldRoot);
        Assert.Equal(Diligent.Shell.WindowEventType.Moved, told[0].Type);
        Assert.Equal(40, told[0].X);
        Assert.Equal(Diligent.Shell.WindowEventType.CloseRequested, told[1].Type);

        // Every listener is told.
        Assert.Equal(2, alsoTold);
        Assert.Equal(2, bed.Host.WindowCount);
        bed.Host.RemoveWindowEventListener(also);
        windows.PostEvent(
            EventOf(Diligent.Shell.WindowEventType.FocusLost, window.Window.Id));
        bed.Frame(bed.Main, window);
        windows.ClearEvents();
        Assert.Equal(3, told.Count);

        // Removed: told no more.
        Assert.Equal(2, alsoTold);

        // One removed by another while they are told is told no more, that time included.
        int laterTold = 0;
        uint later = 0;
        _ = bed.Host.AddWindowEventListener(
            (byRoot, happened) => bed.Host.RemoveWindowEventListener(later));
        later = bed.Host.AddWindowEventListener((byRoot, happened) => laterTold++);
        windows.PostEvent(
            EventOf(Diligent.Shell.WindowEventType.FocusLost, window.Window.Id));
        bed.Frame(bed.Main, window);
        windows.ClearEvents();
        Assert.Equal(4, told.Count);
        Assert.Equal(0, laterTold);

        // Where the shell's windows hold no place (Wayland), nothing is said of where roots are.
        windows.SetCapabilities(new Diligent.Shell.WindowCapabilities(true, false));
        Assert.False(bed.Host.PlacesWindows);
        Assert.Null(bed.Host.RootAt(new Float2(50.0f, 50.0f)));
        Assert.False(bed.Host.ToScreen(second, new Float2(5.0f, 6.0f), out screen));
        Assert.True(bed.Host.CanOpenWindows);

        // Where it opens no window beside the main one (the web), the host opens none.
        windows.SetCapabilities(new Diligent.Shell.WindowCapabilities(false, false));
        Assert.False(bed.Host.CanOpenWindows);
        SceneRoot refused = bed.MakeRoot();
        Assert.Null(bed.Host.OpenWindow(refused, settings));
        windows.SetCapabilities(new Diligent.Shell.WindowCapabilities(true, true));

        bed.Host.CloseWindow(second);
        Assert.Equal(1, closed);
        Assert.Equal(1, bed.Host.WindowCount);
        Assert.Null(bed.Host.WindowFor(second));
        Assert.Same(mainRoot, bed.Host.RootAt(new Float2(50.0f, 50.0f)));
        bed.Frame(bed.Main);
        foreach (RenderWindow made in opened)
        {
            made.Dispose();
        }
    }

    [Fact]
    public void TheReleaseOfAPressReachesItsWindowThoughThePointerIsOverNoWindowWithOthersOpen()
    {
        DrivenShell shell = new DrivenShell();
        using GraphicsDevice device = NullGraphics.CreateDevice(2).Value;
        ShaderModuleHandle vs = HostingFixtures.MakeModule(device.Raw!);
        ShaderModuleHandle fs = HostingFixtures.MakeModule(device.Raw!);
        {
            using RenderWindow main =
                device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create()).Value;
            NullWindowManager windows = (NullWindowManager)shell.WindowManager;
            Diligent.Shell.WindowSettings settings =
                Diligent.Shell.WindowSettings.Create() with
                {
                    Width = 200,
                    Height = 150,
                };

            using RenderWindow other = device.CreateRenderWindow(
                windows.CreateWindow(settings).Value, RenderWindowDesc.Create()).Value;
            VgShaderSet shaders = new VgShaderSet
            {
                Vertex = vs,
                Fragment = fs,
            };

            using GuiHost host = new GuiHost(device, shell, null, shaders);
            SceneRoot mainRoot = new SceneRoot(host.Context);
            SceneRoot otherRoot = new SceneRoot(host.Context);
            Panel panel = new Panel();
            panel.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(100.0f);
                s.Height = LayoutLength.Px(100.0f);
            });

            mainRoot.AddChild(panel);
            int downs = 0;
            int ups = 0;
            _ = panel.AddEventListener(EventType.MouseDown, e => downs++);
            _ = panel.AddEventListener(EventType.MouseUp, e => ups++);
            host.AttachWindow(main, mainRoot);
            host.AttachWindow(other, otherRoot);
            DrivenMouse mouse = shell.DrivenDevices.Driven;
            void Frame(uint hover, float x, float y, bool down, bool edge)
            {
                shell.DrivenDevices.Hover = hover;
                mouse.Window = hover;
                mouse.PointerX = x;
                mouse.PointerY = y;
                mouse.Pressed = edge && down;
                mouse.Released = edge && !down;
                mouse.Down = down;
                host.Update(1.0f / 60.0f);
                device.AdvanceFrame();
            }

            uint mainId = main.Window.Id;

            // Laid out, the pointer over the panel.
            Frame(mainId, 50.0f, 50.0f, false, false);

            // Pressed on it.
            Frame(mainId, 50.0f, 50.0f, true, true);
            Assert.Equal(1, downs);

            // Dragged off every window.
            Frame(0, 900.0f, 50.0f, true, false);

            // Let go there.
            Frame(0, 900.0f, 50.0f, false, true);
            Assert.Equal(1, ups);
            host.DetachWindow(other);
            host.DetachWindow(main);
        }

        device.Raw!.DestroyShaderModule(ref fs);
        device.Raw.DestroyShaderModule(ref vs);
    }

    /// A floating window whose content closes it on a press, as a close button does: the window is
    /// still there while the press is routed, and closed once it has been, in the same frame.
    [Fact]
    public void AWindowClosedByAPressInsideItClosesOnceThePressIsRouted()
    {
        DrivenShell shell = new DrivenShell();
        using GraphicsDevice device = NullGraphics.CreateDevice(2).Value;
        ShaderModuleHandle vs = HostingFixtures.MakeModule(device.Raw!);
        ShaderModuleHandle fs = HostingFixtures.MakeModule(device.Raw!);
        List<RenderWindow> opened = [];
        {
            NullWindowManager windows = (NullWindowManager)shell.WindowManager;
            VgShaderSet shaders = new VgShaderSet
            {
                Vertex = vs,
                Fragment = fs,
            };

            using GuiHost host = new GuiHost(device, shell, null, shaders);
            int closed = 0;
            GuiHost.WindowOpener opener = new GuiHost.WindowOpener
            {
                Open = asked =>
                {
                    Result<Diligent.Shell.IWindow> made = windows.CreateWindow(asked);
                    if (made.IsError)
                    {
                        return null;
                    }

                    RenderWindow rendered =
                        device.CreateRenderWindow(made.Value, RenderWindowDesc.Create()).Value;
                    opened.Add(rendered);
                    return rendered;
                },

                Close = closing =>
                {
                    closed++;
                    windows.DestroyWindow(closing.Window);
                },
            };

            host.SetWindowOpener(opener);

            SceneRoot floating = new SceneRoot(host.Context);
            Panel button = new Panel();
            button.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(100.0f);
                s.Height = LayoutLength.Px(100.0f);
            });

            floating.AddChild(button);
            int presses = 0;
            bool openWhilePressed = false;
            _ = button.AddEventListener(EventType.MouseDown, e =>
            {
                presses++;
                host.CloseWindow(floating);
                openWhilePressed = host.WindowFor(floating) != null;
            });

            Diligent.Shell.WindowSettings settings =
                Diligent.Shell.WindowSettings.Create() with
                {
                    Width = 200,
                    Height = 150,
                };

            RenderWindow? window = host.OpenWindow(floating, settings);
            Assert.NotNull(window);
            uint id = window.Window.Id;
            DrivenMouse mouse = shell.DrivenDevices.Driven;
            void Frame(float x, float y, bool down, bool edge)
            {
                shell.DrivenDevices.Hover = id;
                mouse.Window = id;
                mouse.PointerX = x;
                mouse.PointerY = y;
                mouse.Pressed = edge && down;
                mouse.Released = edge && !down;
                mouse.Down = down;
                host.Update(1.0f / 60.0f);
                device.AdvanceFrame();
            }

            // Laid out, the pointer over the button.
            Frame(50.0f, 50.0f, false, false);

            // Pressed: the handler closes the window it is in.
            Frame(50.0f, 50.0f, true, true);
            Assert.Equal(1, presses);
            Assert.True(openWhilePressed, "still there while the press was routed");
            Assert.Equal(1, closed);
            Assert.Null(host.WindowFor(floating));
            Assert.Equal(0, host.WindowCount);
        }

        foreach (RenderWindow made in opened)
        {
            made.Dispose();
        }

        device.Raw!.DestroyShaderModule(ref fs);
        device.Raw.DestroyShaderModule(ref vs);
    }

    [Fact]
    public void OnAScaledDisplayTheGuiFillsTheWindowsPixelsAndThePointerInWindowUnitsLandsWhereItShows()
    {
        DrivenShell shell = new DrivenShell();

        // 175%: the OS counts the window in units, each 1.75 pixels (a 4K screen's 3840 is 2194
        // units).
        NullWindow window = (NullWindow)shell.MainWindow!;
        window.Resize(800, 600);
        window.SetPixelDensity(1.75f);
        using GraphicsDevice device = NullGraphics.CreateDevice(2).Value;
        ShaderModuleHandle vs = HostingFixtures.MakeModule(device.Raw!);
        ShaderModuleHandle fs = HostingFixtures.MakeModule(device.Raw!);
        {
            using RenderWindow main =
                device.CreateRenderWindow(window, RenderWindowDesc.Create()).Value;
            Assert.Equal(1400u, main.Swap!.Width);
            Assert.Equal(1050u, main.Swap.Height);
            VgShaderSet shaders = new VgShaderSet
            {
                Vertex = vs,
                Fragment = fs,
            };

            using GuiHost host = new GuiHost(device, shell, null, shaders);
            SceneRoot root = new SceneRoot(host.Context);

            // A panel in the bottom right quarter of what the root lays out.
            Panel panel = new Panel();
            panel.EditLayoutStyle(s =>
            {
                s.Placement = Position.Absolute;
                s.Left = LayoutLength.Px(1050.0f);
                s.Top = LayoutLength.Px(787.0f);
                s.Width = LayoutLength.Px(350.0f);
                s.Height = LayoutLength.Px(263.0f);
            });

            root.AddChild(panel);
            int downs = 0;
            _ = panel.AddEventListener(EventType.MouseDown, e => downs++);
            host.AttachWindow(main, root);
            Assert.True(
                CoreMath.Abs(root.ViewportSize.X - 1400.0f) < 0.01f,
                "all of it, not the 800 units' corner");
            Assert.True(CoreMath.Abs(root.ViewportSize.Y - 1050.0f) < 0.01f);
            DrivenMouse mouse = shell.DrivenDevices.Driven;
            uint id = main.Window.Id;
            void Frame(float x, float y, bool down, bool edge)
            {
                shell.DrivenDevices.Hover = id;
                mouse.Window = id;
                mouse.PointerX = x;
                mouse.PointerY = y;
                mouse.Pressed = edge && down;
                mouse.Released = edge && !down;
                mouse.Down = down;
                host.Update(1.0f / 60.0f);
                device.AdvanceFrame();
            }

            // The pointer at (700, 525) units is (1225, 919) pixels: on the panel.
            Frame(700.0f, 525.0f, false, false);
            Frame(700.0f, 525.0f, true, true);
            Assert.Equal(1, downs);
            Frame(700.0f, 525.0f, false, true);

            // At (500, 400) units it is (875, 700) pixels: above and left of it, though in units
            // the panel's own numbers would have held it.
            Frame(500.0f, 400.0f, false, false);
            Frame(500.0f, 400.0f, true, true);
            Assert.Equal(1, downs);
            host.DetachWindow(main);
        }

        device.Raw!.DestroyShaderModule(ref fs);
        device.Raw.DestroyShaderModule(ref vs);
    }

    /// Added in the port: content a node shows from outside the GUI is bound to the renderer of
    /// the window its node is in, placed over the node, recorded on that window's frames, and let
    /// go when the window goes.
    [Fact]
    public void HostedContentIsBoundToItsNodesWindowPlacedOverTheNodeRecordedAndLetGoWithTheWindow()
    {
        using HostBed bed = new HostBed();
        SceneRoot root = bed.MakeRoot();
        Panel panel = new Panel();
        panel.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(50.0f);
        });

        root.AddChild(panel);
        RecordingContent content = new RecordingContent
        {
            Shown = panel,
        };

        bed.Host.AddContent(content);

        // Twice: still once.
        bed.Host.AddContent(content);
        bed.Frame(bed.Main);

        // Its node is in no window yet.
        Assert.Equal(0, content.Binds);

        bed.Host.AttachWindow(bed.Main, root);
        bed.Frame(bed.Main);
        Assert.Equal(1, content.Binds);
        Assert.Same(bed.Host.RendererFor(bed.Main), content.BoundRenderer);
        Assert.Equal(bed.Main.Window.Id, content.BoundWindow);
        Assert.True(HostingFixtures.Near(content.Placed.Width, 100.0f));
        Assert.True(HostingFixtures.Near(content.Placed.Height, 50.0f));
        Assert.True(HostingFixtures.Near(content.PlacedWindow.X, bed.Main.Window.Width));
        Assert.True(HostingFixtures.Near(content.PlacedWindow.Y, bed.Main.Window.Height));
        Assert.Equal(1, content.Records);
        bed.Frame(bed.Main);

        // The same window: bound once.
        Assert.Equal(1, content.Binds);

        // Each of its window's frames.
        Assert.Equal(2, content.Records);

        // Its window goes: it lets the window's renderer go.
        bed.Host.DetachWindow(bed.Main);
        Assert.Equal(2, content.Binds);
        Assert.Null(content.BoundRenderer);
        Assert.Equal(0u, content.BoundWindow);
        bed.Host.RemoveContent(content);

        // Already let go: told nothing more.
        Assert.Equal(2, content.Binds);
    }

    /// Added in the port: what changes as content is placed (after the panes were asked whether
    /// they need a frame) is drawn that frame, never left to a reused batch that may show what the
    /// content just freed.
    [Fact]
    public void ContentThatChangesAsItIsPlacedIsDrawnThatFrameNotReused()
    {
        using HostBed bed = new HostBed();
        SceneRoot root = bed.MakeRoot();
        Panel panel = new Panel();
        root.AddChild(panel);
        RecordingContent content = new RecordingContent
        {
            Shown = panel,
        };

        bed.Host.AddContent(content);
        bed.Host.AttachWindow(bed.Main, root);
        bed.Frame(bed.Main);
        bed.Frame(bed.Main);
        ulong drawn = bed.Host.FramesDrawn;
        ulong reused = bed.Host.FramesReused;

        // Idle: the last batch again.
        Assert.True(reused > 0);
        content.ChangesWhenPlaced = true;
        bed.Frame(bed.Main);
        Assert.Equal(drawn + 1, bed.Host.FramesDrawn);
        Assert.Equal(reused, bed.Host.FramesReused);
        content.ChangesWhenPlaced = false;
        bed.Host.RemoveContent(content);
    }

    [Fact]
    public void TheUiScaleKeepsBetweenHalfAndThreeTimes()
    {
        using HostBed bed = new HostBed();
        Assert.Equal(1.0f, bed.Host.UiScale);
        bed.Host.UiScale = 1.5f;
        Assert.Equal(1.5f, bed.Host.UiScale);
        bed.Host.UiScale = 10.0f;
        Assert.Equal(3.0f, bed.Host.UiScale);
        bed.Host.UiScale = 0.1f;
        Assert.Equal(0.5f, bed.Host.UiScale);
    }

    [Fact]
    public void ContentWhoseNodeIsNotShownLeavesTheInputRouterUntilItIs()
    {
        // Two pages' viewports in one place: the one behind kept that place, and the router's last
        // match gave it the pointer meant for the one in front.
        using HostBed bed = new HostBed();
        SceneRoot root = bed.MakeRoot();
        Panel front = new Panel();
        Panel behind = new Panel();
        root.AddChild(front);
        root.AddChild(behind);
        SurfaceContent first = new SurfaceContent(front);
        SurfaceContent second = new SurfaceContent(behind);
        bed.Host.AttachWindow(bed.Main, root);
        bed.Host.AddContent(first);
        bed.Host.AddContent(second);
        bed.Frame(bed.Main);
        Assert.True(bed.Host.Routes(first));
        Assert.True(bed.Host.Routes(second));

        // Its tab goes behind.
        behind.Displayed = false;
        bed.Frame(bed.Main);
        Assert.True(bed.Host.Routes(first));
        Assert.False(bed.Host.Routes(second));

        // And comes to the front again.
        behind.Displayed = true;
        bed.Frame(bed.Main);
        Assert.True(bed.Host.Routes(second));

        bed.Host.RemoveContent(second);
        bed.Host.RemoveContent(first);
    }

    /// The editor ticks its runs before its GUI, and a run's GUI reads the pointer as it begins:
    /// routed first, a hosted content reads where the pointer is this frame, where the frame's
    /// steps are, and not where the last frame's routing left it (its GUI then saw every move
    /// twice, the second time back where it had been).
    [Fact]
    public void ContentRoutedBeforeTheUpdateReadsThisFramesPointer()
    {
        DrivenShell shell = new DrivenShell();
        using GraphicsDevice device = NullGraphics.CreateDevice(2).Value;
        ShaderModuleHandle vs = HostingFixtures.MakeModule(device.Raw!);
        ShaderModuleHandle fs = HostingFixtures.MakeModule(device.Raw!);
        {
            using RenderWindow main =
                device.CreateRenderWindow(shell.MainWindow!, RenderWindowDesc.Create()).Value;
            VgShaderSet shaders = new VgShaderSet
            {
                Vertex = vs,
                Fragment = fs,
            };

            using GuiHost host = new GuiHost(device, shell, null, shaders);
            SceneRoot root = new SceneRoot(host.Context);
            root.EditLayoutStyle(s => s.AlignItems = Align.Start);
            Panel panel = new Panel();
            panel.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(200.0f);
                s.Height = LayoutLength.Px(100.0f);
            });

            root.AddChild(panel);
            SurfaceContent content = new SurfaceContent(panel);
            host.AttachWindow(main, root);
            host.AddContent(content);
            DrivenMouse mouse = shell.DrivenDevices.Driven;
            uint mainId = main.Window.Id;
            shell.DrivenDevices.Hover = mainId;
            mouse.Window = mainId;
            mouse.PointerX = 50.0f;
            mouse.PointerY = 40.0f;
            host.Update(1.0f / 60.0f);
            device.AdvanceFrame();
            Diligent.Shell.InputSurface? surface = content.HostedSurface;
            Assert.NotNull(surface);
            Assert.Equal(new Float2(50.0f, 40.0f), surface.ContentMouse);

            // The next frame's move, read before the host's update.
            mouse.PointerX = 80.0f;
            host.RouteContentInput();

            // Where the surface's mouse reads its position, and where the move step is.
            Assert.Equal(new Float2(80.0f, 40.0f), surface.ContentMouse);

            host.RemoveContent(content);
            host.DetachWindow(main);
        }

        device.Raw!.DestroyShaderModule(ref fs);
        device.Raw.DestroyShaderModule(ref vs);
    }

    /// An application changes its GUI between the host's Update and the draw (the editor's pages
    /// run after the panes are laid out): a node it shows there is laid out by LayOutChanges
    /// before the draw, so it is drawn in its place rather than where it sat before it was ever
    /// laid out.
    [Fact]
    public void WhatChangesAfterUpdateIsLaidOutBeforeTheDraw()
    {
        using HostBed bed = new HostBed();
        SceneRoot root = bed.MakeRoot();
        bed.Host.AttachWindow(bed.Main, root);
        Panel row = new Panel();
        row.EditLayoutStyle(s => s.Direction = FlexDirection.Row);
        root.AddChild(row);
        Panel first = Fixed(row, 100.0f);
        Panel badge = Fixed(row, 40.0f);

        // Shown only later, as a page shows a badge.
        badge.Displayed = false;
        bed.Frame(bed.Main);

        // The application's update, after the host's: the badge is shown, and has no place yet.
        bed.Host.Update(1.0f / 60.0f);
        badge.Displayed = true;

        // Where it would be drawn now.
        Assert.True(HostingFixtures.Near(badge.Position.X, 0.0f));
        bed.Host.LayOutChanges();

        // Beside the first, before any draw.
        Assert.True(HostingFixtures.Near(badge.Position.X, 100.0f));
        Assert.True(HostingFixtures.Near(first.Position.X, 0.0f));
        bed.Host.DetachWindow(bed.Main);
    }

    private static Panel Fixed(Panel row, float width)
    {
        Panel panel = new Panel();
        panel.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(width);
            s.Height = LayoutLength.Px(10.0f);
        });

        row.AddChild(panel);
        return panel;
    }

    private static Diligent.Shell.WindowEvent EventOf(Diligent.Shell.WindowEventType type,
        uint windowId, int x = 0, int y = 0) =>
        new Diligent.Shell.WindowEvent
        {
            Type = type,
            WindowId = windowId,
            X = x,
            Y = y,
        };
}
