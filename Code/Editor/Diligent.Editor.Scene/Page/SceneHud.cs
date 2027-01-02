namespace Diligent.Editor.Scene;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Editor.ViewportTools;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.Render;
using Diligent.VG;
using static Diligent.Core.Math;
using GuiImage = Diligent.GUI.Image;

// The scene view's HUD: GUI over the viewport in fixed zones, so nothing meets in a corner, in the
// editor's fonts rather than the debug draw's bitmap one.
//   - top start, the chips, each saying what is on and in the accent while it is off its default:
//     the projection (perspective or orthographic, the six axis views), the shading (Lit, Unlit, the
//     debug terms, the graph's textures through the picker, the effects as what is on, MSAA), the
//     overlays (the grid and its plane, markers, colliders, the LOD tint, the stats);
//   - top end, the stats (frames a second and their time) and the view gizmo, which turns with the
//     camera: a knob looks along its axis, the centre switches the projection (which one is on, the
//     projection chip says);
//   - bottom start, the zoom readout a moment after a wheel zoom, and the active tool's status (the
//     select tool's in parts: its mode, its space, its snap, what is selected).
// The page hands in what the HUD shows and changes; the scene's own overlays (the grid, the gizmos)
// stay drawn into the view.

/// The tripod: six knobs turning with the camera, the positive ones on arms, the centre the
/// projection switch, on a disc (its sheet's background). Its letters are labels; the knobs and arms
/// are drawn.
public sealed class ViewGizmoView : UIWidget
{
    private const float Side = (2.0f * (ViewGizmo.Arm + (0.5f * ViewGizmo.Knob))) + 4.0f;

    private readonly Label[] m_labels = new Label[6];
    private readonly Float3[] m_basis = new Float3[3];

    private ViewGizmoLayout m_layout = new ViewGizmoLayout();
    private bool m_orthographic;
    private bool m_shown;

    // A knob, 6 the centre; -1 none.
    private int m_hovered = -1;

    public ViewGizmoView()
    {
        AddClass("hud-gizmo");
        for (int i = 0; i < 6; i++)
        {
            Label label = new Label();
            label.AddClass("axis-label");
            label.SetTextAlignment(TextHAlign.Center, TextVAlign.Middle);
            label.HitTestVisible = false;
            _ = AddChild(label);
            m_labels[i] = label;
        }

        Tooltip =
            "Click an axis to look along it; the centre switches perspective and orthographic";
    }

    /// A press on a knob (its axis) or the centre.
    public System.Action<Float3>? OnAxis { get; set; }

    public System.Action? OnCentre { get; set; }

    public ViewGizmoLayout Layout => m_layout;

    /// The camera's basis now; laid out again when it turned.
    public void Show(Float3 right, Float3 up, Float3 forward, bool orthographic)
    {
        if (m_shown && (right == m_basis[0]) && (up == m_basis[1]) && (forward == m_basis[2])
            && (orthographic == m_orthographic))
        {
            return;
        }

        m_basis[0] = right;
        m_basis[1] = up;
        m_basis[2] = forward;
        m_orthographic = orthographic;
        m_shown = true;
        RequestLayout();
        Invalidate();
    }

    /// Presses at a point in its own space, as the pointer does (for tests).
    public bool PressAt(Float2 local)
    {
        int hit = ViewGizmo.Hit(m_layout, local.X, local.Y);
        if (hit >= 0)
        {
            OnAxis?.Invoke(m_layout.Poles[hit].Axis);
            return true;
        }

        if (ViewGizmo.HitCentre(m_layout, local.X, local.Y))
        {
            OnCentre?.Invoke();
            return true;
        }

        return false;
    }

    public override Float2 MeasureContent(Float2 available) => new Float2(Side, Side);

    public override void OnLayout()
    {
        Rect content = ContentBounds;
        m_layout = ViewGizmo.LayoutAround(m_basis[0], m_basis[1], m_basis[2],
            new Float2(content.X + (0.5f * Side), content.Y + (0.5f * Side)));

        const float Half = 0.5f * ViewGizmo.Knob;
        for (int i = 0; i < 6; i++)
        {
            ViewGizmoPole pole = m_layout.Poles[i];
            m_labels[i].Text = ViewGizmo.Label(pole);
            if (pole.Positive)
            {
                m_labels[i].RemoveClass("negative");
            }
            else
            {
                m_labels[i].AddClass("negative");
            }

            m_labels[i].Arrange(new Rect(pole.Screen.X - Half, pole.Screen.Y - Half,
                ViewGizmo.Knob, ViewGizmo.Knob));
        }
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);

