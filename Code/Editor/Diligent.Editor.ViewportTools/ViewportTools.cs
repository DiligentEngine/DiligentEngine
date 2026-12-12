using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Shell;

namespace Diligent.Editor.ViewportTools;

/// The host's GPU pick seam, the render subsystem's RequestPick over the page's viewport key: a tool
/// asks for the entities under a pixel rect of the view and polls for the answer a few frames later.
/// Null on the host context means no GPU picking, and the tool's CPU pick stands alone.
public interface IViewportPicker
{
    /// The rect in view pixels. Returns nought when nothing could answer: no renderer, no view.
    uint RequestPick(int x, int y, uint width, uint height);

    /// True once the request answered: the hits are the live entities in the rect, at most one for a
    /// 1x1 rect. A request that expired answers with no hits.
    bool TryTakePick(uint request, List<EntityHandle> hits);
}

public struct ViewportRay
{
    public ViewportRay()
    {
    }

    public Float3 Origin = Float3.Zero;

    public Float3 Direction = new Float3(0.0f, 0.0f, -1.0f);
}

/// One frame of viewport input, built by the host: the page owns camera policy, so it masks buttons
/// and nulls the keyboard while the camera owns the mouse. A plain struct, so tests script whole
/// gestures without a viewport.
public struct ViewportToolInput
{
    public ViewportToolInput()
    {
    }

    public ViewportRay Ray = new ViewportRay();

    public Float3 CameraPosition = Float3.Zero;

    public Float3 CameraForward = new Float3(0.0f, 0.0f, -1.0f);

    public Float3 CameraUp = new Float3(0.0f, 1.0f, 0.0f);

    public float FovY = 1.0472f;

    /// Above nought: an orthographic view this tall, in world units.
    public float OrthoHeight;

    /// False when the pointer is not over the viewport this frame: a tool keeps its selection
    /// tracking visuals in sync but clears hover, ignores buttons, and finishes or aborts an
    /// in-flight gesture.
    public bool PointerValid = true;

    /// The pointer in view pixels (y down, row nought at the top) and the view's size: what a GPU
    /// pick needs. Meaningful only while PointerValid and the size is non-zero.
    public int PointerX;

    public int PointerY;

    public uint ViewportWidth;

    public uint ViewportHeight;

    /// Strictly "the pointer is over the viewport" (PointerValid also admits focused but not
    /// hovered, so hotkeys keep working); click-initiated gestures require this one.
    public bool PointerOver = true;

    public bool LeftPressed;

    public bool LeftDown;

    public bool LeftReleased;

    public bool Ctrl;

    public bool Shift;

    /// Vertical scroll this frame, for brush resize and the like.
    public float WheelDelta;

    /// A continuous brush scales its per-dab delta by this.
    public float DeltaSeconds;

    /// True while edits are refused (Simulate mode): tools may hover and inspect, the host still
    /// picks selection, but no tool may open a command or mutate anything.
    public bool EditingLocked;

    /// Null while the camera owns input; tools read key edges for their hotkeys and must tolerate
    /// null every frame.
    public IKeyboard? Keyboard;
}

/// Everything a scene-viewport tool may need at creation, in framework-known types only; a tool that
/// needs page-specific context is created by the page directly. All borrowed; null in headless hosts
/// and tests.
public struct ViewportToolHostContext
{
    public ViewportToolHostContext()
    {
    }

    public Scene? Scene;

    public EditorCommandStack? Commands;

    public Selection<Guid>? EntitySelection;

    /// A tool that edits a cooked product live registers a closure that writes the edit back to its
    /// source asset; the editor save flow drains it.
    public IAssetEditSink? AssetEdits;

    /// Thumbnails and the source content database, so a tool panel can present asset-backed choices
    /// richly.
    public EditorContext? EditorContext;

    /// The GPU pick seam; null means CPU picking only. Borrowed, the page owns it.
    public IViewportPicker? Picker;
}

/// A modal interaction mode of a 3D viewport: select plus gizmos is the default tool, terrain
/// sculpting and splat painting are modal tools, so the viewport has one input-routing path.
/// Implementations live in domain editor libraries, or the hosting page for its default tool, and
/// are held by a ViewportToolManager. Mutation goes through EditorCommandStack commands only.
public interface IViewportTool
{
    /// Stable identifier ("select", "terrain.sculpt"): palette state, tests, settings keys.
    string Id { get; }

    /// Palette label.
    string DisplayName { get; }

    /// Palette group ("Terrain", "Vegetation"); empty leaves the tool standing alone. A category
    /// with two or more tools folds into one dropdown labelled by it, so a domain takes one slot on
    /// the bar however many brushes it registers. Never localised here.
    string Category => string.Empty;

    /// Its icon, by its path under the data folder ("Editor/Icons/Types/SplineComponent.svg"): the
    /// palette's picture of it. Data the host draws, so the framework stays UI-free; empty: the host
    /// shows its name.
    string Icon => string.Empty;

    /// Registration is unconditional, relevance is contextual (a terrain brush needs a terrain).
    /// Checked every frame for the active tool; the manager falls back to the default tool when it
    /// turns false.
    bool IsAvailable { get; }

    /// Why IsAvailable is false, for the person who has just clicked the tool: the host says it as a
    /// notice when it refuses the activation, a toggle that silently snaps back reading as a dead
    /// button. One sentence naming what the scene lacks.
    string UnavailableReason => "This tool has nothing to work on in this scene.";

    /// One-line status readout for the viewport corner; empty for nothing.
    string StatusText { get; }

    void OnActivate();

    /// Must end any in-flight gesture so no half-applied command group survives a switch; the
    /// manager calls it before another tool activates.
    void OnDeactivate();

