// The namespace is DockingTests, not Docking.Tests: the module's own static class is Docking, and
// a namespace of that name would shadow it here.

namespace Diligent.GUI.DockingTests;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Graphics;
using Diligent.Graphics.Null;
using Diligent.RHI;
using Diligent.Shell.Null;
using Diligent.VG.Renderer;
using Xunit;
using static Diligent.GUI.DockingTests.DockingFixtures;

/// A host on the null device and shell, its main window's root holding a DockArea of the profiler
/// and the memory panels; the application's opener makes null windows.
public sealed class HostWindowsBed : IDisposable
{
    public HostWindowsBed()
    {
        Shell = new NullShell();
        Device = NullGraphics.CreateDevice(2).Value;
        Vs = MakeModule(Device.Raw!);
        Fs = MakeModule(Device.Raw!);
        Main = Device.CreateRenderWindow(
            Shell.MainWindow!, RenderWindowDesc.Create()).Value;
        VgShaderSet shaders = new VgShaderSet
        {
            Vertex = Vs,
            Fragment = Fs,
        };

        Host = new GuiHost(Device, Shell, null, shaders);
        GuiHost.WindowOpener opener = new GuiHost.WindowOpener
        {
            Open = settings =>
            {
                Result<Diligent.Shell.IWindow> made = Windows.CreateWindow(settings);
                if (!made.IsOk)
                {
                    return null;
                }

                RenderWindow rendered = Device.CreateRenderWindow(
                    made.Value, RenderWindowDesc.Create()).Value;
                Opened.Add(rendered);
                return rendered;
            },

            Close = window =>
            {
                Closed++;
                Windows.DestroyWindow(window.Window);
            },
        };

        Host.SetWindowOpener(opener);
        string[] ids = ["profiler", "memory"];
        string[] titles = ["Profiler", "Memory"];
        for (int i = 0; i < 2; i++)
        {
            Assert.True(Controller.Register(PanelNamed(ids[i], titles[i])));
        }

        Root = new SceneRoot(Host.Context);
        Area = new DockArea();
        Area.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Percent(100.0f);
            s.Height = LayoutLength.Percent(100.0f);
        });

        Root.AddChild(Area);
        Host.AttachWindow(Main, Root);
        Area.Show(Controller);
    }

    public NullShell Shell { get; }

    public GraphicsDevice Device { get; }

    public ShaderModuleHandle Vs { get; private set; }

    public ShaderModuleHandle Fs { get; private set; }

    public RenderWindow Main { get; }

    public GuiHost Host { get; }

    public List<RenderWindow> Opened { get; } = [];

    public int Closed { get; set; }

    public DockController Controller { get; } = new DockController();

    public SceneRoot Root { get; }

    public DockArea Area { get; }

    public NullWindowManager Windows => (NullWindowManager)Shell.WindowManager;

    /// A module the caller destroys.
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

    public static Diligent.Shell.WindowEvent EventOf(
        Diligent.Shell.WindowEventType type, uint windowId, int x = 0, int y = 0) =>
        new Diligent.Shell.WindowEvent
        {
            Type = type,
            WindowId = windowId,
            X = x,
            Y = y,
        };

    public void Frame()
    {
        Host.Update(1.0f / 60.0f);
        Device.AdvanceFrame();
    }

    public void Dispose()
    {
        // The area and its root, then the host (which held the root), the windows it drew, the
        // device after the modules it made; the controller after the views showing it.
        Area.Dispose();
        Root.Dispose();
        Host.Dispose();
        foreach (RenderWindow window in Opened)
        {
            window.Dispose();
        }

        Opened.Clear();
        Main.Dispose();
        ShaderModuleHandle fs = Fs;
        Device.Raw!.DestroyShaderModule(ref fs);
        Fs = fs;
        ShaderModuleHandle vs = Vs;
        Device.Raw.DestroyShaderModule(ref vs);
        Vs = vs;
        Device.Dispose();
        Controller.Dispose();
    }
}

