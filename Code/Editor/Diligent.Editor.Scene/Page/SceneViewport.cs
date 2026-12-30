using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Camera;
using Diligent.Editor.ViewportTools;
using Diligent.Engine.Render;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Input;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Run;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Shell;
using static Diligent.Core.Math;
using GuiViewport = Diligent.GUI.Viewport;
using KeyCode = Diligent.Shell.KeyCode;
using MouseButton = Diligent.Shell.MouseButton;

namespace Diligent.Editor.Scene;

// A scene page's viewport: the GUI's Viewport the scene is drawn into by the real renderer, through
// a camera override, in the app's one renderer bracket before the GUI's frame (the render graph
// imports the colour target in the viewport's state and leaves it ready to sample, so the widget
// keeps it); the editor camera flying on the viewport's input, the mouse while it is hovered or
// holds a press, the keyboard only while it has the focus (a click focuses it), so keys typed in a
// field elsewhere never fly it; GPU picking keyed by the viewport; the capture of what it shows (an
// agent's screenshot, the project's picture); and framing entities. A hidden viewport (a tab not in
// front) renders nothing. Out of the page's class.

/// What a viewport draws with: the context's subsystems, borrowed; null renders nothing (a test).
public struct SceneViewportServices
{
    public RenderSubsystem? Render;
    public Diligent.Engine.GUI.GuiSubsystem? GameGui;

    public SceneViewportServices()
    {
    }
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "The page's pane holds the view; Close ends the capture, as the Beef's destructor did.")]
public sealed class SceneViewport
{
    private readonly SceneViewportServices m_services;

    /// The GUI's viewport; the page's pane holds it.
    private readonly GuiViewport m_view;

    private readonly EditorCamera m_camera = new EditorCamera();
    private readonly ViewportPicker m_picker;
    private readonly ViewportCaptureRecorder m_capture = new ViewportCaptureRecorder();

    private bool m_cleanCapture;

    /// Render added the view this frame, at:
    private bool m_renderedThisFrame;
    private uint m_captureWidth;
    private uint m_captureHeight;

    /// A playtest's devices (BeginScripted); null while none runs.
    private ScriptedInputSource? m_scripted;
    private double m_scriptedTime;
    private bool m_scriptedEnding;
    private bool m_scriptedReleased;

    public SceneViewport(SceneViewportServices services)
    {
        m_services = services;
        m_picker = new ViewportPicker(this);
        m_view = new GuiViewport
        {
            // sRGB, like every UI colour.
            ClearColor = new Color(0.349f, 0.366f, 0.396f, 1.0f),
        };

        m_view.AddClass("scene-view");

        // Start framed on the origin (the grid's centre), the orbit's pivot there, the horizon
        // level.
        m_camera.LookAt(Float3.Zero);
    }

    public GuiViewport View => m_view;

    public EditorCamera Camera => m_camera;

    /// The renderer it draws with; null in a host with none.
    public RenderSubsystem? Renderer => m_services.Render;

    public IViewportPicker Picker => m_picker;

    /// What its debug list and its picks are keyed by. THE BEEF KEYED THEM BY THE WIDGET'S
    /// ADDRESS; the renderer takes an object key here, and the widget is that object.
    public object Key => m_view;

    /// Whether it is on screen with targets to draw into.
    public bool IsShown => m_view.IsReady && m_view.IsTreeVisible && (m_view.RenderWidth > 0)
        && (m_view.RenderHeight > 0);

    /// Whether its content has the input this frame: hovered, focused, or holding a press (a look
    /// drag, its pointer locked and hidden, may drift off it).
    public bool IsActive
    {
        get
        {
            if (m_scripted != null)
            {
                // A playtest of the view holds it.
                return true;
            }

            InputSurface? surface = m_view.HostedSurface;
            return m_view.Hovered || m_view.IsFocused
                || ((surface != null) && surface.Captured);
        }
    }

    public bool IsHovered => (m_scripted != null) ? ScriptedPointerInside : m_view.Hovered;

    /// Whether its content has the keyboard focus (a click into it gives it).
    public bool IsFocused => m_view.IsFocused;

