using System;
using System.Collections.Generic;
using Diligent.Editor.ViewportTools;
using Diligent.GUI;

namespace Diligent.Editor.App;

/// A UI-tier settings panel for a viewport tool "mode". A viewport tool is UI-free, so a tool that
/// wants an on-screen settings surface while it is active (a terrain brush's panel) registers one of
/// these, keyed by its tool's Id, one layer up; the scene page mounts the matching panel whenever
/// the active tool changes, in its one place, the HUD's tool panel (the dock and overlay placements
/// it had were never used). The panel's lifetime is activation-scoped, the node created on activate
/// and dropped on deactivate, so durable edit state lives in the tool or its domain lib, never in
/// the node. Static lifetime: explicit registration, never discovery.
public interface IViewportToolPanelProvider
{
    /// The tool this panel belongs to; matches IViewportTool.Id.
    string ToolId { get; }

    /// Builds the panel's body for one host activation (the host gives it its chrome: the tool's
    /// name, a fold and a close), given the active tool (a provider downcasts it to its concrete
    /// tool, the id matched) and the same context the tool got. Null means this context has nothing
    /// to show and the host shows no panel.
    Node? CreatePanel(IViewportTool tool, in ViewportToolHostContext context);
}

/// The registry of tool-panel providers, keyed by tool id. `Global` is the process-wide instance the
/// scene page consumes; a private one lets a test exercise a host against its own providers.
public sealed class ViewportToolPanelRegistry
{
    /// Borrowed, static lifetime.
    private readonly List<IViewportToolPanelProvider> m_providers = [];

    public static ViewportToolPanelRegistry Global { get; } = new ViewportToolPanelRegistry();

    public int Count => m_providers.Count;

    /// Idempotent on the same provider; a second provider for an already-registered tool id is
    /// ignored, first wins, so a double-registered registrar cannot swap a page's panel.
    public void Register(IViewportToolPanelProvider? provider)
    {
        if (provider == null)
        {
            return;
        }

        foreach (IViewportToolPanelProvider existing in m_providers)
        {
            if (ReferenceEquals(existing, provider) || (existing.ToolId == provider.ToolId))
            {
                return;
            }
        }

        m_providers.Add(provider);
    }

    /// Removes a provider (a plugin's, as it unloads): its tool shows no panel after.
    public void Unregister(IViewportToolPanelProvider provider)
    {
        for (int i = 0; i < m_providers.Count; i++)
        {
            if (ReferenceEquals(m_providers[i], provider))
            {
                m_providers.RemoveAt(i);
                return;
            }
        }
    }

    /// The provider for a tool id, or null when that tool has no panel.
    public IViewportToolPanelProvider? FindByToolId(string toolId)
    {
        foreach (IViewportToolPanelProvider provider in m_providers)
        {
            if (provider.ToolId == toolId)
            {
                return provider;
            }
        }

        return null;
    }
}

/// Watches a ViewportToolManager's active tool and mounts and unmounts the matching panel through
/// host-supplied callbacks. Pure control logic, no widget of its own, so it tests without a live
/// viewport: the host owns where the panel shows. Call Sync once per frame from the host's update,
/// not mid dispatch, since a mount tears down the previous panel.
///
/// The mounted panel is BORROWED by the mount callback: the host shows it for the activation, and
/// the clear callback removes it from wherever it went. Where the Beef held a reference of its own
/// for the activation's length, the collector keeps the node alive while this host names it.
public sealed class ViewportToolPanelHost
{
    private readonly ViewportToolManager m_tools;

    private readonly ViewportToolPanelRegistry m_registry;

    private readonly ViewportToolHostContext m_context;

    private readonly System.Action<Node, IViewportTool>? m_mount;

    private readonly System.Action? m_clear;

    /// `mount` receives the freshly built panel and the tool it is for (for its chrome); `clear`
    /// removes whatever mount last showed. Both fire only on an active-tool change.
    public ViewportToolPanelHost(ViewportToolManager tools, ViewportToolPanelRegistry registry,
        in ViewportToolHostContext context, System.Action<Node, IViewportTool>? mount,
        System.Action? clear)
    {
        m_tools = tools;
        m_registry = registry;
        m_context = context;
        m_mount = mount;
        m_clear = clear;
    }

    /// Keeps the mounted panel for its activation.
    public Node? CurrentPanel { get; private set; }

    /// The active tool id at the last Sync; empty for none.
    public string CurrentToolId { get; private set; } = string.Empty;

    /// Re-mounts the panel if the active tool changed since the last call; otherwise a no-op.
    public void Sync()
    {
        IViewportTool? active = m_tools.ActiveTool;
        string activeId = active?.Id ?? string.Empty;
        if (activeId == CurrentToolId)
        {
            return;
        }

        // Tear down the panel of the tool being left, then build the one for the tool being
        // entered, so the host never shows two panels at once.
        if (CurrentPanel != null)
        {
            m_clear?.Invoke();
            CurrentPanel = null;
        }

        CurrentToolId = activeId;
        if (activeId.Length == 0)
        {
            return;
        }

        IViewportToolPanelProvider? provider = m_registry.FindByToolId(activeId);
        Node? panel = provider?.CreatePanel(active!, m_context);
        if (panel == null)
        {
            return;
        }

        CurrentPanel = panel;
        m_mount?.Invoke(panel, active!);
    }
}
