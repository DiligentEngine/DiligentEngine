// The namespace is DockingTests, not Docking.Tests: the module's own static class is Docking, and
// a namespace of that name would shadow it here.

namespace Diligent.GUI.DockingTests;

using System;
using Diligent.Core;
using Xunit;

/// What the docking tests share.
public static class DockingFixtures
{
    /// A root of a GUI of its own, `width` by `height`.
    public static SceneRoot NewRoot(float width, float height)
    {
        SceneRoot root = new SceneRoot(new GUIContext())
        {
            Size = new Float2(width, height),
        };

        return root;
    }

    public static TimeSpan Seconds(double s) =>
        TimeSpan.FromTicks((long)(s * TimeSpan.TicksPerSecond));

    /// doctest's Approx: within a relative epsilon (scaled by 1 plus the larger magnitude).
    public static bool Near(double a, double b, double epsilon = 1.2e-5) =>
        System.Math.Abs(a - b)
            < epsilon * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    public static Float2 Centre(Rect r) =>
        new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));

    public static Rect Bounds(Node n) => n.ScreenBounds;

    /// A description of `id` whose content is a Panel; the caller registers it.
    public static DockPanelDescription PanelNamed(string id, string title = "",
        bool closable = true) =>
        new DockPanelDescription
        {
            Id = id,
            Title = title,
            Closable = closable,
            Factory = () => new Panel(),
        };
}

/// The bed the drop and keyboard tests share: a DockSpace in a root, five panels registered, four
/// docked (scene and inspector tabbed in the central stack, the hierarchy beside it on the left, a
/// quarter, the console under the central stack), and the moves a user makes on it.
public class DockBed : IDisposable
{
    public DockBed()
    {
        Root = DockingFixtures.NewRoot(800.0f, 600.0f);
        Space.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(800.0f);
            s.Height = LayoutLength.Px(600.0f);
        });

        Root.AddChild(Space);
        string[] ids = ["scene", "inspector", "hierarchy", "console", "log"];
        foreach (string id in ids)
        {
            Assert.True(Controller.Register(DockingFixtures.PanelNamed(id)));
        }

        Space.Show(Controller, Controller.Layout.MainSurface);
        DockNodeId central = Controller.Layout.CentralStack;
        Assert.True(Controller.Edit(l => l.InsertTab("scene", central)).Ok);
        Assert.True(Controller.Edit(l => l.InsertTab("inspector", central)).Ok);
        Assert.True(Controller.Edit(
            l => l.InsertBeside("hierarchy", central, DockSide.Start, 0.25f)).Ok);
        Assert.True(Controller.Edit(
            l => l.InsertBeside("console", central, DockSide.Bottom, 0.3f)).Ok);
        Lay();
    }

    public SceneRoot Root { get; }

    public DockController Controller { get; } = new DockController();

    public DockSpace Space { get; } = new DockSpace();

    public EventDispatcher D => Root.EventDispatcher!;

    public void Lay()
    {
        _ = Root.UpdateLayout();

        // The tabs a size of their own: with no font their text measures nothing.
        string[] ids = ["scene", "inspector", "hierarchy", "console"];
        foreach (string id in ids)
        {
            Tab? tab = TabOf(id);
            tab?.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(80.0f);
                s.Height = LayoutLength.Px(24.0f);
            });
        }

        _ = Root.UpdateLayout();
    }

    public DockNodeId StackOf(string panel) => Controller.Layout.StackOf(panel);

    public TabView? ViewOf(string panel) => Space.WidgetOf(StackOf(panel)) as TabView;

    public Tab? TabOf(string panel)
    {
        TabView? view = ViewOf(panel);
        TabPage? page = Space.PageOf(panel);
        if ((view == null) || (page == null))
        {
            return null;
        }

        for (int i = 0; i < view.PageCount; i++)
        {
            if (view.GetPage(i) == page)
            {
                return view.Bar.GetTab(i);
            }
        }

        return null;
    }

    /// A tab torn out of its strip (pulled down into its stack).
    public void Tear(string panel)
    {
        Tab? tab = TabOf(panel);
        Assert.NotNull(tab);
        Float2 at = DockingFixtures.Centre(DockingFixtures.Bounds(tab));
        _ = D.InjectMouseDown(at, MouseButton.Left);
        _ = D.InjectMouseMove(new Float2(at.X, at.Y + 50.0f));
        _ = D.InjectMouseMove(new Float2(at.X, at.Y + 60.0f));
        Assert.True(D.IsDragging);
    }

    public void Over(Float2 at) => D.InjectMouseMove(at);

    public void Release(Float2 at) => D.InjectMouseUp(at, MouseButton.Left);

    public bool Preview(out Rect outBounds) => Space.GetPreviewBounds(out outBounds);

    /// The root (and the space with it, leaving the controller's views) before the controller.
    public void Dispose()
    {
        Space.StopShowing();
        Root.Dispose();
        Controller.Dispose();
        GC.SuppressFinalize(this);
    }
}
