using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Graphics;
using Diligent.RHI;
using Diligent.VG;
using Diligent.VG.Renderer;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// GuiHost: the GUI on the runtime's multi window graphics host (Diligent.Graphics).
//
// One GUIContext and one style manager for the application, and a SceneRoot per RenderWindow with
// that window's VG context, VG renderer and pass targets (multisampling, and the stencil the fills
// use), stashed on the window as its payload. A window may hold more roots, panes, each over a
// region of it with an input surface and bridge of its own (a root has a dispatcher of its own)
// and, when it belongs to another GUI (a tool's, such as the inspector), that GUI's style manager.
// The picture baker serves every window: a picture baked once registers with each window's
// renderer. An application constructs one host, attaches a root to its main window (and to each
// window it opens), and calls Update from its update and RenderWindow from its render.
//
// Input: the pointer goes to the window under it, or to the window a press began in until every
// button is up (the GUI has no capture to ask, so a held press is one), each of its panes pumped
// through its own surface (the router gates them by region); keys, text and the gamepad go to the
// focused window's pane that was clicked last, else its first; a file dropped goes to the window
// it landed on. An application may take a pane's pointer for itself first (a tool picking what is
// under it) and draw over a window after its panes (a tool's highlights). A root draws when it
// needs a frame (NeedsFrame: something changed, an animation runs, a bake landed); otherwise its
// window re-encodes the batch it drew last, since the runtime host presents every frame.
//
// Windows of its own: given an opener (the application's), the host opens an OS window for a root
// and closes it, tells its owner what happens to each window by its root (moved, resized, focus, a
// close asked for), and says which root is under a screen point and where a root's point is on the
// screen, where the window system lets it place windows (not Wayland).
//
// Order of teardown: detach a window before its RenderWindow goes (its renderer leaves the baker's
// targets), and let the host go before the shader library whose modules it draws with.
//
// WHAT THE PORT CHANGED, and only where the language made it: the host is IDisposable where the
// Beef had a destructor, every `delete` of a delegate goes with the collector (a filter, an
// overlay, a drop observer or a window listener replaced is simply dropped), and the roots a pane
// held by reference count it now holds plainly.

/// Takes a pane's pointer for the application before the pane sees it (a tool picking what is
/// under it, a boundary being dragged): true when it did, and the pane is not pumped.
public delegate bool PointerFilter(SceneRoot pane, Diligent.Shell.InputSurface surface);

/// Draws over a window after its panes, in the window's pixels.
public delegate void GuiOverlay(RenderWindow window, DrawContext context);

/// Told what happens to a window the host serves, by the window's root: moved, resized, focus
/// gained or lost, a close asked for (the host closes nothing itself: its owner decides).
public delegate void WindowEventListener(SceneRoot root, Diligent.Shell.WindowEvent windowEvent);

public sealed partial class GuiHost : IDisposable
{
    private readonly List<Attached> m_attached = [];
    private readonly List<Hosted> m_contents = [];
    private readonly List<WindowListener> m_windowListeners = [];

    /// Window ids, the one focused last first.
    private readonly List<uint> m_focusOrder = [];

    private readonly GUIContext m_context = new GUIContext();
    private readonly StyleManager m_styles = new StyleManager();
    private readonly Styling m_styling;
    private readonly ShellClipboard m_clipboard;
    private readonly Diligent.Shell.InputRouter m_router;

    /// The host's, from the shell's devices.
    private readonly Diligent.Input.InputKindTracker m_inputKind =
        new Diligent.Input.InputKindTracker();

    /// The hosted contents' surfaces.
    private readonly Diligent.Shell.InputRouter m_contentRouter;

    private readonly Places m_places;

    /// Borrowed.
    private readonly GraphicsDevice m_device;
    private readonly Diligent.Shell.IShell m_shell;
    private readonly IFontService? m_fonts;

    /// Borrowed modules.
    private readonly VgShaderSet m_shaders;

    private PictureBakerSetup m_bakerSetup = new PictureBakerSetup();
    private bool m_bakerReady;
    private bool m_bakesRecorded;
    private PointerFilter? m_pointerFilter;
    private GuiOverlay? m_overlay;
    private Action<Diligent.Shell.DroppedFile>? m_dropObserver;

    /// The window a held press began in.
    private uint m_pressWindow;

    /// RouteInput runs: window changes wait for the context's mutations.
    private bool m_routing;

    private WindowOpener? m_opener;
    private bool m_tellingListeners;
    private uint m_nextWindowListener = 1;
    private float m_uiScale = 1.0f;
    private VGBlendSpace m_blendSpace = VGBlendSpace.Encoded;
    private Color m_clear = new Color(0.07f, 0.07f, 0.09f, 1.0f);
    private bool m_disposed;

    /// `fonts` is the font service the GUI's text and an SVG's text draw with; `shaders` the VG
    /// shaders (a VgShaderLibrary's), which outlive the host. All borrowed.
    public GuiHost(GraphicsDevice device, Diligent.Shell.IShell shell, IFontService? fonts,
        VgShaderSet shaders)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(shell);

