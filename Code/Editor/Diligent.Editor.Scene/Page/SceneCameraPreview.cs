using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Engine.Render;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.RHI;
using Diligent.Render;
using Diligent.Scenes;
using GuiImage = Diligent.GUI.Image;
using GuiViewport = Diligent.GUI.Viewport;

namespace Diligent.Editor.Scene;

// The camera preview in the HUD's bottom end (the mock's scene.xml): what a scene camera sees while
// the scene is edited from elsewhere. It shows the selected camera, or the one pinned (a pin wins
// while its entity is alive and still a camera; a stale pin clears itself, CameraPreview.Resolve's
// decision), titled with that camera's name and icon, its picture at the camera's own aspect. The
// picture is a second view of the scene through the camera, keyed by the preview's own viewport, so
// the editor's grid, gizmos and markers (the main view's debug list) never show in it, nor the main
// view's shading override. It takes no input: the main view keeps the pointer under it.

/// What the camera preview works over: borrowed.
public struct SceneCameraPreviewServices
{
    public SceneEditContext? Edit;

    /// The camera's icon; null: the generic one.
    public EditorIcons? Icons;

    /// Null: nothing renders (a test).
    public RenderSubsystem? Render;

    public SceneCameraPreviewServices()
    {
    }
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "The GUI tree holds the picture's viewport; it goes with the pane, as the Beef's reference did.")]
public sealed class SceneCameraPreview
{
    /// The picture's width: the panel's 200 px less its padding (editor.css, .camera-preview).
    public const float PictureWidth = 194.0f;

    private readonly SceneCameraPreviewServices m_services;
    private readonly GuiViewport m_view;

    // The pane's: the tree holds them.
    private readonly Node? m_panel;
    private readonly GuiImage? m_icon;
    private readonly Label? m_name;
    private readonly Diligent.GUI.Button? m_pin;

    /// The camera shown (nil: none).
    private Guid m_target = Guid.Empty;

    /// The camera pinned (nil: the selection's).
    private Guid m_pinned = Guid.Empty;

    private Float2 m_size = Float2.Zero;

    /// The preview over the edit context's scene in `pane` (the markup's `camera-preview`,
    /// `camera-preview-view`, `camera-preview-icon`, `camera-preview-name` and
    /// `camera-preview-pin`, by id). `pane` is borrowed.
    public SceneCameraPreview(SceneCameraPreviewServices services, Node pane)
    {
        ArgumentNullException.ThrowIfNull(pane);

        m_services = services;
        m_view = new GuiViewport
        {
            ClearColor = new Color(0.0f, 0.0f, 0.0f, 1.0f),
            TabFocusable = false,

            // The main view keeps the pointer under it.
            HitTestVisible = false,
        };

        m_view.AddClass("camera-preview-picture");
        m_panel = pane.FindElement("camera-preview");
        m_icon = pane.FindElement("camera-preview-icon") as GuiImage;
        m_name = pane.FindElement("camera-preview-name") as Label;
        m_pin = pane.FindElement("camera-preview-pin") as Diligent.GUI.Button;

        Node? holder = pane.FindElement("camera-preview-view");
        if (holder != null)
        {
            _ = holder.AddChild(m_view);
        }

        if (m_panel != null)
        {
            // Until a camera is shown.
            m_panel.Displayed = false;
        }

        m_pin?.SetOnClick(TogglePin);
    }

    // === What it shows (for tests) ===

    public bool IsShown => (m_panel != null) && m_panel.Displayed && (m_target != Guid.Empty);

    public Guid Target => m_target;

    public Guid Pinned => m_pinned;

    public string Title => ((m_name != null) && IsShown) ? m_name.Text : string.Empty;

    /// The picture's size in the layout's pixels.
    public Float2 PictureSize => m_size;

    public GuiViewport Picture => m_view;

    /// Drawn by `host` from now on (null: not hosted, a test).
    public void HostIn(GuiHost? host)
    {
        if (host != null)
        {
            m_view.HostIn(host);
        }
    }

