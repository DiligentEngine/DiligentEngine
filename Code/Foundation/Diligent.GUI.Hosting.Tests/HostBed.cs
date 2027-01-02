namespace Diligent.GUI.Hosting.Tests;

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Graphics;
using Diligent.Graphics.Null;
using Diligent.RHI;
using Diligent.Shell.Null;
using Diligent.VG.Renderer;
using Xunit;
using Action = Diligent.GUI.Action;

/// A null shell and device, the two VG shaders every draw needs, and a host on them.
internal sealed class HostBed : IDisposable
{
    public HostBed()
    {
        Shell = new NullShell();
        Device = NullGraphics.CreateDevice(2).Value;
        Vs = HostingFixtures.MakeModule(Device.Raw!);
        Fs = HostingFixtures.MakeModule(Device.Raw!);
        Main = Device.CreateRenderWindow(Shell.MainWindow!, RenderWindowDesc.Create()).Value;
        VgShaderSet shaders = new VgShaderSet
        {
            Vertex = Vs,
            Fragment = Fs,
        };

        Host = new GuiHost(Device, Shell, null, shaders);
    }

    public NullShell Shell { get; }

    public GraphicsDevice Device { get; }

    public ShaderModuleHandle Vs { get; private set; }

    public ShaderModuleHandle Fs { get; private set; }

    public RenderWindow Main { get; }

    public GuiHost Host { get; }

    public NullWindow MainWindow => (NullWindow)Shell.MainWindow!;

    public NullWindowManager Windows => (NullWindowManager)Shell.WindowManager;

    /// A root of the host's GUI.
    public SceneRoot MakeRoot() => new SceneRoot(Host.Context);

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
        // The host before the window it drew (the window's payload goes with it), the window
        // before the device, the device after the modules it made.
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

/// A mouse the test moves and presses, with this frame's edges.
internal sealed class DrivenMouse : Diligent.Shell.IMouse
{
    public float PointerX { get; set; }

    public float PointerY { get; set; }

    public bool Down { get; set; }

    public bool Pressed { get; set; }

    public bool Released { get; set; }

    public float X => PointerX;

    public float Y => PointerY;

    public float GlobalX => PointerX;

    public float GlobalY => PointerY;

    public float DeltaX => 0.0f;

    public float DeltaY => 0.0f;

    public float ScrollX => 0.0f;

    public float ScrollY => 0.0f;

    public bool RelativeMode => false;

    public bool CursorVisible => true;

    public bool IsButtonDown(Diligent.Shell.MouseButton button) =>
        (button == Diligent.Shell.MouseButton.Left) && Down;

    public bool IsButtonPressed(Diligent.Shell.MouseButton button) =>
        (button == Diligent.Shell.MouseButton.Left) && Pressed;

    public bool IsButtonReleased(Diligent.Shell.MouseButton button) =>
        (button == Diligent.Shell.MouseButton.Left) && Released;

    /// The frame's steps from the fields: a move to the place, then the edge, in `Window`.
    public uint Window { get; set; }

    private readonly List<Diligent.Shell.MouseStep> m_steps = [];

    public ReadOnlySpan<Diligent.Shell.MouseStep> Steps
    {
        get
        {
            m_steps.Clear();
            m_steps.Add(new Diligent.Shell.MouseStep(Diligent.Shell.MouseStepKind.Move,
                Diligent.Shell.MouseButton.Left, new Float2(PointerX, PointerY),
                Diligent.Shell.KeyModifiers.None, Window));
            if (Pressed || Released)
            {
                m_steps.Add(new Diligent.Shell.MouseStep(
                    Pressed ? Diligent.Shell.MouseStepKind.Down : Diligent.Shell.MouseStepKind.Up,
                    Diligent.Shell.MouseButton.Left, new Float2(PointerX, PointerY),
                    Diligent.Shell.KeyModifiers.None, Window));
            }

            return CollectionsMarshal.AsSpan(m_steps);
        }
    }

    public void SetRelativeMode(bool enabled)
    {
    }

    public void SetCursorVisible(bool visible)
    {
    }

    public void SetCursor(Diligent.Shell.CursorType cursor)
    {
    }

    public void SetGlobalCapture(bool enabled)
    {
    }
}

/// The null devices with the driven mouse, and the window under it.
internal sealed class DrivenInput : Diligent.Shell.IInputManager
{
    public NullKeyboard NullKeys { get; } = new NullKeyboard();

    public DrivenMouse Driven { get; } = new DrivenMouse();

    public NullTouch NullFingers { get; } = new NullTouch();

    public uint Hover { get; set; }

