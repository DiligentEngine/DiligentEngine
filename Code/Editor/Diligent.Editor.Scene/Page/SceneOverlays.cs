using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Render;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

// A scene page's overlays: what the editor draws into the scene in its viewport's own debug list
// each frame (the lists clear every frame). The grid under the camera with the world's axes, the
// entity markers and the selection's boxes, the tools' gizmos, the component gizmos, and the entity
// the animation panel's preview poses. Out of the page's class; the toggles are kept per scene
// (SceneViewPref). What is written rather than drawn in the scene (the stats, the tool's status, the
// zoom readout, the view gizmo) is the HUD's, on the GUI.

/// One frame of what the overlays read. The page's, borrowed for the frame.
public struct SceneOverlayFrame
{
    public Diligent.Scenes.Scene? Scene;
    public Selection<Guid>? Selection;
    public EditorCamera? Camera;

    /// The viewport's render size.
    public uint Width;
    public uint Height;

    public ViewportToolManager? Tools;
    public GizmoRendererRegistry? ComponentGizmos;

    /// The entity the animation panel's preview poses; nil: none.
    public Guid Previewed = Guid.Empty;

    public SceneOverlayFrame()
    {
    }
}

public sealed class SceneOverlays
{
    private const int HalfCells = 100;

    public SceneOverlaySettings Settings = new SceneOverlaySettings();

    /// Everything, in order, into `dd`.
    public void Draw(DebugDraw dd, SceneOverlayFrame frame)
    {
        ArgumentNullException.ThrowIfNull(dd);

        if ((frame.Scene == null) || (frame.Camera == null))
        {
            return;
        }

        if (Settings.ShowGrid)
        {
            DrawGrid(dd, frame.Camera);
            dd.DrawLine(Float3.Zero, new Float3(1, 0, 0), new Color(0.9f, 0.2f, 0.2f, 1.0f));
            dd.DrawLine(Float3.Zero, new Float3(0, 1, 0), new Color(0.2f, 0.9f, 0.2f, 1.0f));
            dd.DrawLine(Float3.Zero, new Float3(0, 0, 1), new Color(0.2f, 0.4f, 0.95f, 1.0f));
        }

        DrawEntityMarkers(dd, frame);
        DrawGizmos(dd, frame);
        DrawPreviewMarker(dd, frame);
    }

    /// The grid's spacing where the camera is now (by its distance from the grid's plane): what the
    /// grid draws and the HUD's zoom readout reports.
    public GridSpacing CurrentGridSpacing(EditorCamera camera) =>
        SceneGrid.SpacingFor(GridViewHeight(camera));

    // The entity the animation panel poses: a sphere and "preview" over it, drawn over the scene so
    // it reads through what stands in front.
    private static void DrawPreviewMarker(DebugDraw dd, SceneOverlayFrame frame)
    {
        if (frame.Previewed == Guid.Empty)
        {
            return;
        }

        EntityHandle entity = frame.Scene!.FindEntity(frame.Previewed);
        if (!entity.IsAssigned)
        {
            return;
        }

        Float3 at = frame.Scene.GetWorldPosition(entity);
        Color marker = new Color(1.0f, 0.85f, 0.2f, 1.0f);
        dd.DrawWireSphereOverlay(at, 0.35f, marker);
        dd.DrawText3D(at, "preview", marker);
    }

    /// How high the camera is over the grid's plane, for its spacing: the eye's height in
    /// perspective; under orthographic, the pivot's distance (what the view spans), since an
    /// orthographic eye may stand level with the plane and still see across it.
    private float GridViewHeight(EditorCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);

        if (camera.Orthographic)
        {
            return camera.FocusDistance;
        }