        // Back to front, so a knob toward the viewer covers the arms and knobs behind it.
        for (int i = 0; i < 6; i++)
        {
            ViewGizmoPole pole = m_layout.Poles[i];
            Color color = ViewGizmo.ColorOf(pole, i == m_hovered);
            if (pole.Positive)
            {
                PathBuilder arm = new PathBuilder();
                arm.MoveTo(m_layout.Center.X, m_layout.Center.Y);
                arm.LineTo(pole.Screen.X, pole.Screen.Y);
                ctx.VG.StrokePath(arm.ToPath(), color,
                    new StrokeStyle(2.0f, VGLineCap.Round, VGLineJoin.Round));
            }

            ctx.VG.FillCircle(pole.Screen, 0.5f * ViewGizmo.Knob, color);
        }

        Color centre = (m_hovered == 6)
            ? new Color(1.0f, 1.0f, 1.0f, 1.0f)
            : new Color(0.75f, 0.75f, 0.75f, 1.0f);
        ctx.VG.FillCircle(m_layout.Center, 0.5f * ViewGizmo.Centre, centre);
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        if (PressAt(ConvertToNodeSpace(e.Position)))
        {
            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        Hover(ConvertToNodeSpace(e.Position));
    }

    protected override void OnMouseLeave(MouseEvent e)
    {
        if (m_hovered != -1)
        {
            m_hovered = -1;
            Invalidate();
        }
    }

    private void Hover(Float2 local)
    {
        int hovered = ViewGizmo.Hit(m_layout, local.X, local.Y);
        if ((hovered < 0) && ViewGizmo.HitCentre(m_layout, local.X, local.Y))
        {
            hovered = 6;
        }

        if (hovered != m_hovered)
        {
            m_hovered = hovered;
            Invalidate();
        }
    }
}

/// The zoom readout's bar: a round measure's length with its end ticks.
public sealed class ScaleBarView : UIWidget
{
    private float m_pixels;

    public ScaleBarView() => HitTestVisible = false;

    public void SetLength(float pixels)
    {
        if (pixels != m_pixels)
        {
            m_pixels = pixels;
            RequestLayout();
        }
    }

    public override Float2 MeasureContent(Float2 available) => new Float2(m_pixels, 8.0f);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);

        Color ink = TextColor;
        float y = localBounds.Y + (0.5f * localBounds.Height);
        ctx.VG.FillRect(new Rectangle(localBounds.X, y - 1.0f, m_pixels, 2.0f), ink);
        ctx.VG.FillRect(new Rectangle(localBounds.X, localBounds.Y, 1.0f, localBounds.Height),
            ink);
        ctx.VG.FillRect(new Rectangle(localBounds.X + m_pixels - 1.0f, localBounds.Y, 1.0f,
            localBounds.Height), ink);
    }
}

/// What a scene HUD asks of its page. The hooks are its own; the rest is borrowed and outlives it.
///
/// THE BEEF HELD POINTERS to the page's post overrides and its quality level, both value types. The
/// port reads and writes them through the page instead, which is what a pointer to a field was for.
public sealed class SceneHudServices
{
    public EditorContext? Context;
    public SceneEditContext? Edit;
    public EditorCamera? Camera;
    public SceneOverlays? Overlays;

    /// The page's post overrides, as they are now and written back.
    public Func<ViewPostOverride>? Post;
    public System.Action<ViewPostOverride>? SetPost;

    public ViewDebugView? DebugView;
    public ViewportToolManager? Tools;

    /// The default tool: its status in parts.
    public IViewportTool? SelectTool;

    public Func<GizmoController?>? Gizmos;

    /// The graph's textures of the last frame, appended; null: none to offer.
    public System.Action<List<DebugResourceInfo>>? DebugResources;

    /// Opens the picker for a request.
    public System.Action<PickerRequest>? Pick;

    /// An overlay changed: the page keeps its view state.
    public System.Action? OverlaysChanged;

    /// Appends the project's quality levels, which the viewport can be drawn at.
    public System.Action<List<ProjectQualityLevel>>? QualityLevels;

