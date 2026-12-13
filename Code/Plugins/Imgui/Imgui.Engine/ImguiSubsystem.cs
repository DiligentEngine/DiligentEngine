using System;
using CImGui;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Graphics;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Shaders;
using Diligent.Shell;
using Diligent.VFS;
using static CImGui.CImGuiNative;

namespace Imgui;

/// The debug interface as a SUBSYSTEM: the context owns it, and an application opens each frame
/// with NewFrame and builds its widgets.
///
/// Where the application has a render subsystem, the interface is one of its screen overlays,
/// drawn over the game's screens in the shared overlay pass and turned with the window when the
/// swapchain is pre-rotated. An application without one calls Render after its scene, which
/// draws onto the frame's target in a pass of its own.
///
/// Self contained on purpose, with its own shader host: a debug overlay that depended on the
/// renderer's shaders could not be used to debug the renderer.
public sealed unsafe class ImguiSubsystem : Subsystem, IScreenOverlay, IDisposable
{
    /// Above the game's screens (the GUI draws at 10): a debugging interface stays on top.
    public const int ImguiOverlayOrder = 100;

    private readonly ShaderSystemHost m_shaderHost = new ShaderSystemHost();
    private readonly IDevice m_device;
    private readonly uint m_framesInFlight;

    /// BORROWED, and where the overlay's shaders come from.
    private readonly IFileSystem? m_dataFileSystem;

    private ImguiRenderer? m_renderer;
    private ImGuiContext* m_context;

    /// The window's size at the last render or overlay, because the display size a frame is
    /// BUILT with has to be known before that frame is recorded.
    private uint m_width = 1280;
    private uint m_height = 720;

    private bool m_frameOpen;

    /// The interface's frame was closed (rendered) since the last NewFrame.
    private bool m_drawReady;

    /// PrepareOverlay readied the view the overlay's Render draws.
    private bool m_overlayPrepared;

    /// The render subsystem drawing the interface as an overlay, BORROWED; null where the
    /// application calls Render itself.
    private RenderSubsystem? m_overlayHost;