        m_device = device;
        m_shell = shell;
        m_fonts = fonts;
        m_shaders = shaders;
        m_places = new Places(this);
        m_context.FontService = fonts;

        // A drag goes on from window to window.
        m_context.RootPlaces = m_places;
        m_styling = new Styling(this);

        // A popup is styled before it is measured as it opens.
        m_context.StylePass = m_styling;
        m_styles.FontService = fonts;
        m_clipboard = new ShellClipboard(shell);
        m_router = new Diligent.Shell.InputRouter(shell.Input);
        m_contentRouter = new Diligent.Shell.InputRouter(shell.Input);
        if ((m_device.Raw != null) && m_shaders.IsUsable)
        {
            Baker = new GpuPictureBaker(m_device.Raw, fonts);

            // Initialized by the first window, which knows the format.
            m_bakerSetup = new PictureBakerSetup
            {
                VertexShader = m_shaders.Vertex,
                FragmentShader = m_shaders.Fragment,
                GradientRadialShader = m_shaders.GradientRadial,
                GradientConicShader = m_shaders.GradientConic,
                DistanceFieldShader = m_shaders.DistanceField,
                FrameCount = (int)m_device.FramesInFlight,
            };
        }
    }

    /// The GUI: its data, keymap, commands and resources. A root for a window is made with it.
    /// The host's: WHERE THE BEEF HANDED OUT A REFERENCE (ContextRef) for a caller to release,
    /// there is nothing to count here, so the one property serves both.
    public GUIContext Context => m_context;

    /// The style manager every root is styled through: the theme, the application's sheet.
    public StyleManager Styles => m_styles;

    /// Every style manager of the host's (its own, each pane's) drops what it keeps for widgets
    /// gone from their GUI, now (StyleManager.ForgetGone).
    public void ForgetGone()
    {
        m_styles.ForgetGone();
        foreach (Attached attached in m_attached)
        {
            foreach (GuiWindowData.Pane pane in attached.Data.Panes)
            {
                pane.Styles?.ForgetGone();
            }
        }
    }

    /// The baker every window's SVG skins draw from; null without a device or shaders. The host's.
    public GpuPictureBaker? Baker { get; }

    /// The host's input kind tracker, which it updates each frame from the shell's devices and
    /// gives every pane: the pointer, the keyboard or a pad. An application reads it, or sets a
    /// starting kind.
    public Diligent.Input.InputKindTracker InputKindTracker => m_inputKind;

    /// The user's scale on every window's content scale (a preference, accessibility), 0.5 to 3.
    public float UiScale
    {
        get => m_uiScale;
        set => m_uiScale = CoreMath.Clamp(value, 0.5f, 3.0f);
    }

    /// How a window attached after the call blends: Encoded (the default) as browsers and design
    /// tools do, half black over white a 50% grey, when its swapchain offers its UNORM view;
    /// Linear otherwise.
    public VGBlendSpace BlendSpace
    {
        get => m_blendSpace;
        set => m_blendSpace = value;
    }

    /// What shows behind a root that does not cover its window, as authored (sRGB).
    public void SetClearColor(Color color) => m_clear = color;

    // WHAT GUIOFFSCREEN DRAWS WITH, which the Beef reached as a friend and C# reaches as the
    // assembly's own: the device, the shaders, the fonts, whether the baker started, and the
    // clear colour.
    internal IDevice? Device => m_device.Raw;

    internal VgShaderSet Shaders => m_shaders;

    internal IFontService? Fonts => m_fonts;

    internal bool BakerReady => m_bakerReady;

    internal Color ClearColor => m_clear;

    /// Replaces the last filter (null: none).
    public void SetPointerFilter(PointerFilter? filter) => m_pointerFilter = filter;

    /// Replaces the last overlay (null: none).
    public void SetOverlay(GuiOverlay? overlay) => m_overlay = overlay;

    /// Told of each file the OS drops, before the window it landed on is. Replaces the last
    /// (null: none).
    public void SetDropObserver(Action<Diligent.Shell.DroppedFile>? observer) =>
        m_dropObserver = observer;

    /// Every pane's cursor follows its GUI again (after the application set one of its own, a
    /// boundary's resize cursor).
    public void ResetCursors()
    {
        Diligent.Shell.IMouse? mouse = m_shell.Input?.Mouse;
        foreach (Attached attached in m_attached)
        {
            foreach (GuiWindowData.Pane pane in attached.Data.Panes)
            {
                pane.Bridge?.SetCursorTarget(mouse);
            }
        }
    }

    /// Content its node shows that draws outside the GUI (a viewport's scene): bound, placed and
    /// recorded by the host each frame while it is added. Borrowed: remove it before it goes.
    public void AddContent(IHostedContent content)
    {
        foreach (Hosted hosted in m_contents)
        {
            if (ReferenceEquals(hosted.Content, content))
            {
                return;
            }
        }

        m_contents.Add(new Hosted(content));
    }

    /// Whether `content`'s input surface is routed now (bound, and its node shown).
    public bool Routes(IHostedContent content)
    {
        foreach (Hosted hosted in m_contents)
        {
            if (ReferenceEquals(hosted.Content, content))
            {
                return hosted.Routed;
            }
        }

        return false;
    }

    public void RemoveContent(IHostedContent content)
    {
        for (int i = 0; i < m_contents.Count; i++)
        {
            if (!ReferenceEquals(m_contents[i].Content, content))
            {
                continue;
            }

            Hosted hosted = m_contents[i];
            Unbind(ref hosted);
            m_contents[i] = hosted;
            m_contents.RemoveAt(i);
            return;
        }
    }

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        m_context.RootPlaces = null;
        m_context.StylePass = null;
        for (int i = 0; i < m_contents.Count; i++)
        {
            Hosted hosted = m_contents[i];
            Unbind(ref hosted);
            m_contents[i] = hosted;
        }

        m_contents.Clear();
        foreach (Attached attached in m_attached)
        {
            Forget(attached);
        }

        m_attached.Clear();
        Baker?.Dispose();
        m_router.Dispose();
        m_contentRouter.Dispose();
        m_context.Dispose();
    }

    // The baker's renderer takes the first target's format and blend space; false without one.
    internal bool EnsureBaker(TextureFormat format, VGBlendSpace space)
    {
        if (Baker == null)
        {
            return false;
        }

        if (!m_bakerReady)
        {
            m_bakerSetup.Format = format;
            m_bakerSetup.BlendSpace = space;
            m_bakerReady = Baker.Initialize(m_bakerSetup).IsOk;
            if (m_bakerReady)
            {
                m_context.PictureBaker = Baker;
            }
        }

        return m_bakerReady;
    }

    /// Opens and closes the OS windows the host makes for a root: the application's (its
    /// IApplicationHost's OpenWindow and CloseWindow), which owns them.
    public sealed class WindowOpener
    {
        public Func<Diligent.Shell.WindowSettings, RenderWindow?>? Open { get; set; }

        public Action<RenderWindow>? Close { get; set; }
    }

    private struct Attached
    {
        public Attached(RenderWindow window, GuiWindowData data)
        {
            Window = window;
            Data = data;
        }

        public RenderWindow Window { get; }

        /// The RenderWindow's.
        public GuiWindowData Data { get; }
    }

    private struct Hosted
    {
        public Hosted(IHostedContent content)
        {
            Content = content;
            Window = null;
            Routed = false;
        }

        public IHostedContent Content { get; }

        /// The window it is bound to.
        public RenderWindow? Window { get; set; }

        /// Its surface in the router: bound and its node shown.
        public bool Routed { get; set; }
    }

    private struct WindowListener
    {
        public uint Token { get; set; }

        public WindowEventListener Listener { get; set; }

        /// Taken out while the listeners were told: dropped once they return.
        public bool Removed { get; set; }
    }

    // The GUI's roots' places, as its drags ask them: the host's windows.
    private sealed class Places : IRootPlaces
    {
        private readonly GuiHost m_host;

        public Places(GuiHost host)
        {
            m_host = host;
        }

        public EventDispatcher? DispatcherAt(Float2 screen, out Float2 local)
        {
            SceneRoot? root = m_host.RootAt(screen, out local);
            return root?.EventDispatcher;
        }

        public bool ToScreen(EventDispatcher dispatcher, Float2 local, out Float2 screen)
        {
            screen = new Float2(0.0f, 0.0f);
            foreach (Attached attached in m_host.m_attached)
            {
                foreach (GuiWindowData.Pane pane in attached.Data.Panes)
                {
                    if ((pane.Root != null)
                        && ReferenceEquals(pane.Root.EventDispatcher, dispatcher))
                    {
                        return m_host.ToScreen(pane.Root, local, out screen);
                    }
                }
            }

            return false;
        }
    }

    /// Styles a subtree when the GUI asks, so a popup opened the frame its markup was built is
    /// measured at its sheet's sizes rather than at the markup's own: with the pane's own styles
    /// when it has them (another GUI's), else the host's, so a subtree is resolved against the
    /// sheet its root is drawn with.
    private sealed class Styling : IStylePass
    {
        /// Borrowed: the host owns it.
        private readonly GuiHost m_host;

        public Styling(GuiHost host)
        {
            m_host = host;
        }

        public void StyleSubtree(Node node)
        {
            Node root = node.RootNode;
            foreach (Attached attached in m_host.m_attached)
            {
                foreach (GuiWindowData.Pane pane in attached.Data.Panes)
                {
                    if (!ReferenceEquals(pane.Root, root))
                    {
                        continue;
                    }

                    StyleManager styles = pane.Styles ?? m_host.m_styles;
                    styles.MediaContext = pane.Root!.MediaContext;
                    styles.ApplyNewSubtree(node);
                    return;
                }
            }

            // A root the host does not hold: its own sheet.
            m_host.m_styles.ApplyNewSubtree(node);
        }
    }
}