    /// Once a frame: which camera, its title and aspect, shown or hidden.
    public void Update()
    {
        SceneEditContext? edit = m_services.Edit;
        if (edit == null)
        {
            return;
        }

        Diligent.Scenes.Scene scene = edit.Scene;
        Selection<Guid> selection = edit.EntitySelection;
        Guid selected = (!selection.IsEmpty && IsCamera(selection.Primary))
            ? selection.Primary
            : Guid.Empty;

        // Resolve's decision, over the live scene: a pin wins while its entity is alive and still a
        // camera, else the selection when it is a camera. The pin is kept by guid (a handle does
        // not outlive a reload), so a stale one (its entity gone, or no longer a camera) is cleared
        // here and the decision sees no pin.
        if (!IsCamera(m_pinned))
        {
            m_pinned = Guid.Empty;
        }

        EntityHandle selectedAt = (selected == Guid.Empty)
            ? EntityHandle.Invalid
            : scene.FindEntity(selected);
        EntityHandle pinnedAt = (m_pinned == Guid.Empty)
            ? EntityHandle.Invalid
            : scene.FindEntity(m_pinned);
        CameraPreviewResolution resolved = CameraPreview.Resolve(selectedAt,
            selectedAt.IsAssigned, pinnedAt, pinnedAt.IsAssigned);
        m_target = resolved.Visible ? scene.GetEntityId(resolved.Target) : Guid.Empty;

        if ((m_panel != null) && (m_panel.Displayed != (m_target != Guid.Empty)))
        {
            m_panel.Displayed = m_target != Guid.Empty;
        }

        if (m_target == Guid.Empty)
        {
            return;
        }

        // Titled with its camera: its name, the camera's icon.
        string name = scene.GetEntityName(scene.FindEntity(m_target));
        if (m_name != null)
        {
            m_name.Text = (name.Length == 0) ? "(unnamed)" : name;
        }

        if ((m_icon != null) && (m_services.Icons != null))
        {
            TypeIcon icon = m_services.Icons.For(typeof(CameraComponent), "");
            m_icon.Source = icon.Source;
            if ((icon.Class.Length > 0) && !m_icon.HasClass(icon.Class))
            {
                m_icon.AddClass(icon.Class);
            }
        }

        if (m_pin != null)
        {
            bool on = (m_pinned != Guid.Empty) && (m_pinned == m_target);
            if (on != m_pin.HasClass("checked"))
            {
                if (on)
                {
                    m_pin.AddClass("checked");
                }
                else
                {
                    m_pin.RemoveClass("checked");
                }
            }

            m_pin.Tooltip = on
                ? "Unpin: show the selected camera again"
                : "Pin: keep showing this camera";
        }

        // At the camera's aspect, kept sensible (a thin strip or a tower helps no one).
        ref CameraComponent camera = ref CameraOf(m_target);
        bool has = !Unsafe.IsNullRef(ref camera);
        float aspect = System.Math.Clamp((has && (camera.Aspect > 0.0f))
            ? camera.Aspect
            : (16.0f / 9.0f), 0.5f, 3.0f);
        Float2 size = new Float2(PictureWidth,
            Diligent.Core.Math.Round(PictureWidth / aspect));
        if ((size.X != m_size.X) || (size.Y != m_size.Y))
        {
            m_size = size;
            m_view.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(size.X);
                s.Height = LayoutLength.Px(size.Y);
            });
        }
    }

    /// Pins the camera shown, or unpins it when it is the pinned one.
    public void TogglePin()
    {
        if ((m_pinned != Guid.Empty) && (m_pinned == m_target))
        {
            m_pinned = Guid.Empty;
        }
        else if (m_target != Guid.Empty)
        {
            m_pinned = m_target;
        }

        Update();
    }

    /// This frame's picture (inside the renderer's bracket): nothing while hidden.
    public void Render(ref FrameContext frame)
    {
        RenderSubsystem? render = m_services.Render;
        if (!frame.Valid || (render == null) || !render.IsReady || (m_services.Edit == null)
            || (m_target == Guid.Empty))
        {
            return;
        }

        if (!m_view.IsReady || !m_view.IsTreeVisible || (m_view.RenderWidth == 0)
            || (m_view.RenderHeight == 0))
        {
            return;
        }

        ref CameraComponent camera = ref CameraOf(m_target);
        if (Unsafe.IsNullRef(ref camera))
        {
            return;
        }

        Diligent.Scenes.Scene scene = m_services.Edit.Scene;
        uint w = m_view.RenderWidth;
        uint h = m_view.RenderHeight;
        CameraOverride cameraOverride = CameraPreview.BuildOverride(camera,
            scene.GetWorldMatrix(scene.FindEntity(m_target)));
        TargetState target = new TargetState
        {
            Texture = m_view.ColorTexture,
            CurrentState = m_view.ColorState,
            FinalState = ResourceState.ShaderRead,
        };

        // Keyed by the preview's own viewport: its debug list is empty, so the editor's overlays
        // (drawn into the main view's) never show here; no shading override, the game's look.
        render.RenderScene(scene, m_view.ColorView, m_view.ColorFormat, w, h,
            new ViewportRect(0, 0, w, h), cameraOverride, target, null, m_view);
        m_view.ColorState = ResourceState.ShaderRead;
    }

    /// The live camera component of `entity`, or a NULL REF where the Beef answered a null
    /// pointer.
    private ref CameraComponent CameraOf(Guid entity)
    {
        if ((m_services.Edit == null) || (entity == Guid.Empty))
        {
            return ref Unsafe.NullRef<CameraComponent>();
        }

        Diligent.Scenes.Scene scene = m_services.Edit.Scene;
        EntityHandle e = scene.FindEntity(entity);
        CameraComponentManager? cameras = scene.GetSystem<CameraComponentManager>();
        if (!e.IsAssigned || !scene.IsValid(e) || (cameras == null))
        {
            return ref Unsafe.NullRef<CameraComponent>();
        }

        return ref cameras.Edit(e);
    }

    private bool IsCamera(Guid entity) => !Unsafe.IsNullRef(ref CameraOf(entity));
}