        return System.Math.Abs(Dot(camera.Position, SceneGrid.AxesOf(Settings.GridPlane).Normal));
    }

    /// The grid on the chosen plane: the shader grid, or debug lines when GridLines.
    private void DrawGrid(DebugDraw dd, EditorCamera camera)
    {
        GridPlaneAxes axes = SceneGrid.AxesOf(Settings.GridPlane);
        float height = GridViewHeight(camera);
        GridSpacing step = SceneGrid.SpacingFor(height);

        // The camera's foot on the plane: the grid is centred under it, wherever it flies.
        Float3 foot = camera.Position - (axes.Normal * Dot(camera.Position, axes.Normal));
        if (!Settings.GridLines)
        {
            GridPlaneDesc grid = new GridPlaneDesc
            {
                Origin = foot,
                FadeDistance = SceneGrid.FadeDistance(height),
                AxisU = axes.U,
                AxisV = axes.V,
                Spacing = step.Spacing,
                Blend = step.Blend,
                CameraPosition = camera.Position,
            };

            grid.Extent = grid.FadeDistance;
            dd.DrawGridPlane(grid);
            return;
        }

        // The line grid, to compare: the same spacing, every tenth line brighter, a square a
        // hundred cells each way snapped to the coarse spacing under the camera (so it does not
        // swim), no fade and no blend between decades.
        float coarse = step.Spacing * 10.0f;
        float cu = System.MathF.Floor(Dot(foot, axes.U) / coarse) * coarse;
        float cv = System.MathF.Floor(Dot(foot, axes.V) / coarse) * coarse;
        float half = step.Spacing * HalfCells;

        // sRGB, like every colour: a light grey that stays clear of the backdrop.
        Color minor = new Color(0.63f, 0.63f, 0.65f, 0.35f);
        Color major = new Color(0.63f, 0.63f, 0.65f, 1.0f);
        for (int i = -HalfCells; i <= HalfCells; i++)
        {
            float t = i * step.Spacing;
            Color color = ((i % 10) == 0) ? major : minor;
            Float3 alongV = axes.U * (cu + t);
            Float3 alongU = axes.V * (cv + t);
            dd.DrawLine(alongV + (axes.V * (cv - half)), alongV + (axes.V * (cv + half)), color);
            dd.DrawLine(alongU + (axes.U * (cu - half)), alongU + (axes.U * (cu + half)), color);
        }
    }

    /// A small cross at every entity (with Markers on; the selection keeps its own), and the
    /// selection's bounds: what the scene's systems measure an entity as (meshes, colliders), the
    /// box F frames; a small one at its origin when none does. Empty entities have no renderable,
    /// so the cross is their visual anchor.
    private void DrawEntityMarkers(DebugDraw dd, SceneOverlayFrame frame)
    {
        if (frame.Selection == null)
        {
            return;
        }

        Diligent.Scenes.Scene scene = frame.Scene!;

        void Mark(EntityHandle e, bool selected)
        {
            Float4x4 world = scene.GetWorldMatrix(e);
            Float3 p = new Float3(world.M[3][0], world.M[3][1], world.M[3][2]);
            const float S = 0.25f;
            Color color = selected
                ? new Color(1.0f, 0.85f, 0.25f, 1.0f)
                : new Color(0.75f, 0.75f, 0.80f, 1.0f);
            dd.DrawLine(p - new Float3(S, 0, 0), p + new Float3(S, 0, 0), color);
            dd.DrawLine(p - new Float3(0, S, 0), p + new Float3(0, S, 0), color);
            dd.DrawLine(p - new Float3(0, 0, S), p + new Float3(0, 0, S), color);
            if (!selected)
            {
                return;
            }

            if (scene.EntityWorldBounds(e, out AABB bounds))
            {
                dd.DrawWireBoxCenter(bounds.Center(), bounds.Extents(), color);
                return;
            }

            dd.DrawWireBoxCenter(p, new Float3(0.35f, 0.35f, 0.35f), color);
        }

        if (!Settings.ShowMarkers)
        {
            // The Markers toggle off: only the selection's, without visiting every entity.
            foreach (Guid id in frame.Selection.Items)
            {
                EntityHandle e = scene.FindEntity(id);
                if (e.IsAssigned)
                {
                    Mark(e, true);
                }
            }

            return;
        }

        // A large scene's whole selection, asked of every entity.
        HashSet<Guid> selected = [];
        foreach (Guid id in frame.Selection.Items)
        {
            _ = selected.Add(id);
        }

        scene.ForEachEntity(e => Mark(e, selected.Contains(scene.GetEntityId(e))));
    }

    /// The tools' gizmos, then the component gizmos: the full set for the selected entities, the
    /// opted-in renderers for the rest.
    private void DrawGizmos(DebugDraw dd, SceneOverlayFrame frame)
    {
        frame.Tools?.Draw(dd);
        if ((frame.ComponentGizmos == null) || (frame.Selection == null))
        {
            return;
        }

        EditorCamera camera = frame.Camera!;

        // The viewport's camera for the LOD overlay's per view pick: the same matrices the render
        // path builds (aspect from the render target when it has a size).
        //
        // A NULLABLE VALUE on the context where the Beef took its address.
        float aspect = (frame.Height > 0)
            ? ((float)frame.Width / frame.Height)
            : (16.0f / 9.0f);
        GizmoContext ctx = new GizmoContext
        {
            Debug = dd,
            Scene = frame.Scene,
            CameraPosition = camera.Position,
            ViewCamera = new ViewCamera
            {
                View = Float4x4.LookAtRH(camera.DrawEye, camera.DrawEye + camera.Forward,
                    camera.Up),
                Projection = camera.Projection(aspect),
                Position = camera.Position,
                FarZ = camera.DrawFar,
                PullBack = camera.DrawPullBack,
            },
            LodOverlay = Settings.ShowLodOverlay,
            ShowColliders = Settings.ShowColliders,
        };

        frame.ComponentGizmos.DrawScene(frame.Scene!, [.. frame.Selection.Items], ctx);
    }
}
