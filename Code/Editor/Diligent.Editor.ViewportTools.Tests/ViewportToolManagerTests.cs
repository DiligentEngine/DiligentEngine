using System.Collections.Generic;
using Diligent.Render;
using Xunit;

namespace Diligent.Editor.ViewportTools.Tests;

public sealed class ToolLog
{
    public int Activations { get; set; }

    public int Deactivations { get; set; }

    public int Updates { get; set; }
}

public sealed class TestTool : IViewportTool
{
    private readonly ToolLog m_log;

    public TestTool(string id, ToolLog log)
    {
        Id = id;
        m_log = log;
        Category = string.Empty;
    }

    public TestTool(string id, string category, ToolLog log)
        : this(id, log) => Category = category;

    public bool Available { get; set; } = true;

    public bool Consume { get; set; }

    public string Id { get; }

    public string DisplayName => Id;

    public string Category { get; }

    public bool IsAvailable => Available;

    public string StatusText => string.Empty;

    public void OnActivate() => m_log.Activations++;

    public void OnDeactivate() => m_log.Deactivations++;

    public bool Update(in ViewportToolInput input)
    {
        m_log.Updates++;
        return Consume;
    }

    public void Draw(DebugDraw drawList)
    {
    }
}

public sealed class TestProvider : IViewportToolProvider
{
    private readonly ToolLog m_log;

    public TestProvider(ToolLog log) => m_log = log;

    public void CreateTools(ViewportToolManager manager, in ViewportToolHostContext context) =>
        manager.Add(new TestTool("provided", m_log));
}

/// The activation state machine (first added is default and active, ActivateById round trip, gesture
/// end on switch), the availability fallback, routing of the consumed flag, and the registry
/// (explicit, idempotent, never the default).
public sealed class ViewportToolManagerTests
{
    [Fact]
    public void TheFirstToolAddedIsTheDefaultAndStartsActive()
    {
        ViewportToolManager manager = new ViewportToolManager();
        Assert.Null(manager.ActiveTool);

        // An empty manager consumes nothing.
        Assert.False(manager.Update(new ViewportToolInput()));

        ToolLog logA = new ToolLog();
        IViewportTool? a = manager.Add(new TestTool("select", logA));
        Assert.NotNull(a);
        Assert.Same(a, manager.ActiveTool);

        // Activated on Add, not lazily.
        Assert.Equal(1, logA.Activations);

        ToolLog logB = new ToolLog();
        IViewportTool? b = manager.Add(new TestTool("brush", logB));

        // A later Add never steals activation.
        Assert.Same(a, manager.ActiveTool);
        Assert.Equal(0, logB.Activations);
        Assert.Equal(2, manager.Count);
        Assert.Same(b, manager.FindById("brush"));
        Assert.Null(manager.FindById("nope"));
        Assert.Same(b, manager.ToolAt(1));
        Assert.Null(manager.ToolAt(2));
    }

    [Fact]
    public void ActivateByIdSwitchesWithTheGestureEndGuaranteeAndDefaultReturns()
    {
        ViewportToolManager manager = new ViewportToolManager();
        ToolLog logA = new ToolLog();
        ToolLog logB = new ToolLog();
        _ = manager.Add(new TestTool("select", logA));
        IViewportTool? b = manager.Add(new TestTool("brush", logB));

        Assert.True(manager.ActivateById("brush"));
        Assert.Same(b, manager.ActiveTool);

        // The old tool ended its gesture before the new activated.
        Assert.Equal(1, logA.Deactivations);
        Assert.Equal(1, logB.Activations);

        // Re-activating the active tool is a no-op success.
        Assert.True(manager.ActivateById("brush"));
        Assert.Equal(1, logB.Activations);
        Assert.Equal(0, logB.Deactivations);

        // Unknown id: refused, state unchanged.
        Assert.False(manager.ActivateById("unknown"));
        Assert.Same(b, manager.ActiveTool);

        manager.ActivateDefault();
        Assert.Equal("select", manager.ActiveTool!.Id);
        Assert.Equal(1, logB.Deactivations);
        Assert.Equal(2, logA.Activations);
    }