    /// The level the viewport is drawn at, the page's; nil draws it at the editor's own level.
    public Func<Guid>? QualityLevel;
    public System.Action<Guid>? SetQualityLevel;
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "The GUI tree owns the gizmo and the bar it adds; they go with the zones.")]
public sealed class SceneHud
{
    // The debug terms the shading's submenu offers (Albedo is Unlit, above them).
    private static readonly (ViewDebugSemantic Semantic, string Label)[] Terms =
    [
        (ViewDebugSemantic.Normal, "Normals"), (ViewDebugSemantic.Roughness, "Roughness"),
        (ViewDebugSemantic.Metallic, "Metallic"), (ViewDebugSemantic.Cascades, "Shadow Cascades"),
        (ViewDebugSemantic.ClusterHeat, "Light Clusters"),
        (ViewDebugSemantic.Overbright, "Overbright"),
    ];

    // The axis views, each the axis it looks along from.
    private static readonly (Float3 Axis, string Label)[] AxisViews =
    [
        (new Float3(0, 1, 0), "Top"), (new Float3(0, -1, 0), "Bottom"),
        (new Float3(0, 0, 1), "Front"), (new Float3(0, 0, -1), "Back"),
        (new Float3(1, 0, 0), "Right"), (new Float3(-1, 0, 0), "Left"),
    ];

    private readonly SceneHudServices m_services;
    private readonly Chip m_projection = new Chip();
    private readonly Chip m_shading = new Chip();
    private readonly Chip m_overlays = new Chip();
    private readonly List<Checked> m_checks = [];

    // The page's, which outlive the HUD.
    private readonly Label? m_stats;
    private readonly Node? m_zoomBox;
    private readonly Label? m_zoomFocus;
    private readonly Label? m_zoomCell;
    private readonly Label? m_zoomLength;
    private readonly Node? m_status;
    private readonly GuiImage? m_statusIcon;
    private readonly Label?[] m_statusParts = new Label?[4];

    // Ours, besides the tree's.
    private readonly ViewGizmoView? m_gizmo;
    private readonly ScaleBarView? m_zoomBar;
    private readonly ZoomReadout m_zoom = new ZoomReadout();

    /// The Shading chip's Quality Level submenu, its rows made as it opens (its menu's).
    private Menu? m_qualityMenu;

    private double m_statsSeconds;
    private uint m_statsFrames;
    private string m_statsText = string.Empty;

    /// The HUD's zones (the markup's: `chip-projection`, `chip-shading`, `chip-overlays`,
    /// `hud-stats`, `hud-top-end`, `hud-zoom` ..., found by `find`).
    public SceneHud(SceneHudServices services, Func<string, Node?> find)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(find);

        m_services = services;
        m_projection.Button = find("chip-projection") as ButtonBase;
        if (m_projection.Button is ToolMenuButton projection)
        {
            BuildProjection(projection.Menu);
        }

        m_shading.Button = find("chip-shading") as ButtonBase;
        if (m_shading.Button is ToolMenuButton shading)
        {
            BuildShading(shading.Menu);
        }

        m_overlays.Button = find("chip-overlays") as ButtonBase;
        if (m_overlays.Button is ToolMenuButton overlays)
        {
            BuildOverlays(overlays.Menu);
        }

        m_stats = find("hud-stats") as Label;

        Node? topEnd = find("hud-top-end");
        if (topEnd != null)
        {
            m_gizmo = new ViewGizmoView
            {
                OnAxis = LookAlong,
                OnCentre = () =>
                {
                    if (m_services.Camera != null)
                    {
                        SetProjection(m_services.Camera.Orthographic
                            ? Projection.Perspective
                            : Projection.Orthographic);
                    }
                },
            };

            _ = topEnd.AddChild(m_gizmo);
        }

        m_zoomBox = find("hud-zoom");
        m_zoomFocus = find("hud-zoom-focus") as Label;
        m_zoomCell = find("hud-zoom-cell") as Label;
        m_zoomLength = find("hud-zoom-length") as Label;

        Node? zoomRow = find("hud-zoom-bar");
        if (zoomRow != null)
        {
            m_zoomBar = new ScaleBarView();
            _ = zoomRow.AddChildAt(m_zoomBar, 0);
        }

        m_status = find("hud-status");
        m_statusIcon = find("hud-status-icon") as GuiImage;

        string[] parts =
        [
            "hud-status-mode", "hud-status-space", "hud-status-snap", "hud-status-selection",
        ];

        for (int i = 0; i < 4; i++)
        {
            m_statusParts[i] = find(parts[i]) as Label;
        }