/// A DockArea's floats in OS windows on the GUI's host, on the Null RHI backend and the null
/// shell: a float opens a window of its own at its bounds, titled, its content a root of the
/// host's GUI; retitled and placed as the layout has it; the user's moves come back to the layout
/// and the window's close closes its panels; where the shell's windows hold no place, a window
/// opens where the system puts it.
public class DockHostWindowsTests
{
    [Fact]
    public void AFloatOpensAWindowOfItsOwnAtItsBoundsTitledPlacedAndRetitledAsTheLayoutHasItMovedAndClosedByTheUser()
    {
        using HostWindowsBed bed = new HostWindowsBed();
        DockSurfaceId floating = Docking.NoDock;
        Assert.True(bed.Controller.Edit(l => l.Float(
            "profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f), out floating)).Ok);
        bed.Frame();
        using DockHostWindows windows = new DockHostWindows(bed.Host, bed.Area);
        Assert.True(windows.CanOpen);
        SceneRoot? made = null;
        windows.SetOnRootMade(root => made = root);
        bed.Area.SetWindows(windows);
        Assert.Equal(2, bed.Host.WindowCount);
        SceneRoot? root = windows.RootOf(floating);
        Assert.NotNull(root);
        RenderWindow? window = bed.Host.WindowFor(root);
        Assert.NotNull(window);
        NullWindow os = (NullWindow)window.Window;

        // The main window is at the screen's origin: the area's 100,80 is the screen's.
        Assert.Equal(100, os.X);
        Assert.Equal(80, os.Y);
        Assert.Equal(300u, os.Width);
        Assert.Equal("Profiler", os.Title);
        Assert.Equal(root, bed.Area.WindowSpaceOf(floating)!.RootNode);

        // Told, to style it.
        Assert.Equal(root, made);
        bed.Frame();

        // Another panel in it: retitled. The layout moving it: placed there.
        Assert.True(bed.Controller.Edit(
            l => l.InsertTab("memory", l.StackOf("profiler"))).Ok);
        Assert.Equal("Memory +1", os.Title);
        bed.Controller.NoteSurfaceBounds(
            floating, new Rectangle(400.0f, 300.0f, 320.0f, 240.0f));
        bed.Area.ShowLayout();
        Assert.Equal(400, os.X);
        Assert.Equal(240u, os.Height);

        // Moved by the user (the system moves it): the layout hears where it is.
        os.SetPosition(500, 350);
        bed.Windows.PostEvent(HostWindowsBed.EventOf(
            Diligent.Shell.WindowEventType.Moved, os.Id, 500, 350));
        bed.Frame();
        bed.Windows.ClearEvents();
        Assert.True(Near(
            bed.Controller.Layout.FindSurface(floating)!.Bounds.X, 500.0f));

        // Its close button: its panels close, and the window with its surface.
        bed.Windows.PostEvent(HostWindowsBed.EventOf(
            Diligent.Shell.WindowEventType.CloseRequested, os.Id));
        bed.Frame();
        bed.Windows.ClearEvents();
        Assert.Null(bed.Controller.Layout.FindSurface(floating));
        Assert.Equal(Docking.NoDock, bed.Controller.Layout.StackOf("profiler"));
        Assert.Equal(1, bed.Closed);
        Assert.Equal(1, bed.Host.WindowCount);
        bed.Area.SetWindows(null);
    }

    [Fact]
    public void WhereTheShellsWindowsHoldNoPlaceAFloatsWindowOpensWhereTheSystemPutsIt()
    {
        using HostWindowsBed bed = new HostWindowsBed();

        // As Wayland is.
        bed.Windows.SetCapabilities(new Diligent.Shell.WindowCapabilities(true, false));
        DockSurfaceId floating = Docking.NoDock;
        Assert.True(bed.Controller.Edit(l => l.Float(
            "profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f), out floating)).Ok);
        bed.Frame();
        using DockHostWindows windows = new DockHostWindows(bed.Host, bed.Area);
        try
        {
            bed.Area.SetWindows(windows);
            SceneRoot? root = windows.RootOf(floating);
            Assert.NotNull(root);
            Diligent.Shell.IWindow os = bed.Host.WindowFor(root)!.Window;

            // Not positioned: where the system puts it (the null shell's origin).
            Assert.Equal(0, os.X);
            Assert.Equal(300u, os.Width);

            // Its place is not known: the layout keeps its size alone.
            Assert.True(Near(
                bed.Controller.Layout.FindSurface(floating)!.Bounds.X, 0.0f));
            Assert.True(Near(
                bed.Controller.Layout.FindSurface(floating)!.Bounds.Width, 300.0f));
            bed.Area.SetWindows(null);
            Assert.Equal(1, bed.Host.WindowCount);
        }
        finally
        {
            bed.Area.SetWindows(null);
        }
    }

    /// A float's window resized by the user (the system sizes it): the layout hears its size, and
    /// the window is not placed again for it; the surface cycle raises the window it goes to.
    [Fact]
    public void AFloatsWindowResizedByTheUserGivesTheLayoutItsSizeTheSurfaceCycleRaisesIt()
    {
        using HostWindowsBed bed = new HostWindowsBed();
        DockSurfaceId floating = Docking.NoDock;
        Assert.True(bed.Controller.Edit(l => l.InsertTab("memory", l.CentralStack)).Ok);
        Assert.True(bed.Controller.Edit(l => l.Float(
            "profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f), out floating)).Ok);
        bed.Frame();
        using DockHostWindows windows = new DockHostWindows(bed.Host, bed.Area);
        try
        {
            bed.Area.SetWindows(windows);
            NullWindow os = (NullWindow)bed.Host.WindowFor(
                windows.RootOf(floating)!)!.Window;
            os.Resize(420, 260);
            bed.Windows.PostEvent(HostWindowsBed.EventOf(
                Diligent.Shell.WindowEventType.Resized, os.Id));
            bed.Frame();
            bed.Windows.ClearEvents();
            Rectangle bounds = bed.Controller.Layout.FindSurface(floating)!.Bounds;
            Assert.True(Near(bounds.Width, 420.0f));
            Assert.True(Near(bounds.Height, 260.0f));

            // Where it is: it was not moved.
            Assert.True(Near(bounds.X, 100.0f));

            // Its window is where the layout has it: placed again, nothing changes.
            bed.Area.ShowLayout();
            Assert.Equal(420u, os.Width);
            Assert.Equal(100, os.X);

            // From the main surface's stack, the next surface is the float's window: raised.
            uint raised = os.RaiseCount;
            Assert.True(bed.Area.MainSpace.FocusStack(
                bed.Controller.Layout.CentralStack));
            Assert.True(bed.Area.FocusNextSurface(false));
            Assert.Equal(raised + 1, os.RaiseCount);
            Assert.Equal(
                bed.Controller.Layout.StackOf("profiler"),
                bed.Area.WindowSpaceOf(floating)!.FocusedStack);
            bed.Area.SetWindows(null);
        }
        finally
        {
            bed.Area.SetWindows(null);
        }
    }
}
