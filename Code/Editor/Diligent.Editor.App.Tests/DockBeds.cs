using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Graphics;
using Diligent.Graphics.Null;
using Diligent.GUI;
using Diligent.RHI;
using Diligent.Shell.Null;
using Diligent.VG.Renderer;
using Xunit;
using Panel = Diligent.GUI.Panel;

namespace Diligent.Editor.App.Tests;

/// A dock opened into a panel 800 by 600 in a root of a GUI of its own, with no host: the welcome
/// a label of the bed's, the Assets panel's content one too, the Console given nothing.
internal sealed class DockBed : IDisposable
{
    internal DockBed()
    {
        Root = GuiFixtures.NewScene(800.0f, 600.0f);
        Into.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(800.0f);
            s.Height = LayoutLength.Px(600.0f);
        });

        Root.AddChild(Into);

        // The Beef took a reference for the dock each time it made one; the tree owns its nodes
        // here, so the bed simply hands the same label back.
        Dock.Open(Into, null, new EditorDockContents
        {
            Welcome = () =>
            {
                WelcomesMade++;
                return Welcome;
            },

            Assets = () => Assets,
        });

        Root.UpdateLayout();
    }

    internal SceneRoot Root { get; }

    internal Panel Into { get; } = new Panel();

    internal EditorDock Dock { get; } = new EditorDock();

    internal Label Welcome { get; } = new Label();

    internal Label Assets { get; } = new Label();

    /// How often the dock made the welcome.
    internal int WelcomesMade { get; private set; }

    internal DockLayout Layout => Dock.Controller.Layout;

    /// The split holding `node`; null for a surface's root.
    internal DockNode? ParentOf(DockNodeId node)
    {
        DockNode? found = Layout.FindNode(node);
        return (found != null) ? Layout.FindNode(found.Parent) : null;
    }

    public void Dispose() => Dock.Dispose();
}

/// A dock opened into the main window's root of a GUI host on the null device and shell, whose
/// opener makes null windows: the floats open in windows of their own.
internal sealed class DockWindowsBed : IDisposable
{
    internal DockWindowsBed()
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
        Host.SetWindowOpener(new GuiHost.WindowOpener
        {
            Open = settings =>
            {
                Result<Diligent.Shell.IWindow> made = Windows.CreateWindow(settings);
                if (!made.IsOk)
                {
                    return null;
                }

                RenderWindow rendered = Device.CreateRenderWindow(made.Value,
                    RenderWindowDesc.Create()).Value;
                Opened.Add(rendered);
                return rendered;
            },

            Close = window =>
            {
                Closed++;
                Windows.DestroyWindow(window.Window);
            },
        });

        Root = new SceneRoot(Host.Context);
        Into.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Percent(100.0f);
            s.Height = LayoutLength.Percent(100.0f);
        });

        Root.AddChild(Into);
        Host.AttachWindow(Main, Root);
        Dock.Open(Into, Host, new EditorDockContents());
    }

    internal NullShell Shell { get; }

    internal GraphicsDevice Device { get; }

    internal ShaderModuleHandle Vs { get; private set; }

    internal ShaderModuleHandle Fs { get; private set; }

    internal RenderWindow Main { get; }

    internal GuiHost Host { get; }

    internal List<RenderWindow> Opened { get; } = [];

    internal int Closed { get; private set; }

    internal SceneRoot Root { get; }

    internal Panel Into { get; } = new Panel();

    internal EditorDock Dock { get; } = new EditorDock();

    internal NullWindowManager Windows => (NullWindowManager)Shell.WindowManager!;

    /// A module the caller destroys.
    internal static ShaderModuleHandle MakeModule(IDevice device)
    {
        ShaderModuleDesc desc = new ShaderModuleDesc
        {
            Code = new byte[4],
            EntryPoint = "main",
        };

        Result<ShaderModuleHandle> module = device.CreateShaderModule(desc);
        return module.IsOk ? module.Value : ShaderModuleHandle.Invalid;
    }

    internal void Frame()
    {
        Host.Update(1.0f / 60.0f);
        Device.AdvanceFrame();
    }

    public void Dispose()
    {
        // The dock (its floats' windows closed), the tree, then the host (which held the root),
        // the windows it drew, the device after the modules it made.
        Dock.Dispose();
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
    }
}
