using System;
using Diligent.Core;
using Diligent.Editor.Camera;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.RHI;
using Diligent.Render;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Shell;

namespace Diligent.Editor.Preview;

/// The shared 3D-preview substrate for the asset pages (mesh, clip, skeleton, material, particle,
/// animgraph, collision): a GUI Viewport the GUI host binds, places and routes, a private preview
/// Scene with simulation off in its own SceneManager, and an EditorCamera flown as the scene view's
/// is (the mouse while it is hovered or holds a press, the keyboard only with the focus), F framing.
/// A page holds one instead of hand-rolling it: populate Scene with its entities, drive Update from
/// OnUpdate and RenderFrame from OnRenderWindow, put View in its markup, draw overlays into
/// SceneDebugDraw.
public sealed class PreviewViewport : IDisposable
{
    /// The backdrop every preview shares (sRGB), a page's own only where it must differ.
    public static readonly Color Backdrop = new Color(0.349f, 0.366f, 0.396f, 1.0f);

    /// This preview's own scene group.
    private readonly SceneManager m_sceneManager = new SceneManager();

    /// A preview looks at one asset close up: a nearer near plane and a shorter reach than the scene
    /// view's.
    private readonly EditorCamera m_camera = new EditorCamera { NearZ = 0.05f, FarZ = 500.0f };

    private readonly Viewport m_view;

    private SceneSubsystem? m_scenes;
    private readonly RenderSubsystem? m_render;
    private Scene? m_scene;

    /// Builds the viewport and a private preview scene named `sceneName` ("mesh.preview"), hosted by
    /// `gui` (null: not hosted, a test: it neither draws nor takes input). `host` and `gui` are
    /// borrowed.
    public PreviewViewport(IApplicationHost host, GuiHost? gui, string sceneName)
    {
        ArgumentNullException.ThrowIfNull(host);
        m_scenes = host.Subsystems.GetSubsystem<SceneSubsystem>();
        m_render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (m_scenes != null)
        {
            m_scenes.RegisterManager(m_sceneManager);
            m_scene = m_sceneManager.CreateScene(sceneName);
            m_scene.SetSimulationEnabled(false);
        }

        m_view = new Viewport();
        m_view.AddClass("preview-view");
        m_view.ClearColor = Backdrop;
        if (gui != null)
        {
            m_view.HostIn(gui);
        }
    }

    public bool IsValid => m_scene != null;

    public Scene? Scene => m_scene;

    /// The viewport, for a page's markup to hold.
    public Viewport View => m_view;

    public EditorCamera Camera => m_camera;

    /// The overlay draw target for this preview scene; valid only while IsValid and the render
    /// subsystem is present.
    public DebugDraw SceneDebugDraw => m_render!.DebugScene(m_scene!);

    /// The key the preview's views are drawn with: a page gives the preview a quality level of its
    /// own under it (RenderSubsystem.SetViewportQuality; a Render Quality page previews its level so)
    /// and clears it when it closes.
    ///
    /// THE VIEWPORT ITSELF, where the Beef passed its address: the renderer keys views by an opaque
    /// object here, so the identity needs no pointer.
    public object ViewportKey => this;

    /// Starts over with an empty scene, the old one and everything in it destroyed: a page that
    /// previews on other content (a profile on one of the project's scenes) swaps it. Null when the
    /// viewport has no scenes to make one in.
    public Scene? ResetScene()
    {
        if (m_scenes == null)
        {
            return null;
        }

        string name = (m_scene != null) ? m_scene.Name : "preview";
        if (m_scene != null)
        {
            m_sceneManager.DestroyScene(m_scene);
        }

        m_scene = m_sceneManager.CreateScene(name);
        m_scene.SetSimulationEnabled(false);
        return m_scene;
    }

    /// The camera framed on a sphere at `center` of `radius`, eased there.
    public void Frame(Float3 center, float radius) => m_camera.FrameBounds(center, radius);

    /// The backdrop (Backdrop by default). sRGB, as every colour is entered.
    public void SetClearColor(Color color) => m_view.ClearColor = color;

    /// Off by default: static previews pose their content directly. The particle page turns it on so
    /// the effect runs.
    public void SetSimulationEnabled(bool enabled) => m_scene?.SetSimulationEnabled(enabled);