        Update(0.0f, 0);
    }

    public enum Projection : byte
    {
        Perspective,
        Orthographic,
    }

    /// The Shading chip's Quality Level submenu.
    public Menu? QualityMenu => m_qualityMenu;

    public ViewGizmoView? Gizmo => m_gizmo;

    public bool ZoomShown => (m_zoomBox != null) && m_zoomBox.Displayed;

    public bool StatsShown => (m_stats != null) && m_stats.Displayed;

    /// A wheel zoom happened: the readout shows for a moment.
    public void Zoomed() => m_zoom.Zoomed();

    /// Once a frame: everything as it is now (`dt` the frame's time, for the stats and the readout's
    /// fade; the view's height in pixels for its scale bar).
    public void Update(float dt, uint viewHeight)
    {
        foreach (Checked check in m_checks)
        {
            if (check.On == null)
            {
                continue;
            }

            bool on = check.On();
            if (check.Item!.Checked != on)
            {
                check.Item.SetCheckedSilently(on);
            }
        }

        EditorCamera? camera = m_services.Camera;
        if (camera != null)
        {
            string axis = AxisViewName();
            if (axis.Length > 0)
            {
                ShowChip(m_projection, axis, true);
            }
            else
            {
                ShowChip(m_projection, camera.Orthographic ? "Orthographic" : "Perspective",
                    camera.Orthographic);
            }

            m_gizmo?.Show(camera.Right, camera.Up, camera.Forward, camera.Orthographic);
        }

        ViewDebugView? debug = m_services.DebugView;
        if (debug != null)
        {
            bool lit = (debug.Resource.Length == 0) && (debug.Semantic == ViewDebugSemantic.Off);
            ShowChip(m_shading, (debug.Resource.Length > 0)
                ? debug.Resource
                : NameOfTerm(debug.Semantic), !lit);
        }

        ShowChip(m_overlays, "Overlays", false);
        UpdateStats(dt);
        UpdateStatus();
        UpdateZoom(dt, viewHeight);
    }

    // === What the menus do, by name (the menus call these; so do tests) ===

    public void SetProjection(Projection projection) =>
        m_services.Camera?.SetOrthographic(projection == Projection.Orthographic);

    /// Looks along `axis` from its side, as the gizmo's knob does.
    public void LookAlong(Float3 axis)
    {
        EditorCamera? camera = m_services.Camera;
        if (camera == null)
        {
            return;
        }

        ViewGizmo.SnapAngles(axis, camera.Yaw, out float yaw, out float pitch);
        camera.AutoOrthographic = (m_services.Context != null)
            && EditorUiSettings.AutoOrthographicViews(m_services.Context.UserEditorSettings);
        camera.SnapToAxis(yaw, pitch);
    }

    /// Lit (no debug term), Unlit (Albedo), or a debug term.
    public void SetShading(ViewDebugSemantic semantic)
    {
        if (m_services.DebugView == null)
        {
            return;
        }

        // A term and a texture are one or the other.
        m_services.DebugView.Resource = string.Empty;
        m_services.DebugView.Semantic = semantic;
    }

    public void ShowTexture(string name)
    {
        ViewDebugView? debug = m_services.DebugView;
        if (debug == null)
        {
            return;
        }

        debug.Resource = name;
        debug.Semantic = ViewDebugSemantic.Off;

        // A depth texture shows as distance between the editor camera's planes.
        if (m_services.Camera != null)
        {
            debug.NearZ = m_services.Camera.NearZ;
            debug.FarZ = m_services.Camera.DrawFar;
        }
    }

    /// The graph's textures in the picker, by their pass.
    public void OpenTextures()
    {
        if ((m_services.DebugResources == null) || (m_services.Pick == null))
        {
            return;
        }

        List<DebugResourceInfo> rows = [];
        m_services.DebugResources(rows);

        PickerRequest request = new PickerRequest
        {
            Placeholder = "Search render textures",
            EmptyTitle = "No render textures yet",
            EmptyText = "The renderer lists a frame's textures once it has drawn one.",
            Current = m_services.DebugView?.Resource ?? string.Empty,
        };

        // By their pass, in the order the frame made them; a multisampled one is shown by its
        // resolved twin (a blit cannot read it).
        List<string> passes = [];
        foreach (DebugResourceInfo row in rows)
        {
            if (row.Samples > 1)
            {
                continue;
            }

            string pass = PassOf(row.Name);
            if (!passes.Contains(pass))
            {
                passes.Add(pass);
            }
        }

        foreach (string pass in passes)
        {
            foreach (DebugResourceInfo row in rows)
            {
                if ((row.Samples > 1) || (PassOf(row.Name) != pass))
                {
                    continue;
                }

                string detail = string.Create(CultureInfo.InvariantCulture,
                    $"{row.Width}x{row.Height}");
                if (row.IsDepth)
                {
                    detail += "  depth";
                }

                PickerItem item = request.Add(row.Name, row.Name, pass, detail);
                item.Glyph = "Editor/Icons/texture.svg";
            }
        }

        request.OnPicked = key =>
        {
            if (key.Length > 0)
            {
                ShowTexture(key);
            }
        };

        m_services.Pick(request);
    }

    /// Fills the Quality Level menu with the editor's own level and the project's levels as they are
    /// now. The menu does this each time it opens.
    public void ListQualityLevels()
    {
        if ((m_qualityMenu == null) || (m_services.QualityLevel == null)
            || (m_services.QualityLevels == null))
        {
            return;
        }

        Guid current = m_services.QualityLevel();
        List<ProjectQualityLevel> levels = [];
        m_services.QualityLevels(levels);

        // A chosen level the project no longer lists is not drawn at: the editor's own is.
        bool listed = false;
        foreach (ProjectQualityLevel level in levels)
        {
            listed |= level.Id == current;
        }

        m_qualityMenu.ClearItems();

        // Checked as built; picking one closes the menu, and the next opening lists it again.
        _ = m_qualityMenu.AddCheckItem("Editor's Own", !listed, on => SetQualityLevel(Guid.Empty));
        if (levels.Count > 0)
        {
            m_qualityMenu.AddSeparator();
        }

        foreach (ProjectQualityLevel level in levels)
        {
            Guid id = level.Id;
            _ = m_qualityMenu.AddCheckItem(level.Name, current == id, on => SetQualityLevel(id));
        }
    }

    /// Draws the viewport at the project's quality level `level`, or at the editor's own when nil.
    public void SetQualityLevel(Guid level) => m_services.SetQualityLevel?.Invoke(level);

    // === For tests ===

    public string ChipText(string id) => ChipOf(id).Text;

    public bool ChipOn(string id) => ChipOf(id).On;

    public Menu? ChipMenu(string id) => (ChipOf(id).Button as ToolMenuButton)?.Menu;

    /// The status's shown parts, by " | ".
    public string StatusText()
    {
        if ((m_status == null) || !m_status.Displayed)
        {
            return string.Empty;
        }

        StringBuilder text = new StringBuilder();
        foreach (Label? label in m_statusParts)
        {
            if ((label != null) && label.Displayed)
            {
                if (text.Length > 0)
                {
                    _ = text.Append(" | ");
                }

                _ = text.Append(label.Text);
            }
        }

        return text.ToString();
    }

    // A texture's pass: what its name says before its first '.' ("ssgi.filtered": ssgi).
    private static string PassOf(string name)
    {
        int dot = name.IndexOf('.', StringComparison.Ordinal);
        return (dot >= 0) ? name[..dot] : "other";
    }

    // A step as the snap menu writes it: to two decimals, none it does not need ("0.25", "1").
    private static string StepText(float value)
    {
        long hundredths = (long)((value * 100.0f) + 0.5f);
        long whole = hundredths / 100;
        long part = hundredths % 100;
        if (part == 0)
        {
            return whole.ToString(CultureInfo.InvariantCulture);
        }

        if ((part % 10) == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{whole}.{part / 10}");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{whole}.{part / 10}{part % 10}");
    }

    private static string NameOfTerm(ViewDebugSemantic semantic)
    {
        if (semantic == ViewDebugSemantic.Albedo)
        {
            return "Unlit";
        }

        foreach ((ViewDebugSemantic Semantic, string Label) term in Terms)
        {
            if (term.Semantic == semantic)
            {
                return term.Label;
            }
        }

        return "Lit";
    }

    // === Building ===

    private Chip ChipOf(string id)
    {
        if (id == "chip-projection")
        {
            return m_projection;
        }

        return (id == "chip-shading") ? m_shading : m_overlays;
    }

    // A checkable item.
    private MenuItem AddCheck(Menu menu, string label, Func<bool>? on, System.Action pick)
    {
        MenuItem item = menu.AddCheckItem(label, on?.Invoke() ?? false, isOn => pick());
        m_checks.Add(new Checked { Item = item, On = on });
        return item;
    }

    private void BuildProjection(Menu menu)
    {
        EditorCamera? camera = m_services.Camera;
        if (camera == null)
        {
            return;
        }

        _ = AddCheck(menu, "Perspective", () => !camera.Orthographic,
            () => SetProjection(Projection.Perspective));
        _ = AddCheck(menu, "Orthographic", () => camera.Orthographic,
            () => SetProjection(Projection.Orthographic));
        menu.AddSeparator();
        foreach ((Float3 Axis, string Label) view in AxisViews)
        {
            Float3 axis = view.Axis;
            _ = menu.AddItem(view.Label, () => LookAlong(axis));
        }
    }

    private void BuildShading(Menu menu)
    {
        ViewDebugView? debug = m_services.DebugView;
        if ((debug == null) || (m_services.Post == null) || (m_services.SetPost == null))
        {
            return;
        }

        _ = AddCheck(menu, "Lit",
            () => (debug.Resource.Length == 0) && (debug.Semantic == ViewDebugSemantic.Off),
            () => SetShading(ViewDebugSemantic.Off));
        _ = AddCheck(menu, "Unlit",
            () => (debug.Resource.Length == 0) && (debug.Semantic == ViewDebugSemantic.Albedo),
            () => SetShading(ViewDebugSemantic.Albedo));

        Menu terms = menu.AddSubMenu("Debug View");
        foreach ((ViewDebugSemantic Semantic, string Label) term in Terms)
        {
            ViewDebugSemantic semantic = term.Semantic;
            _ = AddCheck(terms, term.Label,
                () => (debug.Resource.Length == 0) && (debug.Semantic == semantic),
                () => SetShading(semantic));
        }

        MenuItem textures = AddCheck(menu, "Render Textures...",
            () => debug.Resource.Length > 0, OpenTextures);
        textures.Enabled = (m_services.DebugResources != null) && (m_services.Pick != null);
        menu.AddSeparator();

        Menu effects = menu.AddSubMenu("Effects");
        _ = AddCheck(effects, "Post-processing", () => !Post().DisablePost,
            () => EditPost((ref ViewPostOverride p) => p.DisablePost = !p.DisablePost));
        effects.AddSeparator();
        _ = AddCheck(effects, "Bloom", () => !Post().DisableBloom,
            () => EditPost((ref ViewPostOverride p) => p.DisableBloom = !p.DisableBloom));
        _ = AddCheck(effects, "Ambient Occlusion", () => !Post().DisableAo,
            () => EditPost((ref ViewPostOverride p) => p.DisableAo = !p.DisableAo));
        _ = AddCheck(effects, "Reflections (SSR)", () => !Post().DisableSsr,
            () => EditPost((ref ViewPostOverride p) => p.DisableSsr = !p.DisableSsr));
        _ = AddCheck(effects, "Global Illumination (SSGI)", () => !Post().DisableSsgi,
            () => EditPost((ref ViewPostOverride p) => p.DisableSsgi = !p.DisableSsgi));
        _ = AddCheck(effects, "Anti-aliasing", () => !Post().DisableAa,
            () => EditPost((ref ViewPostOverride p) => p.DisableAa = !p.DisableAa));
        effects.AddSeparator();
        _ = AddCheck(effects, "Frustum Culling", () => !Post().DisableCulling,
            () => EditPost((ref ViewPostOverride p) => p.DisableCulling = !p.DisableCulling));

        Menu msaa = menu.AddSubMenu("MSAA");
        foreach (MsaaLevel level in MsaaLevels.All)
        {
            byte samples = (byte)level.Samples;
            _ = AddCheck(msaa, level.Label,
                () => (samples <= 1) ? (Post().MsaaOverride <= 1) : (Post().MsaaOverride == samples),
                () => EditPost((ref ViewPostOverride p) => p.MsaaOverride = samples));
        }

        if ((m_services.QualityLevel != null) && (m_services.QualityLevels != null))
        {
            // Listed as it opens: the project's levels change while the page is open.
            m_qualityMenu = menu.AddSubMenu("Quality Level");
            m_qualityMenu.SetOnOpening(opening => ListQualityLevels());
            ListQualityLevels();
        }
    }

    private void BuildOverlays(Menu menu)
    {
        SceneOverlays? overlays = m_services.Overlays;
        if (overlays == null)
        {
            return;
        }

        _ = AddCheck(menu, "Grid", () => overlays.Settings.ShowGrid, () =>
        {
            overlays.Settings.ShowGrid = !overlays.Settings.ShowGrid;
            OverlaysChanged();
        });

        Menu planes = menu.AddSubMenu("Grid Plane");
        (GridPlane Plane, string Label)[] choices =
        [
            (GridPlane.XZ, "XZ (ground)"), (GridPlane.XY, "XY"), (GridPlane.YZ, "YZ"),
        ];

        foreach ((GridPlane Plane, string Label) choice in choices)
        {
            GridPlane value = choice.Plane;
            _ = AddCheck(planes, choice.Label, () => overlays.Settings.GridPlane == value, () =>
            {
                overlays.Settings.GridPlane = value;
                OverlaysChanged();
            });
        }

        _ = AddCheck(menu, "Entity Markers", () => overlays.Settings.ShowMarkers, () =>
        {
            overlays.Settings.ShowMarkers = !overlays.Settings.ShowMarkers;
            OverlaysChanged();
        });

        _ = AddCheck(menu, "Colliders", () => overlays.Settings.ShowColliders, () =>
        {
            overlays.Settings.ShowColliders = !overlays.Settings.ShowColliders;
            OverlaysChanged();
        });

        _ = AddCheck(menu, "LOD Tint", () => overlays.Settings.ShowLodOverlay, () =>
        {
            overlays.Settings.ShowLodOverlay = !overlays.Settings.ShowLodOverlay;
            OverlaysChanged();
        });

        menu.AddSeparator();
        _ = AddCheck(menu, "Stats", () => overlays.Settings.ShowFps, () =>
        {
            overlays.Settings.ShowFps = !overlays.Settings.ShowFps;
            OverlaysChanged();
        });
    }

    private ViewPostOverride Post() =>
        (m_services.Post != null) ? m_services.Post() : new ViewPostOverride();

    private void EditPost(PostEdit edit)
    {
        if ((m_services.Post == null) || (m_services.SetPost == null))
        {
            return;
        }

        ViewPostOverride post = m_services.Post();
        edit(ref post);
        m_services.SetPost(post);
    }

    private void OverlaysChanged() => m_services.OverlaysChanged?.Invoke();

    // === Showing ===

    private static void ShowChip(Chip chip, string text, bool on)
    {
        if (chip.Button == null)
        {
            return;
        }

        if (chip.Text != text)
        {
            chip.Button.Text = text;
            chip.Text = text;
        }

        if (chip.On != on)
        {
            if (on)
            {
                chip.Button.AddClass("on");
            }
            else
            {
                chip.Button.RemoveClass("on");
            }

            chip.On = on;
        }
    }

    private string AxisViewName()
    {
        EditorCamera? camera = m_services.Camera;
        if (camera == null)
        {
            return string.Empty;
        }

        Float3 forward = camera.Forward;
        foreach ((Float3 Axis, string Label) view in AxisViews)
        {
            // Looking along it from its side.
            if (Dot(forward, view.Axis) < -0.9999f)
            {
                return view.Label;
            }
        }

        return string.Empty;
    }

    private void UpdateStats(float dt)
    {
        if (m_stats == null)
        {
            return;
        }

        bool shown = (m_services.Overlays != null) && m_services.Overlays.Settings.ShowFps;
        if (!shown)
        {
            m_stats.Displayed = false;
            m_statsSeconds = 0.0;
            m_statsFrames = 0;
            m_statsText = string.Empty;
            return;
        }

        // Sampled over half a second, so it can be read.
        m_statsSeconds += dt;
        m_statsFrames++;
        if ((m_statsSeconds >= 0.5) || (m_statsText.Length == 0))
        {
            m_statsText = FrameRateOverlay.Text(m_statsSeconds, m_statsFrames);
            m_statsSeconds = 0.0;
            m_statsFrames = 0;
            m_stats.Text = m_statsText;
        }

        m_stats.Displayed = true;
    }

    private void UpdateStatus()
    {
        if (m_status == null)
        {
            return;
        }

        IViewportTool? active = m_services.Tools?.ActiveTool;
        string[] parts = [string.Empty, string.Empty, string.Empty, string.Empty];
        string icon = string.Empty;
        GizmoController? gizmos = m_services.Gizmos?.Invoke();
        if ((active != null) && (active == m_services.SelectTool) && (gizmos != null))
        {
            // The select tool in parts: what a drag does, in which space, by which step, to what.
            if (!gizmos.HandlesShown)
            {
                icon = "Editor/Icons/select.svg";
                parts[0] = "Select";
            }
            else
            {
                switch (gizmos.Mode)
                {
                    case GizmoMode.Translate:
                        icon = "Editor/Icons/move.svg";
                        parts[0] = "Move";
                        break;

                    case GizmoMode.Rotate:
                        icon = "Editor/Icons/rotate.svg";
                        parts[0] = "Rotate";
                        break;

                    case GizmoMode.Scale:
                        icon = "Editor/Icons/scale.svg";
                        parts[0] = "Scale";
                        break;

                    default:
                        break;
                }

                // Scale is always in the selection's own space.
                parts[1] = ((gizmos.Mode == GizmoMode.Scale) || (gizmos.Space == GizmoSpace.Local))
                    ? "Local"
                    : "World";
                if (gizmos.SnapMode)
                {
                    TransformGizmo gizmo = gizmos.Gizmo;
                    parts[2] = gizmos.Mode switch
                    {
                        GizmoMode.Translate => $"Snap {StepText(gizmo.TranslateSnap)} m",
                        GizmoMode.Rotate => $"Snap {StepText(gizmo.RotateSnapDegrees)}°",
                        GizmoMode.Scale => $"Snap {StepText(gizmo.ScaleSnap)}",
                        _ => string.Empty,
                    };
                }
            }

            SceneEditContext? edit = m_services.Edit;
            if ((edit != null) && !edit.EntitySelection.IsEmpty)
            {
                Selection<Guid> selection = edit.EntitySelection;
                Diligent.Scene.EntityHandle e = edit.Resolve(selection.Primary);
                if (e.IsAssigned)
                {
                    string name = edit.Scene.GetEntityName(e);
                    parts[3] = (selection.Count > 1)
                        ? $"{name} +{selection.Count - 1}"
                        : name;
                }
            }
        }
        else if (active != null)
        {
            // A tool's own words, until each says it in parts.
            parts[0] = active.StatusText;
        }

        if (m_statusIcon != null)
        {
            m_statusIcon.Displayed = icon.Length > 0;
            if ((icon.Length > 0) && (m_statusIcon.Source != icon))
            {
                m_statusIcon.Source = icon;
            }
        }

        for (int i = 0; i < 4; i++)
        {
            Label? label = m_statusParts[i];
            if (label == null)
            {
                continue;
            }

            if (label.Text != parts[i])
            {
                label.Text = parts[i];
            }

            label.Displayed = parts[i].Length > 0;
        }

        m_status.Displayed = parts[0].Length > 0;
    }

    private void UpdateZoom(float dt, uint viewHeight)
    {
        m_zoom.Advance(dt);

        float opacity = m_zoom.Opacity;
        if (m_zoomBox == null)
        {
            return;
        }

        m_zoomBox.Displayed = opacity > 0.0f;
        if ((opacity <= 0.0f) || (m_services.Camera == null) || (m_services.Overlays == null))
        {
            return;
        }

        m_zoomBox.Alpha = opacity;

        EditorCamera camera = m_services.Camera;
        ScaleBar bar = ZoomReadout.ScaleBarAt(camera.FocusDistance, camera.FovY,
            System.Math.Max(viewHeight, 1));
        if (m_zoomFocus != null)
        {
            m_zoomFocus.Text = ZoomReadout.FormatMetres(camera.FocusDistance) + " to focus";
        }

        if (m_zoomCell != null)
        {
            m_zoomCell.Text = "Grid cell " + ZoomReadout.FormatMetres(
                m_services.Overlays.CurrentGridSpacing(camera).Spacing);
        }

        if (m_zoomLength != null)
        {
            m_zoomLength.Text = ZoomReadout.FormatMetres(bar.Metres);
        }

        m_zoomBar?.SetLength(bar.Pixels);
    }

    private delegate void PostEdit(ref ViewPostOverride post);

    private sealed class Chip
    {
        /// The page's, which outlives the HUD.
        public ButtonBase? Button;
        public string Text = string.Empty;
        public bool On;
    }

    // A menu item whose check follows a state, asked again each frame.
    private sealed class Checked
    {
        /// The menu's, which the chip keeps.
        public MenuItem? Item;
        public Func<bool>? On;
    }
}