    /// One frame. True when the tool consumed the pointer (hot handle or active gesture), so the host
    /// suppresses its default click behaviour.
    bool Update(in ViewportToolInput input);

    /// Overlay drawing into the host viewport's debug-draw list, every frame for the active tool
    /// only.
    void Draw(DebugDraw drawList);
}

/// A domain editor library's tool contribution ("Editor.Terrain adds sculpt and splat"). Registered
/// explicitly from the library's registrar, never discovered.
public interface IViewportToolProvider
{
    /// Creates this provider's tools into the manager for one host; once per page.
    void CreateTools(ViewportToolManager manager, in ViewportToolHostContext context);
}

/// Owns the tools of one viewport host and routes input to the active one. The first tool added is
/// the default: always available, activated at start, fallen back to when the active tool deactivates
/// or becomes unavailable.
public sealed class ViewportToolManager
{
    private readonly List<IViewportTool> m_tools = [];

    /// From m_tools; null until the first Add.
    private IViewportTool? m_active;

    public int Count => m_tools.Count;

    public IViewportTool? ActiveTool => m_active;

    /// The first Add sets the default and active tool.
    public IViewportTool? Add(IViewportTool? tool)
    {
        if (tool == null)
        {
            return null;
        }

        m_tools.Add(tool);
        if (m_active == null)
        {
            m_active = tool;
            m_active.OnActivate();
        }

        return tool;
    }

    public IViewportTool? ToolAt(int index) =>
        ((index >= 0) && (index < m_tools.Count)) ? m_tools[index] : null;

    public IViewportTool? FindById(string id)
    {
        foreach (IViewportTool tool in m_tools)
        {
            if (tool.Id == id)
            {
                return tool;
            }
        }

        return null;
    }

    /// Deactivates the current tool first, so its gesture ends. False when the id is unknown or the
    /// tool reports unavailable; the already-active tool is a no-op success.
    public bool ActivateById(string id)
    {
        IViewportTool? target = FindById(id);
        if ((target == null) || !target.IsAvailable)
        {
            return false;
        }

        if (target == m_active)
        {
            return true;
        }

        m_active?.OnDeactivate();
        m_active = target;
        m_active.OnActivate();
        return true;
    }

    /// Back to the default tool; a no-op when it is active or nothing was added.
    public void ActivateDefault()
    {
        if ((m_tools.Count == 0) || (m_active == m_tools[0]))
        {
            return;
        }

        m_active?.OnDeactivate();
        m_active = m_tools[0];
        m_active.OnActivate();
    }

    /// Routes one frame to the active tool, falling back to the default first when the active one
    /// reports unavailable, so a dead tool never sees another frame.
    public bool Update(in ViewportToolInput input)
    {
        if (m_active == null)
        {
            return false;
        }

        if (!m_active.IsAvailable)
        {
            ActivateDefault();
        }

        return (m_active != null) && m_active.Update(input);
    }

    public void Draw(DebugDraw drawList) => m_active?.Draw(drawList);
}

/// One palette group: the tools sharing a Category, in registration order, or a lone uncategorised
/// tool.
///
/// Groups come in first-appearance order, so a domain's registration order still decides where its
/// dropdown sits on the bar.
public sealed class ViewportToolGroup
{
    /// Empty for a lone tool.
    public string Category = string.Empty;

    /// Never empty.
    public List<string> ToolIds { get; } = [];
}

public static class ViewportToolGrouping
{
    /// Groups every tool but the default, which is index 0 and is driven by the gizmo toggles rather
    /// than the palette.
    public static void Group(ViewportToolManager? manager, List<ViewportToolGroup> outGroups)
    {
        ArgumentNullException.ThrowIfNull(outGroups);
        if (manager == null)
        {
            return;
        }

        for (int i = 1; i < manager.Count; i++)
        {
            IViewportTool? tool = manager.ToolAt(i);
            if (tool == null)
            {
                continue;
            }

            string category = tool.Category;
            ViewportToolGroup? group = null;
            if (category.Length > 0)
            {
                foreach (ViewportToolGroup existing in outGroups)
                {
                    if (existing.Category == category)
                    {
                        group = existing;
                        break;
                    }
                }
            }

            if (group == null)
            {
                group = new ViewportToolGroup { Category = category };
                outGroups.Add(group);
            }

            group.ToolIds.Add(tool.Id);
        }
    }
}

/// The global provider registry. Pages call CreateAll after adding their default tool, so provider
/// tools can never become the default.
public static class ViewportToolProviderRegistry
{
    private static readonly List<IViewportToolProvider> Providers = [];

    public static int Count => Providers.Count;

    /// Duplicates are ignored, so a re-run registrar stays idempotent.
    public static void Register(IViewportToolProvider? provider)
    {
        if (provider == null)
        {
            return;
        }

        foreach (IViewportToolProvider existing in Providers)
        {
            if (ReferenceEquals(existing, provider))
            {
                return;
            }
        }

        Providers.Add(provider);
    }

    /// Removes a provider (a plugin's, as it unloads): pages built after it offer none of its tools.
    /// A page already open keeps the tools it made.
    public static void Unregister(IViewportToolProvider provider)
    {
        for (int i = 0; i < Providers.Count; i++)
        {
            if (ReferenceEquals(Providers[i], provider))
            {
                Providers.RemoveAt(i);
                return;
            }
        }
    }

    public static void CreateAll(ViewportToolManager manager, in ViewportToolHostContext context)
    {
        foreach (IViewportToolProvider provider in Providers)
        {
            provider.CreateTools(manager, context);
        }
    }
}
