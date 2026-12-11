using System.Collections.Generic;
using Diligent.Core;
using Diligent.GUI;
using Diligent.GUI.Resources;
using Diligent.Render;
using Diligent.Scenes;

namespace Diligent.Engine.GUI;

/// The components live: each canvas, billboard and world panel's tree in line with its component
/// every frame (BeginFrame), in its scene's root or a root of its own for a texture; the billboards
/// placed as each view draws.
///
/// A component's tree is built from its document and built again when the document's product
/// changes (a re-cook, another document); its own sheet styles it alone, over the game's.
///
/// THE BEEF'S `Hold(ref SceneRoot field, SceneRoot value)` IS GONE with the reference counting: a
/// component's field is simply assigned, and the collector takes a root nothing holds. The rest is
/// as it was, including the part its own comment explains: a component is a struct in a packed pool
/// and what a template would do for each kind is written out over the fields it touches.
public sealed partial class GuiSubsystem
{
    /// Whether a scene's GUI shows anything: a canvas, or a billboard. Its draw (and the input with
    /// nothing under the pointer) passes it by otherwise.
    private static bool HasContent(GuiSceneTier tier) =>
        (tier.Canvases.Count != 0)
            || ((tier.Billboards != null) && (tier.Billboards.ChildCount > 0));

    /// A component's tree built again when its document's product changed (a re-cook, another
    /// document): the old one out of wherever it was. True when it was.
    private bool RebuildIfChanged(GuiDocument? document, ref Node? root,
        ref GuiDocument? builtFrom, ref GuiStyleSheet? sheetFrom)
    {
        if (ReferenceEquals(document, builtFrom))
        {
            return false;
        }

        if (root != null)
        {
            root.Parent?.RemoveChild(root);
            root = null;
        }

        root = (document != null) ? BuildDocument(document) : null;
        sheetFrom = null;
        builtFrom = document;
        return true;
    }

    /// A component's own sheet on its tree (in a GUI by now), again when its product changed.
    private void ApplySheet(GuiStyleSheet? sheet, Node? root, ref GuiStyleSheet? sheetFrom,
        string name)
    {
        if ((root == null) || ReferenceEquals(sheet, sheetFrom))
        {
            return;
        }

        if (sheet != null)
        {
            // The style manager takes a copy.
            StyleSheet parsed = new StyleSheet();
            CSSParser.Parse(sheet.Css, name, parsed);
            _ = m_styles.SetSubtreeSheet(root, parsed);
        }
        else
        {
            m_styles.RemoveSubtreeSheet(root);
        }

        sheetFrom = sheet;
    }

    /// The root of its own a texture's content (a render-texture canvas, a world panel) is drawn
    /// in: made for the entity the first time, holding `content` alone, kept while seen each frame.
    private SceneRoot TextureRootFor(Scene scene, EntityHandle entity, Node content)
    {
        GuiTextureRoot? found = null;
        foreach (GuiTextureRoot known in m_textureRoots)
        {
            if (ReferenceEquals(known.Scene, scene) && (known.Entity == entity) && !known.Seen)
            {
                found = known;
            }
        }

        if (found == null)
        {
            found = new GuiTextureRoot
            {
                Scene = scene,
                Entity = entity,
                Root = new SceneRoot(m_context),
            };
            using (new Node.StyleWriteScope(found.Root))
            {
                // The content fills it.
                found.Root.EditLayoutStyle(s => s.Kind = Display.Stack);
            }

            found.Bridge = MakeBridge(found.Root);
            m_textureRoots.Add(found);
        }

        found.Seen = true;
        if (!ReferenceEquals(content.Parent, found.Root))
        {
            content.Parent?.RemoveChild(content);
            while (found.Root!.ChildCount > 0)
            {
                found.Root.RemoveChild(found.Root.GetChildAt(0)!);
            }

            _ = found.Root.AddChild(content);
        }

        return found.Root!;
    }

    /// Every scene tier's components in line, the texture roots no component claimed swept: the
    /// frame's sync, before the GUI's clock.
    private void SyncComponents()
    {
        foreach (GuiTextureRoot root in m_textureRoots)
        {
            root.Seen = false;
        }

        foreach (GuiSceneTier tier in m_sceneTiers)
        {
            SyncBillboards(tier);
            SyncCanvases(tier);
            SyncPanels(tier);
        }

        // The roots of textures whose canvas or panel went (their textures go as RenderTextures
        // next runs).
        for (int i = m_textureRoots.Count - 1; i >= 0; i--)
        {
            if (m_textureRoots[i].Seen)
            {
                continue;
            }

            ForgetInputRoot(m_textureRoots[i].Root);
            m_textureRoots[i].Bridge = null;
            m_textureRoots.RemoveAt(i);
        }
    }