    /// The mouse, in the targets' pixels.
    public IMouse? Mouse => (m_scripted != null) ? m_scripted.Mouse : m_view.Mouse;

    /// The keyboard while it has the focus or holds a press; null otherwise.
    public IKeyboard? Keyboard
    {
        get
        {
            if (m_scripted != null)
            {
                // As if focused: the playtest's keys are the view's.
                return m_scripted.Keyboard;
            }

            InputSurface? surface = m_view.HostedSurface;
            return (m_view.IsFocused || ((surface != null) && surface.Captured))
                ? m_view.Keyboard
                : null;
        }
    }

    /// Whether Shift is held for what the pointer does over the view (a brush's Shift + wheel
    /// resize, a Shift click): read with the pointer, so it holds while the keys' focus is
    /// elsewhere (the brush's own panel, picked a moment ago).
    public bool ShiftHeld
    {
        get
        {
            if (m_scripted != null)
            {
                return ShiftHeldOver(m_scripted.Keyboard, null, true);
            }

            InputSurface? surface = m_view.HostedSurface;
            return ShiftHeldOver(Keyboard, surface?.Raw?.Keyboard, m_view.Hovered);
        }
    }

    public bool ZoomedThisFrame => m_camera.ZoomedThisUpdate;

    /// Seconds the playtest has run; negative when none does.
    public double ScriptedTime => (m_scripted != null) ? m_scriptedTime : -1.0;

    /// Alt orbit, right button fly, or the Tab captured fly (which owns WASD too).
    public bool CameraOwnsInput
    {
        get
        {
            IMouse? mouse = Mouse;
            IKeyboard? keyboard = Keyboard;
            return ((keyboard != null)
                    && (keyboard.IsKeyDown(KeyCode.LeftAlt) || keyboard.IsKeyDown(KeyCode.RightAlt)))
                || ((mouse != null) && mouse.IsButtonDown(MouseButton.Right))
                || m_camera.MouseCaptured;
        }
    }

    /// The overlays' debug list (this viewport's own, never another view's of the scene); null with
    /// no renderer.
    public DebugDraw? Overlay => m_services.Render?.DebugView(Key);

    /// The frame an armed clean capture records: the overlays held back.
    public bool CleanCaptureFrame => m_cleanCapture && m_capture.Armed;

    public ViewportCapture LastCapture => m_capture.State;

    /// A playtest's pointer is over the view while it is inside its targets.
    private bool ScriptedPointerInside
    {
        get
        {
            IMouse? mouse = m_scripted!.Mouse;
            return (mouse != null) && (mouse.X >= 0.0f) && (mouse.Y >= 0.0f)
                && (mouse.X < m_view.RenderWidth) && (mouse.Y < m_view.RenderHeight);
        }
    }

    /// Whether Shift is held for what the pointer does over a view: the keyboard the view has while
    /// focused, else, while the pointer is over it, the device's own (a wheel goes where the pointer
    /// is, whatever has the keys). Pure, so tested without a window.
    public static bool ShiftHeldOver(IKeyboard? focused, IKeyboard? device, bool hovered)
    {
        if (focused != null)
        {
            return focused.IsKeyDown(KeyCode.LeftShift) || focused.IsKeyDown(KeyCode.RightShift);
        }

        return hovered && (device != null)
            && (device.IsKeyDown(KeyCode.LeftShift) || device.IsKeyDown(KeyCode.RightShift));
    }

    /// Drawn and given input by `host` from now on (null: not hosted, a test).
    public void HostIn(GuiHost? host)
    {
        if (host != null)
        {
            m_view.HostIn(host);
        }
    }

