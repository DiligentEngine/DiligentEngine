using Diligent.Editor.ViewportTools;
using Diligent.GUI;
using Diligent.Render;

namespace Diligent.Editor.App.Tests;

/// A viewport tool that only carries an id; the panel seam keys on Id alone.
internal sealed class FakeTool(string id) : IViewportTool
{
    public string Id { get; } = id;

    public string DisplayName => Id;

    public bool IsAvailable => true;

    public string StatusText => string.Empty;

    public void OnActivate()
    {
    }

    public void OnDeactivate()
    {
    }

    public bool Update(in ViewportToolInput input) => false;

    public void Draw(DebugDraw drawList)
    {
    }
}

/// A panel provider for one tool id. Counts CreatePanel calls; can be told to yield no panel
/// (the "this context has nothing to show" path).
internal sealed class FakeProvider(string toolId, bool yieldNull = false)
    : IViewportToolPanelProvider
{
    private readonly bool m_null = yieldNull;

    internal int CreateCount { get; private set; }

    public string ToolId { get; } = toolId;

    public Node? CreatePanel(IViewportTool tool, in ViewportToolHostContext context)
    {
        CreateCount++;
        return m_null ? null : new Panel();
    }
}
