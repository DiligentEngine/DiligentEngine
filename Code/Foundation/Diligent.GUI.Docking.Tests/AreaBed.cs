// The namespace is DockingTests, not Docking.Tests: the module's own static class is Docking, and
// a namespace of that name would shadow it here.

namespace Diligent.GUI.DockingTests;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.DockingTests.DockingFixtures;

/// A DockArea 800 by 600 in a root, four panels registered (the console may not close), the scene
/// tabbed in the central stack.
public sealed class AreaBed : IDisposable
{
    public AreaBed()
    {
        Root = NewRoot(800.0f, 600.0f);
        Area.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(800.0f);
            s.Height = LayoutLength.Px(600.0f);
        });

        Root.AddChild(Area);
        string[] ids = ["scene", "profiler", "memory", "console"];
        string[] titles = ["Scene", "Profiler", "Memory", "Console"];
        for (int i = 0; i < 4; i++)
        {
            // The console may not close.
            Assert.True(Controller.Register(PanelNamed(ids[i], titles[i], i != 3)));
        }

        Area.Show(Controller);
        Assert.True(Controller.Edit(l => l.InsertTab("scene", l.CentralStack)).Ok);
        Lay();
    }

    public SceneRoot Root { get; }

    public DockController Controller { get; } = new DockController();

    public DockArea Area { get; } = new DockArea();

    public EventDispatcher D => Root.EventDispatcher!;

    public void Lay()
    {
        _ = Root.UpdateLayout();

        // The tabs a size of their own: with no font their text measures nothing.
        string[] ids = ["scene", "profiler", "memory", "console"];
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

    /// The dock space showing a panel: the main one or a float's.
    public DockSpace? SpaceOf(string panel)
    {
        if (Area.MainSpace.PageOf(panel) != null)
        {
            return Area.MainSpace;
        }

        for (int i = 0; i < Area.FloatCount; i++)
        {
            if (Area.GetFloat(i)!.Space.PageOf(panel) != null)
            {
                return Area.GetFloat(i)!.Space;
            }
        }

        return null;
    }

    public Tab? TabOf(string panel)
    {
        DockSpace? space = SpaceOf(panel);
        if (space == null)
        {
            return null;
        }

        TabPage? page = space.PageOf(panel);
        if (space.WidgetOf(Controller.Layout.StackOf(panel)) is not TabView view)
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

    public DockSurfaceId Float(string panel, Rectangle bounds)
    {
        DockSurfaceId made = Docking.NoDock;
        Assert.True(Controller.Edit(l => l.Float(panel, bounds, out made)).Ok);
        Lay();
        return made;
    }

    /// The root (and the area with it, leaving the controller's views) before the controller.
    public void Dispose()
    {
        Area.Dispose();
        Root.Dispose();
        Controller.Dispose();
    }
}

/// Windows of their own for the floats, each a root of the bed's GUI at a place on a screen, the
/// area's root at 1000,500 on it; the GUI's root places as a host that places windows tells them.
public sealed class FakeWindows : IDockWindows, IRootPlaces
{
    private readonly AreaBed m_bed;

    public FakeWindows(AreaBed bed) => m_bed = bed;

    public List<FakeWindow> Shown { get; } = [];

    public Float2 Origin { get; set; } = new Float2(1000.0f, 500.0f);

    public int Opens { get; set; }

    public int Closes { get; set; }

    public int Places { get; set; }

    public bool Refuse { get; set; }

    public FakeWindow? Find(DockSurfaceId surface)
    {
        foreach (FakeWindow each in Shown)
        {
            if (each.Surface == surface)
            {
                return each;
            }
        }

        return null;
    }

    public bool Open(DockSurfaceId surface, Node content, Rectangle bounds, string title)
    {
        if (Refuse)
        {
            return false;
        }

        FakeWindow made = new FakeWindow
        {
            Surface = surface,
            Root = new SceneRoot(m_bed.Root.Context)
            {
                Size = new Float2(bounds.Width, bounds.Height),
            },
            Bounds = bounds,
            Title = title,
        };

        made.Root!.AddChild(content);
        _ = made.Root.UpdateLayout();
        Shown.Add(made);
        Opens++;
        return true;
    }

    public void Close(DockSurfaceId surface)
    {
        for (int i = 0; i < Shown.Count; i++)
        {
            if (Shown[i].Surface != surface)
            {
                continue;
            }

            FakeWindow gone = Shown[i];
            gone.Root!.RemoveAllChildren();
            Shown.RemoveAt(i);
            Closes++;
            return;
        }
    }

    public void Place(DockSurfaceId surface, Rectangle bounds)
    {
        FakeWindow? each = Find(surface);
        if (each != null)
        {
            each.Bounds = bounds;
        }

        Places++;
    }

    public void SetTitle(DockSurfaceId surface, string title)
    {
        FakeWindow? each = Find(surface);
        if (each != null)
        {
            each.Title = title;
        }
    }

    public void Raise(DockSurfaceId surface)
    {
        FakeWindow? each = Find(surface);
        if (each != null)
        {
            each.Raises++;
        }
    }

    public bool ToScreen(Node node, Float2 local, out Float2 screen)
    {
        screen = default;
        Float2 world = node.ConvertToWorldSpace(local);
        Node? top = node.RootNode;
        if (top == m_bed.Root)
        {
            screen = new Float2(Origin.X + world.X, Origin.Y + world.Y);
            return true;
        }

        foreach (FakeWindow each in Shown)
        {
            if (top == each.Root)
            {
                screen = new Float2(each.Bounds.X + world.X, each.Bounds.Y + world.Y);
                return true;
            }
        }

        return false;
    }

    // IRootPlaces: the area's root and each window's.
    public EventDispatcher? DispatcherAt(Float2 screen, out Float2 local)
    {
        local = default;
        foreach (FakeWindow each in Shown)
        {
            if ((screen.X >= each.Bounds.X) && (screen.Y >= each.Bounds.Y)
                && (screen.X < each.Bounds.X + each.Bounds.Width)
                && (screen.Y < each.Bounds.Y + each.Bounds.Height))
            {
                local = new Float2(screen.X - each.Bounds.X, screen.Y - each.Bounds.Y);
                return each.Root!.EventDispatcher;
            }
        }

        if ((screen.X >= Origin.X) && (screen.Y >= Origin.Y)
            && (screen.X < Origin.X + 800.0f) && (screen.Y < Origin.Y + 600.0f))
        {
            local = new Float2(screen.X - Origin.X, screen.Y - Origin.Y);
            return m_bed.Root.EventDispatcher;
        }

        return null;
    }

    public bool ToScreen(EventDispatcher dispatcher, Float2 local, out Float2 screen)
    {
        screen = default;
        if (dispatcher == m_bed.Root.EventDispatcher)
        {
            screen = new Float2(Origin.X + local.X, Origin.Y + local.Y);
            return true;
        }

        foreach (FakeWindow each in Shown)
        {
            if (dispatcher == each.Root!.EventDispatcher)
            {
                screen = new Float2(each.Bounds.X + local.X, each.Bounds.Y + local.Y);
                return true;
            }
        }

        return false;
    }

    public sealed class FakeWindow
    {
        public DockSurfaceId Surface { get; set; } = Docking.NoDock;

        public SceneRoot? Root { get; set; }

        public Rectangle Bounds { get; set; }

        public string Title { get; set; } = string.Empty;

        public int Raises { get; set; }
    }
}