    /// The data mount is BORROWED: the application owns it and outlives this.
    public ImguiSubsystem(IDevice device, uint framesInFlight, IFileSystem? dataFileSystem)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_framesInFlight = (framesInFlight < 1) ? 1 : framesInFlight;
        m_dataFileSystem = dataFileSystem;
    }

    public bool IsReady { get; private set; }

    /// Whether a render subsystem draws the interface as one of its screen overlays.
    public bool IsOverlay => m_overlayHost != null;

    public int OverlayOrder => ImguiOverlayOrder;

    /// Opens a frame: the display size, the step, the input, and then the frame itself. Call it
    /// at the top of the update, before building anything.
    public void NewFrame(IInputManager? input, float deltaTime)
    {
        if (!IsReady)
        {
            return;
        }

        // A frame opened last time and never rendered, which happens when the swapchain handed
        // back nothing and the render was skipped. Close it rather than open a second.
        if (m_frameOpen)
        {
            igEndFrame();
            m_frameOpen = false;
        }

        m_drawReady = false;

        ImGuiIO* io = igGetIO_Nil();
        io->DisplaySize.x = m_width;
        io->DisplaySize.y = m_height;
        io->DeltaTime = (deltaTime > 0.0f) ? deltaTime : (1.0f / 60.0f);
        FeedInput(io, input);

        igNewFrame();
        m_frameOpen = true;
    }

    /// Closes the frame and draws it over what the application already rendered, for an
    /// application whose render subsystem does not draw it as an overlay. Does nothing where
    /// the overlay pass draws it.
    public void Render(ref FrameContext frame)
    {
        if (!IsReady || (m_overlayHost != null))
        {
            return;
        }

        // Kept BALANCED even when the open was skipped, because the library asserts on a
        // render with no frame rather than ignoring it.
        if (!m_frameOpen)
        {
            igNewFrame();
        }

        m_frameOpen = false;
        igRender();

        m_width = frame.Width;
        m_height = frame.Height;

        // The swap chain as well as the window: a window whose chain went with a device loss has
        // no format to build a pipeline against, where the Beef's non-nullable field could not
        // say so.
        if ((frame.Encoder == null) || !frame.BackbufferView.IsValid || (frame.Window == null)
            || (frame.Window.Swap == null))
        {
            return;
        }

        m_renderer?.Render(frame.Encoder, frame.BackbufferView, frame.Window.Swap.Format,
            frame.Width, frame.Height, igGetDrawData(), frame.FrameIndex);
    }

    /// Closes the frame's interface (once, however many targets the overlay pass draws this
    /// frame) and readies it for the view, laying it out at the window's size from the next
    /// frame on.
    public void PrepareOverlay(ICommandEncoder encoder, ScreenOverlayView view)
    {
        m_overlayPrepared = false;
        if (!IsReady || (m_renderer == null))
        {
            return;
        }

        Float2 window = view.WindowSize;
        m_width = (uint)window.X;
        m_height = (uint)window.Y;
        if (m_frameOpen)
        {
            igRender();
            m_frameOpen = false;
            m_drawReady = true;
        }

        if (!m_drawReady)
        {
            // No NewFrame since the last frame drawn: nothing new to show.
            return;
        }

        Float2 target = new Float2(view.Width, view.Height);
        m_overlayPrepared = m_renderer.Prepare(encoder, view.TargetFormat,
            view.DepthStencilFormat, target, view.WindowToTargetTransform, igGetDrawData(),
            view.FrameIndex);
    }

    public void Render(IRenderPassEncoder encoder, ScreenOverlayView view)
    {
        if (!m_overlayPrepared || (m_renderer == null))
        {
            return;
        }

        m_overlayPrepared = false;
        m_renderer.Draw(encoder, igGetDrawData(), view.PreRotation, view.WindowSize, view.Width,
            view.Height);
    }

    /// The subsystem's own teardown runs through OnShutdown; this is what a host that owns the
    /// subsystem outside a manager calls, and what the plugin part's Unload uses.
    public void Dispose() => OnShutdown();

    protected override void OnInit()
    {
        // Cooked shaders from the pack where there is one, and the compiler over the shader
        // tree where there is not. With neither, the overlay stays INERT rather than failing
        // the application that registered it.
        if (m_shaderHost.Initialize(m_device, m_dataFileSystem).IsError)
        {
            return;
        }

        if (m_shaderHost.System == null)
        {
            return;
        }

        m_context = igCreateContext(null);

        ImGuiIO* io = igGetIO_Nil();

        // No layout file unless an application asks for one.
        io->IniFilename = null;

        // The renderer SERVICES texture requests, which is how this version of the library
        // hands its font atlas over: without the flag it would try to keep one itself, and
        // 1.92's legacy path LOCKS THE ATLAS and preloads every glyph range, from which a
        // headless frame never returns (cimgui.Net's own suite found that the hard way).
        io->BackendFlags |= (int)ImGuiBackendFlags.ImGuiBackendFlags_HasMouseCursors
            | (int)ImGuiBackendFlags.ImGuiBackendFlags_RendererHasTextures;
        _ = ImFontAtlas_AddFontDefault(io->Fonts, null);
        igStyleColorsDark(null);

        ImguiRenderer renderer = new ImguiRenderer(m_device, m_shaderHost.System,
            m_framesInFlight);
        if (renderer.Initialize().IsError)
        {
            renderer.Dispose();
            return;
        }

        m_renderer = renderer;
        IsReady = true;
    }

    /// Draws as a screen overlay where there is a render subsystem; headless and plain
    /// applications have none, and call Render.
    protected override void OnReady()
    {
        if (!IsReady || (Manager == null) || (m_overlayHost != null))
        {
            return;
        }

        m_overlayHost = Manager.GetSubsystem<RenderSubsystem>();
        m_overlayHost?.RegisterOverlay(this);
    }

    protected override void OnShutdown()
    {
        if (m_overlayHost != null)
        {
            m_overlayHost.UnregisterOverlay(this);
            m_overlayHost = null;
        }

        // IDLE first: the renderer's buffers and textures are still referenced by frames the
        // device has not finished.
        m_device.WaitIdle();

        if (m_renderer != null)
        {
            m_renderer.Dispose();
            m_renderer = null;
        }

        if (m_context != null)
        {
            igDestroyContext(m_context);
            m_context = null;
        }

        m_shaderHost.Shutdown();
        IsReady = false;
    }

    /// The pointer and the keys the interface needs, taken from the shell's own state rather
    /// than from an event queue: the overlay only cares what is held NOW.
    ///
    /// A C bool is a BYTE through this binding (cimgui.Net's divergence), so each held state is
    /// handed over as 0 or 1.
    private static void FeedInput(ImGuiIO* io, IInputManager? input)
    {
        if (input == null)
        {
            return;
        }

        IMouse mouse = input.Mouse;
        {
            ImGuiIO_AddMousePosEvent(io, mouse.X, mouse.Y);
            ImGuiIO_AddMouseButtonEvent(io, 0, Held(mouse.IsButtonDown(MouseButton.Left)));
            ImGuiIO_AddMouseButtonEvent(io, 1, Held(mouse.IsButtonDown(MouseButton.Right)));
            ImGuiIO_AddMouseButtonEvent(io, 2, Held(mouse.IsButtonDown(MouseButton.Middle)));

            float scrollX = mouse.ScrollX;
            float scrollY = mouse.ScrollY;
            if ((scrollX != 0.0f) || (scrollY != 0.0f))
            {
                ImGuiIO_AddMouseWheelEvent(io, scrollX, scrollY);
            }
        }

        IKeyboard keyboard = input.Keyboard;

        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiMod_Ctrl,
            Held(keyboard.IsKeyDown(KeyCode.LeftCtrl) || keyboard.IsKeyDown(KeyCode.RightCtrl)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiMod_Shift,
            Held(keyboard.IsKeyDown(KeyCode.LeftShift)
                || keyboard.IsKeyDown(KeyCode.RightShift)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiMod_Alt,
            Held(keyboard.IsKeyDown(KeyCode.LeftAlt) || keyboard.IsKeyDown(KeyCode.RightAlt)));

        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiKey_Tab, Held(keyboard.IsKeyDown(KeyCode.Tab)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiKey_LeftArrow,
            Held(keyboard.IsKeyDown(KeyCode.Left)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiKey_RightArrow,
            Held(keyboard.IsKeyDown(KeyCode.Right)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiKey_UpArrow, Held(keyboard.IsKeyDown(KeyCode.Up)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiKey_DownArrow,
            Held(keyboard.IsKeyDown(KeyCode.Down)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiKey_Enter,
            Held(keyboard.IsKeyDown(KeyCode.Return)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiKey_Escape,
            Held(keyboard.IsKeyDown(KeyCode.Escape)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiKey_Backspace,
            Held(keyboard.IsKeyDown(KeyCode.Backspace)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiKey_Delete,
            Held(keyboard.IsKeyDown(KeyCode.Delete)));
        ImGuiIO_AddKeyEvent(io, ImGuiKey.ImGuiKey_Space,
            Held(keyboard.IsKeyDown(KeyCode.Space)));
    }

    private static byte Held(bool down) => down ? (byte)1 : (byte)0;
}