    [Fact]
    public void AnUnavailableToolIsRefusedAndALapsingActiveToolFallsBackBeforeItsNextUpdate()
    {
        ViewportToolManager manager = new ViewportToolManager();
        ToolLog logA = new ToolLog();
        ToolLog logB = new ToolLog();
        _ = manager.Add(new TestTool("select", logA));
        TestTool brush = (TestTool)manager.Add(new TestTool("brush", logB))!;

        brush.Available = false;

        // Unavailable: activation refused.
        Assert.False(manager.ActivateById("brush"));

        brush.Available = true;
        Assert.True(manager.ActivateById("brush"));

        // The terrain got deleted mid-session.
        brush.Available = false;
        _ = manager.Update(new ViewportToolInput());
        Assert.Equal("select", manager.ActiveTool!.Id);

        // The dead tool never saw another frame.
        Assert.Equal(0, logB.Updates);
        Assert.Equal(1, logB.Deactivations);

        // The default took the same frame.
        Assert.Equal(1, logA.Updates);
    }

    [Fact]
    public void UpdateReturnsTheActiveToolsConsumedFlag()
    {
        ViewportToolManager manager = new ViewportToolManager();
        ToolLog log = new ToolLog();
        TestTool tool = (TestTool)manager.Add(new TestTool("select", log))!;
        Assert.False(manager.Update(new ViewportToolInput()));
        tool.Consume = true;
        Assert.True(manager.Update(new ViewportToolInput()));
    }

    [Fact]
    public void TheProviderRegistryIsExplicitIdempotentAndNeverTheDefault()
    {
        // The registry is process-global: only relative effects are asserted, so the case stays
        // order-independent.
        ToolLog log = new ToolLog();
        TestProvider provider = new TestProvider(log);
        int before = ViewportToolProviderRegistry.Count;
        ViewportToolProviderRegistry.Register(provider);

        // Duplicate: ignored.
        ViewportToolProviderRegistry.Register(provider);
        Assert.Equal(before + 1, ViewportToolProviderRegistry.Count);

        ViewportToolManager manager = new ViewportToolManager();
        ToolLog defaultLog = new ToolLog();
        _ = manager.Add(new TestTool("select", defaultLog));

        // Null members: a bare host.
        ViewportToolProviderRegistry.CreateAll(manager, new ViewportToolHostContext());

        IViewportTool? provided = manager.FindById("provided");
        Assert.NotNull(provided);

        // Provider tools never default.
        Assert.Equal("select", manager.ActiveTool!.Id);
        Assert.Equal(0, log.Activations);

        // Its plugin unloads: a page built after offers none of its tools.
        ViewportToolProviderRegistry.Unregister(provider);
        Assert.Equal(before, ViewportToolProviderRegistry.Count);
        ViewportToolManager later = new ViewportToolManager();
        _ = later.Add(new TestTool("select", defaultLog));
        ViewportToolProviderRegistry.CreateAll(later, new ViewportToolHostContext());
        Assert.Null(later.FindById("provided"));
    }

    /// The palette grouping: a category with two or more tools is one group, a lone tool or an
    /// uncategorised one stands by itself, and the default at index 0 never appears.
    [Fact]
    public void ToolsGroupByCategoryInFirstAppearanceOrder()
    {
        ToolLog log = new ToolLog();
        ViewportToolManager manager = new ViewportToolManager();

        // The default, never palette.
        _ = manager.Add(new TestTool("select", log));
        _ = manager.Add(new TestTool("terrain.sculpt", "Terrain", log));
        _ = manager.Add(new TestTool("vegetation.paint", "Vegetation", log));
        _ = manager.Add(new TestTool("terrain.splat", "Terrain", log));

        // Uncategorised: stands alone.
        _ = manager.Add(new TestTool("spline", log));

        List<ViewportToolGroup> groups = [];
        ViewportToolGrouping.Group(manager, groups);

        Assert.Equal(3, groups.Count);

        // Registration order decides where a category sits, not where its second tool lands.
        Assert.Equal("Terrain", groups[0].Category);
        Assert.Equal(2, groups[0].ToolIds.Count);
        Assert.Equal("terrain.sculpt", groups[0].ToolIds[0]);
        Assert.Equal("terrain.splat", groups[0].ToolIds[1]);
        Assert.Equal("Vegetation", groups[1].Category);
        Assert.Single(groups[1].ToolIds);
        Assert.Equal(string.Empty, groups[2].Category);
        Assert.Single(groups[2].ToolIds);
        Assert.Equal("spline", groups[2].ToolIds[0]);
    }
}