    /// The camera's frame: flown while the viewport has the input (`wheel` false leaves the wheel to
    /// a tool), released when it has not, its eased framing carried on either way. Whether the
    /// viewport had the input.
    public bool UpdateCamera(float deltaSeconds, bool wheel)
    {
        bool active = IsActive;
        InputSurface? surface = m_view.HostedSurface;
        if (active)
        {
            m_camera.Update(Keyboard, Mouse, deltaSeconds, wheel);

            // An orbit, look or pan drag: the pointer locked meanwhile, granted by the router to
            // this surface alone and ended with the press (not the user's pointer for a playtest's).
            if ((surface != null) && (m_scripted == null))
            {
                surface.SetPointerLock(m_camera.WantsPointerLock);
            }
        }
        else
        {
            // Losing the input releases a captured fly at once (relative mode makes losing it
            // easy).
            m_camera.ReleaseCapture(Mouse);
            surface?.SetPointerLock(false);
        }

        // A framing glides on whether or not the viewport has the input (a hierarchy double click
        // frames while the mouse is over the hierarchy).
        m_camera.Advance(deltaSeconds);
        return active;
    }

    // === A playtest of the view (viewport_run) ===

    /// `source` stands for the devices over the view from now: its mouse in the targets' pixels,
    /// its keys as if the view had the focus, the pointer over the view while inside it. Nothing
    /// real is merged in: where the user's mouse is must not change a playtest. A run already in
    /// hand is dropped for it.
    public void BeginScripted(ScriptedInputSource source)
    {
        m_scripted = source;
        m_scriptedTime = 0;
        m_scriptedEnding = false;
        m_scriptedReleased = false;
    }

    /// Ends it: everything held is let go for a frame (a brush lifts, the camera stops), then the
    /// devices are the view's again.
    public void EndScripted()
    {
        if (m_scripted != null)
        {
            m_scriptedEnding = true;
        }
    }

    /// Once a frame, before the view's input is read: the playtest's next frame.
    public void AdvanceScripted(float deltaSeconds)
    {
        if (m_scripted == null)
        {
            return;
        }

        if (!m_scriptedEnding)
        {
            m_scriptedTime += deltaSeconds;
            m_scripted.Advance(m_scriptedTime);
            return;
        }

        if (!m_scriptedReleased)
        {
            m_scripted.ReleaseAll();
            m_scriptedReleased = true;
            return;
        }

        m_scripted = null;
    }

    /// The camera's ray through the mouse, from its basis (no matrix inverse).
    public bool MouseRay(out GizmoRay outRay)
    {
        outRay = new GizmoRay();

        IMouse? mouse = Mouse;
        uint w = m_view.RenderWidth;
        uint h = m_view.RenderHeight;
        if ((mouse == null) || (w == 0) || (h == 0))
        {
            return false;
        }

        float ndcX = (2.0f * (mouse.X / w)) - 1.0f;
        float ndcY = 1.0f - (2.0f * (mouse.Y / h));
        m_camera.RayThrough(ndcX, ndcY, (float)w / h, out outRay.Origin, out outRay.Direction);
        return true;
    }

    /// The view camera the renderer draws from, at the targets' aspect: from the draw eye (behind
    /// the eye under orthographic); Position stays the eye, for what the renderer measures from it
    /// (foliage fade, terrain, level of detail).
    public ViewCamera RenderCamera()
    {
        uint w = m_view.RenderWidth;
        uint h = m_view.RenderHeight;
        return new ViewCamera
        {
            View = Float4x4.LookAtRH(m_camera.DrawEye, m_camera.DrawEye + m_camera.Forward,
                m_camera.Up),
            Projection = m_camera.Projection((h > 0) ? ((float)w / h) : (16.0f / 9.0f)),
            Position = m_camera.Position,
            FarZ = m_camera.DrawFar,
            PullBack = m_camera.DrawPullBack,
        };
    }