    /// 1 is real time, 0 paused; this preview's own SceneManager only.
    public void SetTimeScale(float scale) => m_sceneManager.TimeScale = scale;

    /// Per-frame input and camera drive, from the page's OnUpdate before anything reads the camera.
    /// True when F was pressed over it this frame (the page frames what it shows).
    public bool Update(float dt)
    {
        InputSurface? surface = m_view.HostedSurface;
        bool frame = false;
        if (IsActive)
        {
            IKeyboard? keyboard = Keyboard;
            m_camera.Update(keyboard, m_view.Mouse, dt);

            // An orbit, look or pan drag: the pointer locked meanwhile, ended with the press.
            surface?.SetPointerLock(m_camera.WantsPointerLock);

            // F frames, as the scene view's does (not while the camera flies on WASD).
            frame = (keyboard != null) && keyboard.IsKeyPressed(Shell.KeyCode.F)
                && !m_camera.WantsPointerLock;
        }
        else
        {
            // Losing the input releases a captured fly at once.
            m_camera.ReleaseCapture(m_view.Mouse);
            surface?.SetPointerLock(false);
        }

        // A framing glides on either way.
        m_camera.Advance(dt);
        return frame;
    }

    /// Renders the preview scene into the viewport, from the page's OnRenderWindow: nothing while
    /// hidden (a tab not in front) or not placed yet.
    public void RenderFrame(ref FrameContext frame)
    {
        if (!frame.Valid || (m_render == null) || !m_render.IsReady || (m_scene == null))
        {
            return;
        }

        if (!m_view.IsReady || !m_view.IsTreeVisible || (m_view.RenderWidth == 0)
            || (m_view.RenderHeight == 0))
        {
            return;
        }

        uint w = m_view.RenderWidth;
        uint h = m_view.RenderHeight;

        ViewCamera camera = new ViewCamera();
        camera.View = Float4x4.LookAtRH(m_camera.Position, m_camera.Position + m_camera.Forward,
            m_camera.Up);
        camera.Projection = m_camera.Projection(w / (float)h);
        camera.Position = m_camera.Position;
        camera.FarZ = m_camera.FarZ;

        CameraOverride cameraOverride = new CameraOverride();
        cameraOverride.Camera = camera;

        // The viewport's colour is a UI colour (sRGB); the render view takes linear.
        RHI.ClearColor clear = m_view.LinearClearColor;
        cameraOverride.ClearColor = new Color(clear.R, clear.G, clear.B, clear.A);

        // The graph imports the colour target and owns its transitions: from the viewport's state to
        // ShaderRead for the GUI to sample.
        TargetState targetState = new TargetState(m_view.ColorTexture, m_view.ColorState,
            ResourceState.ShaderRead);

        // Keyed by this viewport (ViewportKey), so a level a page gives it reaches its views alone.
        m_render.RenderScene(m_scene, m_view.ColorView, m_view.ColorFormat, w, h,
            new ViewportRect(0, 0, w, h), cameraOverride, targetState, null, ViewportKey);
        m_view.ColorState = ResourceState.ShaderRead;
    }

    /// Destroys the preview scene and lets the camera go, from the page's OnClose.
    public void Shutdown()
    {
        m_camera.ReleaseCapture(m_view.Mouse);
        if (m_scene != null)
        {
            m_sceneManager.DestroyScene(m_scene);
            m_scene = null;
        }

        if (m_scenes != null)
        {
            m_scenes.UnregisterManager(m_sceneManager);
            m_scenes = null;
        }
    }

    /// The Beef's destructor called Shutdown; a C# owner of a disposable scene manager says so.
    public void Dispose()
    {
        Shutdown();
        m_sceneManager.Dispose();
    }

    /// Its content has the input: hovered, focused, or holding a press (a look drag, its pointer
    /// locked and hidden, may drift off it).
    private bool IsActive
    {
        get
        {
            InputSurface? surface = m_view.HostedSurface;
            return m_view.Hovered || m_view.IsFocused || ((surface != null) && surface.Captured);
        }
    }

    /// The keyboard while it has the focus or holds a press; null otherwise.
    private IKeyboard? Keyboard
    {
        get
        {
            InputSurface? surface = m_view.HostedSurface;
            return (m_view.IsFocused || ((surface != null) && surface.Captured))
                ? m_view.Keyboard
                : null;
        }
    }
}