    /// Each canvas's tree in line with its component: built from its document (again when the
    /// document is cooked again), in its host in the scene's root or a root of its own for its
    /// texture, its sheet, shown while the canvas and its entity are; the hosts of canvases gone
    /// swept; the hosts ordered.
    private void SyncCanvases(GuiSceneTier tier)
    {
        List<GuiCanvasHost> seen = [];
        GuiCanvasComponentManager? canvases = tier.Scene!.GetSystem<GuiCanvasComponentManager>();
        canvases?.ForEachEdit((ref GuiCanvasComponent c, EntityHandle entity) =>
        {
            bool wantsTexture = c.RenderMode == GuiCanvasRenderMode.RenderTexture;
            if (!RebuildIfChanged(c.Document.Get, ref c.Root, ref c.BuiltFrom, ref c.SheetFrom)
                && (c.Root != null) && (wantsTexture != (c.RenderRoot != null)))
            {
                // Its mode changed: out of where it was, its sheet applied afresh where it goes.
                c.Root.Parent?.RemoveChild(c.Root);
                c.SheetFrom = null;
            }

            if (wantsTexture)
            {
                // Its host, unseen, is swept below.
                c.Host = null;
                c.RenderRoot = (c.Root != null)
                    ? TextureRootFor(tier.Scene, entity, c.Root)
                    : null;
            }
            else
            {
                c.RenderRoot = null;
                c.RenderTexture = TextureHandle.Invalid;
                c.RenderTextureView = TextureViewHandle.Invalid;
                if (c.Host == null)
                {
                    GuiCanvasHost made = new GuiCanvasHost();
                    _ = tier.Root!.AddChild(made);
                    tier.Canvases.Add(made);
                    c.Host = made;
                }

                GuiCanvasHost host = (GuiCanvasHost)c.Host;
                host.Configure(c.Order, c.ScalerMode, c.ReferenceResolution);
                seen.Add(host);
                if ((c.Root != null) && (c.Root.Parent == null))
                {
                    _ = host.AddChild(c.Root);
                }
            }

            if (c.Root == null)
            {
                return;
            }

            ApplySheet(c.Sheet.Get, c.Root, ref c.SheetFrom, "canvas");
            c.Root.Displayed = c.Visible && tier.Scene.IsEffectivelyActive(entity);
            c.Root.SetInert(!c.Interactive);
        });

        // The hosts whose canvas went (despawned, the component removed, drawn into a texture
        // now), then the order: by `order`, stably, after whatever else the root holds.
        List<GuiCanvasHost> hosts = [];
        for (int i = 0; i < tier.Canvases.Count;)
        {
            GuiCanvasHost host = tier.Canvases[i];
            if (seen.Contains(host))
            {
                hosts.Add(host);
                i++;
                continue;
            }

            tier.Root!.RemoveChild(host);
            tier.Canvases.RemoveAt(i);
        }

        // In the root's order, for the sort.
        for (int i = 1; i < hosts.Count; i++)
        {
            for (int j = i; (j > 0)
                && (tier.Root!.GetChildIndex(hosts[j]) < tier.Root.GetChildIndex(hosts[j - 1]));
                j--)
            {
                (hosts[j - 1], hosts[j]) = (hosts[j], hosts[j - 1]);
            }
        }

        bool sorted = true;
        for (int i = 1; i < hosts.Count; i++)
        {
            sorted = sorted && (hosts[i - 1].Order <= hosts[i].Order);
        }

        if (sorted)
        {
            return;
        }

        // A stable insertion sort.
        for (int i = 1; i < hosts.Count; i++)
        {
            for (int j = i; (j > 0) && (hosts[j - 1].Order > hosts[j].Order); j--)
            {
                (hosts[j - 1], hosts[j]) = (hosts[j], hosts[j - 1]);
            }
        }

        foreach (GuiCanvasHost host in hosts)
        {
            tier.Root!.SetChildIndex(host, tier.Root.ChildCount - 1);
        }
    }