    /// Adds this frame's view of `scene` (inside the renderer's bracket): nothing while hidden or
    /// with no renderer. `debugView` null on a clean capture's frame.
    public void Render(ref FrameContext frame, Diligent.Scenes.Scene scene,
        ViewPostOverride? post, ViewDebugView? debugView)
    {
        RenderSubsystem? render = m_services.Render;
        if (!frame.Valid || (render == null) || !render.IsReady || !IsShown)
        {
            return;
        }

        uint w = m_view.RenderWidth;
        uint h = m_view.RenderHeight;

        // RenderTexture canvases stay live in editing viewports too: an in world screen must not
        // show stale content while its scene is edited (Simulate renders through here as well). The
        // subsystems draw at most once a frame, so several pages share one draw of each.
        m_services.GameGui?.RenderTextures(frame.Encoder!, frame.FrameIndex);

        CameraOverride cameraOverride = new CameraOverride
        {
            Camera = RenderCamera(),
        };

        // The viewport's colour is a UI colour (sRGB); the render view takes linear.
        ClearColor clear = m_view.LinearClearColor;
        cameraOverride.ClearColor = new Color(clear.R, clear.G, clear.B, clear.A);

        // The graph imports the colour target and owns its transitions: from the viewport's state
        // (Undefined right after it is made again) to ShaderRead for the GUI to sample.
        TargetState target = new TargetState
        {
            Texture = m_view.ColorTexture,
            CurrentState = m_view.ColorState,
            FinalState = ResourceState.ShaderRead,
            AlternateView = m_view.ColorAlternateView,
        };

        render.RenderScene(scene, m_view.ColorView, m_view.ColorFormat, w, h,
            new ViewportRect(0, 0, w, h), cameraOverride, target, post, Key, debugView);
        m_view.ColorState = ResourceState.ShaderRead;
        m_renderedThisFrame = true;
        m_captureWidth = w;
        m_captureHeight = h;
    }

    /// Once the renderer has composed the frame (RenderScene only adds the view; EndRendering,
    /// before this, writes the image): draws the screens of `screensOf` over it (a simulating page's
    /// run, as a Game tab draws its run's; null: none), then records a capture asked for.
    public void AfterRender(IApplicationHost host, ref FrameContext frame, IRun? screensOf = null)
    {
        ArgumentNullException.ThrowIfNull(host);

        bool rendered = m_renderedThisFrame;
        m_renderedThisFrame = false;
        if (rendered && (screensOf != null))
        {
            DrawScreens(ref frame, screensOf);
        }

        if (!rendered || !m_capture.Armed || (host.Graphics == null))
        {
            return;
        }

        m_capture.Record(host.Graphics.Raw, frame.Encoder, m_view.ColorTexture,
            m_view.ColorFormat, m_captureWidth, m_captureHeight, ResourceState.ShaderRead,
            frame.Fence, frame.FenceValue);
        m_cleanCapture = false;
    }

    /// A capture recorded last frame, written once the GPU finished the copy.
    public void CompleteCapture(IApplicationHost? host) =>
        m_capture.Complete(host?.Graphics?.Raw);

    /// The next rendered frame to `path`; `clean`, without the editor's overlays.
    public Result RequestCapture(string path, bool clean)
    {
        m_capture.Request(path);
        m_cleanCapture = clean;
        return Result.Ok;
    }

    /// Frames `entities`, each with everything under it, as the scene's systems measure them (a
    /// small box at an entity's place when nothing does); false when none resolves.
    public bool Frame(Diligent.Scenes.Scene scene, ReadOnlySpan<Guid> entities, bool ease)
    {
        ArgumentNullException.ThrowIfNull(scene);

        AABB merged = AABB.Empty();
        bool any = false;
        List<EntityHandle> pending = [];
        foreach (Guid id in entities)
        {
            EntityHandle e = scene.FindEntity(id);
            if (!scene.IsValid(e))
            {
                continue;
            }

            AABB span = AABB.Empty();
            bool measured = false;
            pending.Clear();
            pending.Add(e);
            while (pending.Count > 0)
            {
                EntityHandle current = pending[^1];
                pending.RemoveAt(pending.Count - 1);
                if (scene.EntityWorldBounds(current, out AABB part))
                {
                    span = measured ? Merge(span, part) : part;
                    measured = true;
                }

                for (EntityHandle child = scene.GetFirstChild(current); scene.IsValid(child);
                    child = scene.GetNextSibling(child))
                {
                    pending.Add(child);
                }
            }

            if (!measured)
            {
                // Nothing in it measures (an empty, a light): its place, the marker's size.
                Float4x4 world = scene.GetWorldMatrix(e);
                span = AABB.FromCenterExtents(
                    new Float3(world.M[3][0], world.M[3][1], world.M[3][2]),
                    new Float3(0.35f, 0.35f, 0.35f));
            }

            merged = any ? Merge(merged, span) : span;
            any = true;
        }

        if (!any)
        {
            return false;
        }

        m_camera.FrameSphere(merged.Center(), Length(merged.Extents()), m_camera.FovY, ease);
        return true;
    }

