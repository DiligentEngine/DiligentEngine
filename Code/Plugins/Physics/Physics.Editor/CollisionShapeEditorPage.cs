using System;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Preview;
using Diligent.Graphics;
using Diligent.Physics.Pipeline;
using Diligent.Physics.Resource;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Runtime.Client;
using static Diligent.Core.Math;

namespace Diligent.Editor.Physics;

/// The collision shape page, on the preview pages' markup (Data/Editor/PreviewPage.xml): the
/// cooked collider's outline drawn in the preview, beside the asset's fields, its source mesh a
/// slot for what a mesh cooks to ([References]), each edit one undo step. A shape with no mesh says
/// so in a notice, and shows no collider (one cooked before its mesh was cleared is not one it can
/// make now); what it cooks from and how, and the collider's size, are read only. The bar's Cook
/// is every asset page's. What every asset page does is AssetObjectPage's.
public sealed class CollisionShapeEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/PreviewPage.xml";

    private readonly PreviewPane? m_pane;

    /// The cooked product, retained; it follows re-cooks, so DrawOutline reads the current outline.
    private Proxy<CollisionShape> m_shape;

    /// The outline's vertex count when the camera last framed it: a re-cook that changes it frames
    /// again.
    private int m_framedCount;

    /// It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage, which reflects; see open question 6.")]
    public CollisionShapeEditorPage(EditorContext context, AssetPageServices services,
        Instance instance)
        : base(context, services, instance, typeof(CollisionShapeAsset), MarkupPath)
    {
        // The outline is drawn as unlit debug lines each frame, so the preview's scene needs no
        // entities or light.
        if (Content != null)
        {
            m_pane = new PreviewPane(Content, Services, "collision.preview");
            m_pane.OnFrame = FrameOutline;
        }

        if (Context.Resources != null)
        {
            m_shape = Context.Resources.Bind<CollisionShape>(InstanceId);
            m_shape.Retain();
        }

        ShowStatus();
    }

    // === For tests ===

    public PreviewPane? Pane => m_pane;

    // The collider shown now (null: none to show).
    private CollisionShape? ShownCollider
    {
        get
        {
            CollisionShapeAsset? asset = ObjectAs<CollisionShapeAsset>();
            CollisionShape? shape = m_shape.Get;
            return ((asset != null) && ShowsCollider(asset.SourceMesh, shape)) ? shape : null;
        }
    }

    /// What a cook kind is called.
    public static string CookLabel(CollisionCookKind kind) =>
        (kind == CollisionCookKind.ConvexHull)
            ? "Convex hull (dynamic)"
            : "Triangle mesh (static)";

    /// Whether the preview shows the cooked collider: there is one, and the asset still names a
    /// mesh to make it from (cleared, the last cook's collider is one it can no longer make).
    public static bool ShowsCollider(Guid sourceMesh, CollisionShape? shape) =>
        (sourceMesh != Guid.Empty) && (shape != null) && (shape.Outline.Count >= 3);

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);
        m_pane?.Update(dt);
        DrawOutline();
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>
        m_pane?.Render(ref frame);

    public override void OnClose()
    {
        m_pane?.Close();

        // The Beef let the page's destructor forget the proxy; here closing is where the page lets
        // the cooked product go.
        m_shape.Forget();
    }

    protected override void OnObjectChanged() => ShowStatus();

    /// The notice and the facts: what it cooks from and how; the preview or why there is none.
    private void ShowStatus()
    {
        CollisionShapeAsset? asset = ObjectAs<CollisionShapeAsset>();
        if (asset == null)
        {
            return;
        }

        SetNotice("mesh", (asset.SourceMesh == Guid.Empty)
            ? "No source mesh: pick one, then save to cook its collider."
            : string.Empty);
        SetFact("Cooks From", MeshName(asset.SourceMesh));
        SetFact("Cooks As", CookLabel(asset.Cook));

        CollisionShape? shape = m_shape.Get;
        if (!ShowsCollider(asset.SourceMesh, shape))
        {
            SetFact("Collider", (asset.SourceMesh == Guid.Empty)
                ? "None: no source mesh"
                : "Not cooked yet");
            m_pane?.ShowEmpty("No collider yet", (asset.SourceMesh == Guid.Empty)
                ? "Pick a source mesh, then save: its collider cooks and shows here."
                : "Save to cook the collider; it shows here once cooked.");
            return;
        }

        SetFact("Collider", string.Create(CultureInfo.InvariantCulture,
            $"{shape!.Outline.Count / 3} triangles"));
        m_pane?.Show();
    }

    /// The source mesh as its row says it: its path, or why there is none.
    private string MeshName(Guid id)
    {
        if ((id == Guid.Empty) || (Context.Project == null))
        {
            return "Not set";
        }

        Instance? instance = Context.Project.SourceDb.GetInstance(id);
        return (instance != null) ? instance.GetPath() : "(missing mesh)";
    }

    private void FrameOutline()
    {
        CollisionShape? shape = ShownCollider;
        if ((shape == null) || (m_pane?.Viewport == null))
        {
            return;
        }

        Float3 lo = shape.Outline[0];
        Float3 hi = shape.Outline[0];
        foreach (Float3 v in shape.Outline)
        {
            lo = new Float3(System.Math.Min(lo.X, v.X), System.Math.Min(lo.Y, v.Y),
                System.Math.Min(lo.Z, v.Z));
            hi = new Float3(System.Math.Max(hi.X, v.X), System.Math.Max(hi.Y, v.Y),
                System.Math.Max(hi.Z, v.Z));
        }

        m_pane.Viewport.Frame((lo + hi) * 0.5f,
            System.Math.Max(0.25f, Length((hi - lo) * 0.5f)));
    }

    /// The outline triangles as a wireframe each frame (the debug scene clears each frame).
    private void DrawOutline()
    {
        PreviewViewport? preview = m_pane?.Viewport;
        if ((preview == null) || !preview.IsValid)
        {
            return;
        }

        CollisionShape? shape = ShownCollider;
        if (shape == null)
        {
            return;
        }

        // A triangle list: three vertices each.
        System.Collections.Generic.List<Float3> tris = shape.Outline;

        // Framed when the outline first appears or a re-cook changes its vertex count, and said.
        if (tris.Count != m_framedCount)
        {
            FrameOutline();
            m_framedCount = tris.Count;
            ShowStatus();
        }

        DebugDraw draw = preview.SceneDebugDraw;
        Color color = new Color(0.30f, 0.95f, 0.55f, 1.0f);
        for (int i = 0; (i + 2) < tris.Count; i += 3)
        {
            draw.DrawLine(tris[i], tris[i + 1], color);
            draw.DrawLine(tris[i + 1], tris[i + 2], color);
            draw.DrawLine(tris[i + 2], tris[i], color);
        }
    }
}