    /// Each billboard's tree in line with its component, in the scene's billboard layer (rebuilt
    /// when its document changes, its sheet, shown while it and its entity are); the trees of
    /// billboards gone swept. Where each shows is a view's (PlaceBillboards).
    private void SyncBillboards(GuiSceneTier tier)
    {
        List<Node> seen = [];
        GuiBillboardComponentManager? billboards =
            tier.Scene!.GetSystem<GuiBillboardComponentManager>();
        billboards?.ForEachEdit((ref GuiBillboardComponent c, EntityHandle entity) =>
        {
            _ = RebuildIfChanged(c.Document.Get, ref c.Root, ref c.BuiltFrom, ref c.SheetFrom);
            if (c.Root == null)
            {
                return;
            }

            if (c.Root.Parent == null)
            {
                c.Root.EditLayoutStyle(s => s.Placement = Position.Absolute);
                _ = tier.Billboards!.AddChild(c.Root);
            }

            seen.Add(c.Root);
            ApplySheet(c.Sheet.Get, c.Root, ref c.SheetFrom, "billboard");
            c.Root.Displayed = c.Visible && tier.Scene.IsEffectivelyActive(entity);
        });

        // The layer's half of each tree whose billboard went.
        for (int i = tier.Billboards!.ChildCount - 1; i >= 0; i--)
        {
            Node? child = tier.Billboards.GetChildAt(i);
            if ((child != null) && !seen.Contains(child))
            {
                tier.Billboards.RemoveChild(child);
            }
        }
    }

    /// Each world panel's tree in line with its component, in a root of its own for its texture.
    /// Its pointer (the ray, hover, click) is the input pump's (PanelUnderPointer).
    private void SyncPanels(GuiSceneTier tier)
    {
        GuiWorldPanelComponentManager? panels =
            tier.Scene!.GetSystem<GuiWorldPanelComponentManager>();
        panels?.ForEachEdit((ref GuiWorldPanelComponent c, EntityHandle entity) =>
        {
            _ = RebuildIfChanged(c.Document.Get, ref c.Root, ref c.BuiltFrom, ref c.SheetFrom);
            c.RenderRoot = (c.Root != null) ? TextureRootFor(tier.Scene, entity, c.Root) : null;
            if (c.Root == null)
            {
                c.RenderTexture = TextureHandle.Invalid;
                c.RenderTextureView = TextureViewHandle.Invalid;
                return;
            }

            ApplySheet(c.Sheet.Get, c.Root, ref c.SheetFrom, "panel");
            c.Root.Displayed = c.Visible && tier.Scene.IsEffectivelyActive(entity);
            c.Root.SetInert(!c.Interactive);
        });
    }

    /// Each shown billboard placed for `view`: hung by its bottom centre on its projected point
    /// (its size the last layout's: a new one settles the next frame), scaled toward that point,
    /// hidden behind the camera, keeping its layout so nothing else moves.
    private static void PlaceBillboards(GuiSceneTier tier, SceneOverlayView view)
    {
        GuiBillboardComponentManager? billboards =
            tier.Scene!.GetSystem<GuiBillboardComponentManager>();
        if (billboards == null)
        {
            return;
        }

        Float2 viewport = new Float2(view.ViewportWidth, view.ViewportHeight);
        billboards.ForEach((ref GuiBillboardComponent c, EntityHandle entity) =>
        {
            if ((c.Root == null) || !c.Root.Displayed)
            {
                return;
            }

            GuiBillboardPlacement placement = GuiWorldMath.PlaceBillboard(c,
                tier.Scene!.GetWorldMatrix(entity), view.ViewProjection, view.CameraPosition,
                viewport);
            c.Root.Visible = placement.Shown;
            if (!placement.Shown)
            {
                return;
            }

            Float2 size = c.Root.Size;
            Float2 corner = new Float2(placement.Anchor.X - (size.X * 0.5f),
                placement.Anchor.Y - size.Y);
            c.Root.EditLayoutStyle(s =>
            {
                s.Left = LayoutLength.Px(corner.X);
                s.Top = LayoutLength.Px(corner.Y);
            });
            c.Root.ScaleOrigin = new Float2(size.X * 0.5f, size.Y);
            c.Root.Scale = new Float2(placement.Scale, placement.Scale);
        });
    }
}