    /// Draws the view at `level` (a quality level previewed), or at the renderer's own level when
    /// null.
    public void SetQualityLevel(RenderQualitySettings? level)
    {
        if (m_services.Render == null)
        {
            return;
        }

        if (level != null)
        {
            m_services.Render.SetViewportQuality(Key, level);
        }
        else
        {
            m_services.Render.ClearViewportQuality(Key);
        }
    }

    /// Before the page goes: the camera never closes captured, the picks keyed by it are cancelled,
    /// a picture recorded and not yet written is written (it waits for the GPU: a save's launcher
    /// picture, the editor closing that same frame, was freed while the copy was still running),
    /// then the readback buffer goes while the device lives.
    public void Close(IApplicationHost? host)
    {
        m_camera.ReleaseCapture(Mouse);
        if (m_services.Render != null)
        {
            m_services.Render.CancelPicks(Key);

            // The key is this view, about to go.
            m_services.Render.ClearViewportQuality(Key);
        }

        if (host?.Graphics?.Raw != null)
        {
            m_capture.Finish(host.Graphics.Raw);
            m_capture.Release(host.Graphics.Raw);
        }
    }

    /// The run's screen tier over the composed view, laid out at the view's own pixels; the shared
    /// tier's overlays draw above it, as in a Game tab. Through the renderer's overlays, which the
    /// GUI is one source of. They take no input: the view's pointer stays the editor's.
    private void DrawScreens(ref FrameContext frame, IRun run)
    {
        RenderSubsystem? render = m_services.Render;
        Diligent.Engine.GUI.GuiSubsystem? gui = m_services.GameGui;
        if ((render == null) || (gui == null) || !render.IsReady || (m_captureWidth == 0)
            || (m_captureHeight == 0))
        {
            return;
        }

        frame.Encoder!.TransitionTexture(m_view.ColorTexture, m_view.ColorState,
            ResourceState.RenderTarget);
        gui.SetRenderRun(run);

        // Through the view's UNORM view: the screen UI blends encoded values, as in the player.
        render.RenderOverlays(frame.Encoder, m_view.ColorView, m_view.ColorFormat,
            m_captureWidth, m_captureHeight, frame.FrameIndex, m_view.ColorAlternateView);
        gui.SetRenderRun(null);
        frame.Encoder.TransitionTexture(m_view.ColorTexture, ResourceState.RenderTarget,
            ResourceState.ShaderRead);
        m_view.ColorState = ResourceState.ShaderRead;
    }

    /// The GPU pick seam the tools see: the renderer's picks keyed by this viewport (the key its
    /// RenderScene carries), hits decoded to entity handles.
    private sealed class ViewportPicker : IViewportPicker
    {
        private readonly SceneViewport m_viewport;
        private readonly PickResult m_result = new PickResult();

        internal ViewportPicker(SceneViewport viewport) => m_viewport = viewport;

        public uint RequestPick(int x, int y, uint width, uint height)
        {
            RenderSubsystem? render = m_viewport.m_services.Render;
            if ((render == null) || !render.IsReady)
            {
                return 0;
            }

            return render.RequestPick(m_viewport.Key, x, y, width, height);
        }

        public bool TryTakePick(uint request, List<EntityHandle> hits)
        {
            ArgumentNullException.ThrowIfNull(hits);

            RenderSubsystem? render = m_viewport.m_services.Render;
            if ((render == null) || !render.TryTakePickResult(request, m_result))
            {
                return false;
            }

            hits.Clear();
            foreach (PickHit hit in m_result.Hits)
            {
                hits.Add(new EntityHandle(hit.EntityIndex, hit.Generation));
            }

            return true;
        }
    }
}