    public Diligent.Shell.IKeyboard Keyboard => NullKeys;

    public Diligent.Shell.IMouse Mouse => Driven;

    public Diligent.Shell.ITouch Touch => NullFingers;

    public int GamepadCount => 0;

    public ReadOnlySpan<Diligent.Shell.InputEvent> Events => default;

    public uint HoverWindow => Hover;

    public uint FocusedWindow => Hover;

    public Diligent.Shell.IGamepad? GetGamepad(int index) => null;

    public void Update()
    {
    }
}

/// The null shell with input the test drives.
internal sealed class DrivenShell : Diligent.Shell.IShell
{
    public NullShell Inner { get; } = new NullShell();

    public DrivenInput DrivenDevices { get; } = new DrivenInput();

    public Diligent.Shell.IWindowManager WindowManager => Inner.WindowManager;

    public Diligent.Shell.IWindow? MainWindow => Inner.MainWindow;

    public Diligent.Shell.IInputManager Input => DrivenDevices;

    public Diligent.Shell.IDialogService Dialogs => Inner.Dialogs;

    public bool IsRunning => Inner.IsRunning;

    public bool InBackground => Inner.InBackground;

    public bool HasClipboardText => Inner.HasClipboardText;

    public void ProcessEvents() => Inner.ProcessEvents();

    public void RequestExit() => Inner.RequestExit();

    // System.Action, written out: the GUI's own Action is in the enclosing namespace and wins
    // over the using, which is the disambiguation this port has recorded for the name.
    public void SetBackgroundHandlers(System.Action? onEnterBackground,
        System.Action? onEnterForeground) =>
        Inner.SetBackgroundHandlers(onEnterBackground, onEnterForeground);

    public void SetMainWindowCloseHandler(System.Func<bool>? handler) =>
        Inner.SetMainWindowCloseHandler(handler);

    public void DrainDroppedFiles(List<Diligent.Shell.DroppedFile> outFiles) =>
        Inner.DrainDroppedFiles(outFiles);

    public void SetClipboardText(string text) => Inner.SetClipboardText(text);

    public string GetClipboardText() => Inner.GetClipboardText();
}

/// Content a node shows from outside the GUI, recording what the host asks of it.
internal sealed class RecordingContent : IHostedContent
{
    /// Borrowed.
    public Node? Shown { get; set; }

    public VGRenderer? BoundRenderer { get; private set; }

    public uint BoundWindow { get; private set; }

    public int Binds { get; private set; }

    public int Records { get; private set; }

    public Rectangle Placed { get; private set; }

    public Rectangle PlacedUnits { get; private set; }

    public Float2 PlacedWindow { get; private set; }

    /// Placing changes what its node shows (as a viewport made again at a new size does).
    public bool ChangesWhenPlaced { get; set; }

    public Node? HostedNode => Shown;

    public Diligent.Shell.InputSurface? HostedSurface => null;

    public void Bind(IDevice? device, VGRenderer? renderer, Diligent.Shell.IInputManager? input,
        uint windowId)
    {
        Binds++;
        BoundRenderer = renderer;
        BoundWindow = windowId;
    }

    public void Place(Rectangle windowPixels, Rectangle windowUnits, Float2 windowSize)
    {
        Placed = windowPixels;
        PlacedUnits = windowUnits;
        PlacedWindow = windowSize;
        if (ChangesWhenPlaced)
        {
            Shown!.Invalidate();
        }
    }

    public void Record(ICommandEncoder encoder, int frameIndex) => Records++;
}

/// Hosted content with an input surface of its own, as a viewport has: made on each bind to a
/// window, gone when let go.
internal sealed class SurfaceContent : IHostedContent
{
    /// Borrowed.
    private readonly Node m_node;

    private Diligent.Shell.InputSurface? m_surface;

    public SurfaceContent(Node node)
    {
        m_node = node;
    }

    public Node? HostedNode => m_node;

    public Diligent.Shell.InputSurface? HostedSurface => m_surface;

    public void Bind(IDevice? device, VGRenderer? renderer, Diligent.Shell.IInputManager? input,
        uint windowId)
    {
        m_surface = null;
        if ((input != null) && (windowId != 0))
        {
            m_surface = new Diligent.Shell.InputSurface(input, windowId, new ContentFit());
        }
    }

    /// Its content is its node's pixels, one to one.
    public void Place(Rectangle windowPixels, Rectangle windowUnits, Float2 windowSize) =>
        m_surface?.SetFit(new ContentFit(windowPixels,
            new Float2(windowPixels.Width, windowPixels.Height)));

    public void Record(ICommandEncoder encoder, int frameIndex)
    {
    }
}
