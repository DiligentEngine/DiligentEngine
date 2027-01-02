// The namespace is DockingTests, not Docking.Tests: the module's own static class is
// Docking, and a namespace of that name would shadow it here.

namespace Diligent.GUI.DockingTests;

using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Xunit;

/// The dock layout as data: panels tabbed, docked beside a stack and at a surface's edge; moved,
/// floated, closed and shown where they were; shares that survive a child going; splits of one
/// axis merged; refusals that change nothing; and a long run of random operations after each of
/// which the layout still holds together; a floating surface docked whole; a stack moved whole
/// (its strip's grip).
public class DockLayoutTests
{
    [Fact]
    public void AMainSurfaceWithItsCentralStackEmptyAndKept()
    {
        DockLayout layout = new DockLayout();
        Assert.Single(layout.Surfaces);
        DockNodeId central = layout.CentralStack;
        Assert.NotEqual(Docking.NoDock, central);
        Assert.Equal(central, layout.FindSurface(layout.MainSurface)!.Root);
        Assert.Empty(layout.FindNode(central)!.Panels);
        Holds(layout);
    }

    [Fact]
    public void TabsAStackBesideASurfacesEdgeSplitsOfOneAxisMerged()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        Assert.True(layout.InsertTab("scene", central).Ok);
        Assert.True(layout.InsertTab("material", central).Ok);

        // The one tabbed in last.
        Assert.Equal(1u, layout.FindNode(central)!.Active);
        Assert.True(layout.InsertBeside("hierarchy", central, DockSide.Start, 0.25f).Ok);
        DockNode root = Root(layout, layout.MainSurface);
        Assert.False(root.IsStack);
        Assert.Equal(DockAxis.Horizontal, root.Axis);
        Assert.Equal(2, root.Children.Count);
        Assert.True(Near(root.Weights[0], 0.25f));

        // Another beside the central stack on the same axis joins the same split, parting its
        // share.
        Assert.True(layout.InsertBeside("inspector", central, DockSide.End, 0.4f).Ok);
        root = Root(layout, layout.MainSurface);
        Assert.Equal(3, root.Children.Count);
        Assert.True(Near(root.Weights[0], 0.25f));

        // 0.75 less its 0.4.
        Assert.True(Near(root.Weights[1], 0.45f));
        Assert.True(Near(root.Weights[2], 0.30f));

        // The console along the whole bottom: a vertical split over all of it.
        Assert.True(layout.InsertAtEdge("console", layout.MainSurface, DockSide.Bottom, 0.2f).Ok);
        root = Root(layout, layout.MainSurface);
        Assert.Equal(DockAxis.Vertical, root.Axis);
        Assert.True(Near(root.Weights[1], 0.2f));
        Assert.Equal(root.Children[1], layout.StackOf("console"));
        Holds(layout);
    }

    [Fact]
    public void AChildThatGoesGivesItsShareToItsNeighboursASplitOfOneGivesWay()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        Assert.True(layout.InsertBeside("a", central, DockSide.Start, 0.2f).Ok);

        // 0.2, 0.4, 0.4.
        Assert.True(layout.InsertBeside("b", central, DockSide.End, 0.5f).Ok);
        Assert.True(layout.SetWeights(
            Root(layout, layout.MainSurface).Id, [0.2f, 0.3f, 0.5f]).Ok);

        // Its 0.5 goes to the central stack, its one neighbour.
        Assert.True(layout.Close("b").Ok);
        DockNode root = Root(layout, layout.MainSurface);
        Assert.Equal(2, root.Children.Count);

        // `a` keeps its own.
        Assert.True(Near(root.Weights[0], 0.2f));
        Assert.True(Near(root.Weights[1], 0.8f));

        // The split of one gives way to the central stack.
        Assert.True(layout.Close("a").Ok);
        Assert.Equal(central, layout.FindSurface(layout.MainSurface)!.Root);
        Holds(layout);
    }

    [Fact]
    public void MovedBetweenStacksReorderedAmongItsOwnTabsRefusedBesideItselfAlone()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        Assert.True(layout.InsertTab("one", central).Ok);
        Assert.True(layout.InsertTab("two", central).Ok);
        Assert.True(layout.InsertTab("three", central).Ok);
        Assert.True(layout.MoveToTab("three", central, 0).Ok);
        Assert.Equal("three", layout.FindNode(central)!.Panels[0]);
        Assert.True(layout.MoveBeside("two", central, DockSide.Bottom).Ok);
        DockNodeId two = layout.StackOf("two");
        Assert.NotEqual(central, two);
        Assert.False(layout.MoveBeside("two", two, DockSide.Top).Ok);

        // Refused: nothing changed.
        Assert.Equal(two, layout.StackOf("two"));

        // Back: its stack goes.
        Assert.True(layout.MoveToTab("two", central).Ok);
        Assert.Null(layout.FindNode(two));
        Holds(layout);
    }

    [Fact]
    public void FloatingSurfacesAreWholeTreesAndGoWhenEmptied()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        Assert.True(layout.InsertTab("scene", central).Ok);
        Assert.True(layout.Float(
            "profiler",
            new Rectangle(100.0f, 80.0f, 400.0f, 300.0f),
            out DockSurfaceId floating).Ok);
        Assert.Equal(2, layout.Surfaces.Count);
        DockNodeId stack = layout.StackOf("profiler");
        Assert.Equal(floating, layout.SurfaceOf(stack));
        Assert.True(Near(layout.FindSurface(floating)!.Bounds.Width, 400.0f));

        // Docked into: a tab, and a stack beside.
        Assert.True(layout.InsertTab("memory", stack).Ok);
        Assert.True(layout.InsertBeside("counters", stack, DockSide.Bottom).Ok);
        Assert.Equal(floating, layout.SurfaceOf(layout.StackOf("counters")));

        // Everything moved out: the surface goes.
        Assert.True(layout.MoveToTab("profiler", central).Ok);
        Assert.True(layout.MoveToTab("memory", central).Ok);
        Assert.True(layout.MoveToEdge("counters", layout.MainSurface, DockSide.End).Ok);
        Assert.Null(layout.FindSurface(floating));
        Assert.Single(layout.Surfaces);
        Holds(layout);
    }

    [Fact]
    public void AFloatingSurfaceDocksWholeItsPanelsAsTabsItsTreeBesideAStackOrAlongAnEdge()
    {
        {
            DockLayout layout = new DockLayout();
            DockSurfaceId floating = MakeFloat(layout);
            DockNodeId central = layout.CentralStack;
            Assert.True(layout.DockSurfaceInto(floating, central).Ok);
            DockNode stack = layout.FindNode(central)!;
            Assert.Equal(4, stack.Panels.Count);
            Assert.Equal("profiler", stack.Panels[1]);
            Assert.Equal("memory", stack.Panels[2]);
            Assert.Equal("counters", stack.Panels[3]);

            // The float's first stack's active.
            Assert.Equal("profiler", stack.Panels[(int)stack.Active]);
            Assert.Null(layout.FindSurface(floating));
            Holds(layout);
        }

        {
            DockLayout layout = new DockLayout();
            DockSurfaceId floating = MakeFloat(layout);
            DockNodeId central = layout.CentralStack;
            Assert.True(layout.DockSurfaceBeside(floating, central, DockSide.Bottom, 0.4f).Ok);
            Assert.Null(layout.FindSurface(floating));
            DockNode root = Root(layout, layout.MainSurface);
            Assert.Equal(DockAxis.Vertical, root.Axis);
            Assert.Equal(2, root.Children.Count);
            Assert.Equal(central, root.Children[0]);
            Assert.True(Near(root.Weights[1], 0.4f));

            // The float's own split, kept.
            DockNode moved = layout.FindNode(root.Children[1])!;
            Assert.Equal(DockAxis.Horizontal, moved.Axis);
            Assert.Equal(2, moved.Children.Count);
            Assert.Equal(layout.MainSurface, layout.SurfaceOf(layout.StackOf("counters")));
            Holds(layout);
        }

        {
            DockLayout layout = new DockLayout();
            DockSurfaceId floating = MakeFloat(layout);
            Assert.True(layout.InsertBeside("hierarchy", layout.CentralStack, DockSide.Start).Ok);
            Assert.True(layout.DockSurfaceAtEdge(
                floating, layout.MainSurface, DockSide.End, 0.3f).Ok);
            DockNode root = Root(layout, layout.MainSurface);
            Assert.Equal(DockAxis.Horizontal, root.Axis);

            // Same axis as the float's split: merged into one row, hierarchy | scene | profiler |
            // memory.
            Assert.Equal(4, root.Children.Count);
            Assert.Equal("profiler", layout.FindNode(root.Children[2])!.Panels[0]);
            Holds(layout);
        }

        {
            // Refusals change nothing.
            DockLayout layout = new DockLayout();
            DockSurfaceId floating = MakeFloat(layout);
            DockNodeId inside = layout.StackOf("memory");

            // Into itself.
            Assert.False(layout.DockSurfaceInto(floating, inside).Ok);

            // Not floating.
            Assert.False(layout.DockSurfaceBeside(
                layout.MainSurface, layout.CentralStack, DockSide.End).Ok);
            Assert.False(layout.DockSurfaceAtEdge(floating, floating, DockSide.End).Ok);
            Assert.True(layout.SetStackFlags(
                layout.CentralStack,
                Docking.DockStackCentral | Docking.DockStackNoTabs).Ok);

            // It holds one panel.
            Assert.False(layout.DockSurfaceInto(floating, layout.CentralStack).Ok);
            Assert.True(layout.SetStackFlags(inside, Docking.DockStackLocked).Ok);
            Assert.True(layout.SetStackFlags(
                layout.CentralStack, Docking.DockStackCentral).Ok);

            // A locked stack's panels stay.
            Assert.False(layout.DockSurfaceInto(floating, layout.CentralStack).Ok);

            // Whole, its stacks kept.
            Assert.True(layout.DockSurfaceBeside(
                floating, layout.CentralStack, DockSide.End).Ok);
            Holds(layout);
        }
    }

    [Fact]
    public void AStackMovesWholeIntoAnotherAsItsTabsBesideOneAlongAnEdgeFloated()
    {
        {
            DockLayout layout = new DockLayout();
            MakeStacks(layout);
            DockNodeId bottom = layout.StackOf("console");
            DockNodeId hierarchy = layout.StackOf("hierarchy");
            Assert.True(layout.MoveStackInto(bottom, hierarchy, 0).Ok);
            DockNode into = layout.FindNode(hierarchy)!;
            Assert.Equal(3, into.Panels.Count);
            Assert.Equal("console", into.Panels[0]);
            Assert.Equal("log", into.Panels[1]);
            Assert.Equal("hierarchy", into.Panels[2]);

            // Its active panel, active there.
            Assert.Equal("console", into.Panels[(int)into.Active]);

            // Emptied, gone.
            Assert.Null(layout.FindNode(bottom));
            Holds(layout);
        }

        {
            DockLayout layout = new DockLayout();
            MakeStacks(layout);
            DockNodeId bottom = layout.StackOf("console");
            DockNodeId hierarchy = layout.StackOf("hierarchy");
            Assert.True(layout.MoveStackBeside(bottom, hierarchy, DockSide.Bottom, 0.4f).Ok);

            // The same stack, moved: its id kept.
            Assert.Equal(bottom, layout.StackOf("log"));
            DockNode split = layout.FindNode(layout.FindNode(bottom)!.Parent)!;
            Assert.Equal(DockAxis.Vertical, split.Axis);
            Assert.Equal(hierarchy, split.Children[0]);
            Assert.Equal(bottom, split.Children[1]);
            Assert.True(Near(split.Weights[1], 0.4f));

            // The scene, alone where the two were stacked, no longer in a vertical split.
            Assert.Equal(
                DockAxis.Horizontal,
                layout.FindNode(layout.FindNode(layout.CentralStack)!.Parent)!.Axis);
            Holds(layout);
        }

        {
            DockLayout layout = new DockLayout();
            MakeStacks(layout);
            DockNodeId hierarchy = layout.StackOf("hierarchy");
            Assert.True(layout.MoveStackToEdge(
                hierarchy, layout.MainSurface, DockSide.End, 0.2f).Ok);
            DockNode root = Root(layout, layout.MainSurface);
            Assert.Equal(DockAxis.Horizontal, root.Axis);
            Assert.Equal(hierarchy, root.Children[^1]);
            Assert.True(Near(root.Weights[^1], 0.2f));
            Holds(layout);
        }

        {
            DockLayout layout = new DockLayout();
            MakeStacks(layout);
            DockNodeId bottom = layout.StackOf("console");
            Assert.True(layout.FloatStack(
                bottom,
                new Rectangle(100.0f, 80.0f, 300.0f, 200.0f),
                out DockSurfaceId floating).Ok);
            DockSurface? made = layout.FindSurface(floating);
            Assert.NotNull(made);
            Assert.Equal(DockSurfaceKind.Floating, made.Kind);
            Assert.Equal(bottom, made.Root);
            Assert.True(Near(made.Bounds.Width, 300.0f));
            Assert.Equal(2, layout.FindNode(bottom)!.Panels.Count);
            Holds(layout);

            // Alone in its float: it floats already; docked back beside the scene, the float goes.
            Assert.False(layout.FloatStack(
                bottom, new Rectangle(0.0f, 0.0f, 300.0f, 200.0f)).Ok);
            Assert.True(layout.MoveStackBeside(bottom, layout.CentralStack, DockSide.Top).Ok);
            Assert.Null(layout.FindSurface(floating));
            Holds(layout);
        }

        {
            // The central stack's panels go; it stays, empty, where it was.
            DockLayout layout = new DockLayout();
            MakeStacks(layout);
            Assert.True(layout.InsertTab("game", layout.CentralStack).Ok);
            DockNodeId central = layout.CentralStack;
            Assert.True(layout.FloatStack(
                central,
                new Rectangle(0.0f, 0.0f, 300.0f, 200.0f),
                out DockSurfaceId floating).Ok);
            Assert.Equal(central, layout.CentralStack);
            Assert.Empty(layout.FindNode(central)!.Panels);
            Assert.Equal(floating, layout.SurfaceOf(layout.StackOf("game")));
            Assert.Equal(2, layout.FindNode(layout.StackOf("scene"))!.Panels.Count);
            Holds(layout);

            // Empty now.
            Assert.False(layout.MoveStackInto(central, layout.StackOf("hierarchy")).Ok);
        }

        {
            // Refusals change nothing.
            DockLayout layout = new DockLayout();
            MakeStacks(layout);
            DockNodeId bottom = layout.StackOf("console");
            DockNodeId hierarchy = layout.StackOf("hierarchy");
            Assert.False(layout.MoveStackInto(bottom, bottom).Ok);
            Assert.False(layout.MoveStackBeside(bottom, bottom, DockSide.End).Ok);
            Assert.True(layout.SetStackFlags(hierarchy, Docking.DockStackNoTabs).Ok);

            // It holds one panel.
            Assert.False(layout.MoveStackInto(bottom, hierarchy).Ok);
            Assert.True(layout.SetStackFlags(hierarchy, Docking.DockStackNoSplit).Ok);
            Assert.False(layout.MoveStackBeside(bottom, hierarchy, DockSide.Top).Ok);
            Assert.True(layout.SetStackFlags(bottom, Docking.DockStackLocked).Ok);
            Assert.False(layout.FloatStack(
                bottom, new Rectangle(0.0f, 0.0f, 300.0f, 200.0f)).Ok);
            Assert.Equal(bottom, layout.StackOf("log"));
            Assert.Single(layout.Surfaces);
            Holds(layout);
        }
    }

    [Fact]
    public void AClosedPanelIsShownWhereItWasOrNearItsNeighboursOrInTheCentre()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        Assert.True(layout.InsertTab("scene", central).Ok);
        Assert.True(layout.InsertBeside("outline", central, DockSide.Start).Ok);
        DockNodeId left = layout.StackOf("outline");
        Assert.True(layout.InsertTab("assets", left).Ok);
        Assert.True(layout.InsertTab("history", left).Ok);

        // Among its stack's tabs again, at its place.
        Assert.True(layout.Close("assets").Ok);
        Assert.NotNull(layout.FindHidden("assets"));
        Assert.Equal(Docking.NoDock, layout.StackOf("assets"));
        Assert.True(layout.Show("assets").Ok);
        Assert.Equal(left, layout.StackOf("assets"));
        Assert.Equal("assets", layout.FindNode(left)!.Panels[1]);
        Assert.Null(layout.FindHidden("assets"));

        // Its stack gone: beside a panel that was about it.
        Assert.True(layout.Close("outline").Ok);
        Assert.True(layout.Close("assets").Ok);

        // The stack goes.
        Assert.True(layout.Close("history").Ok);
        Assert.Null(layout.FindNode(left));

        // Closed alone, its neighbours were those beside its stack (the scene): beside them again.
        Assert.True(layout.Show("history").Ok);
        DockNodeId history = layout.StackOf("history");
        Assert.NotEqual(central, history);
        Assert.Equal(
            layout.FindNode(central)!.Parent, layout.FindNode(history)!.Parent);

        // Its stack's tabs gone too, outline goes beside one of them (history) docked again.
        Assert.True(layout.Show("outline").Ok);
        Assert.NotEqual(history, layout.StackOf("outline"));
        Assert.Equal(
            layout.FindNode(history)!.Parent,
            layout.FindNode(layout.StackOf("outline"))!.Parent);

        // None of its neighbours docked: the central stack.
        Assert.True(layout.Close("history").Ok);
        Assert.True(layout.Close("outline").Ok);
        Assert.True(layout.Close("scene").Ok);
        Assert.True(layout.Show("history").Ok);
        Assert.Equal(central, layout.StackOf("history"));
        Assert.Equal("it is docked", layout.Show("history").Refused);
        Holds(layout);
    }

    [Fact]
    public void FlagsRefuseAndARefusalChangesNothing()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        Assert.True(layout.InsertTab("game", central).Ok);
        Assert.True(layout.SetStackFlags(
            central,
            Docking.DockStackCentral | Docking.DockStackLocked
                | Docking.DockStackNoSplit).Ok);
        Assert.False(layout.InsertTab("x", central).Ok);
        Assert.False(layout.InsertBeside("x", central, DockSide.End).Ok);
        Assert.False(layout.Close("game").Ok);

        // Its stack is locked: it stays.
        Assert.False(layout.MoveToTab("game", central, 0).Ok);

        // The central stack stays the central one.
        Assert.False(layout.SetStackFlags(central, 0).Ok);
        Assert.False(layout.InsertTab(string.Empty, central).Ok);

        // The surface's edge is not beside it.
        Assert.True(layout.InsertAtEdge("x", layout.MainSurface, DockSide.Top).Ok);

        // Docked already.
        Assert.False(layout.InsertTab("x", layout.StackOf("x")).Ok);
        Holds(layout);
    }

    [Fact]
    public void AMaximizedStackDroppedWhenItGoes()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        Assert.True(layout.InsertBeside("side", central, DockSide.End).Ok);
        DockNodeId side = layout.StackOf("side");
        Assert.True(layout.Maximize(side).Ok);
        Assert.Equal(side, layout.FindSurface(layout.MainSurface)!.Maximized);
        Assert.True(layout.Close("side").Ok);
        Assert.Equal(Docking.NoDock, layout.FindSurface(layout.MainSurface)!.Maximized);
    }

    [Fact]
    public void ALongRunOfRandomOperationsTheLayoutHoldingTogetherAfterEach()
    {
        // A small generator of its own: the same runs every time.
        uint[] seeds = [12345, 1, 777, 2026, 31337];
        foreach (uint seed in seeds)
        {
            uint state = seed;
            string[] names = ["p0", "p1", "p2", "p3", "p4", "p5", "p6", "p7", "p8", "p9"];
            DockSide[] sides = [DockSide.Start, DockSide.End, DockSide.Top, DockSide.Bottom];
            DockLayout layout = new DockLayout();
            int done = 0;
            for (int step = 0; step < 4000; step++)
            {
                string panel = names[Next(ref state, 10)];

                // A stack to act on: one that is there, or the central one.
                DockNodeId stack = layout.CentralStack;
                IReadOnlyList<DockNode> nodes = layout.Nodes;
                DockNode pick = nodes[(int)Next(ref state, (uint)nodes.Count)];
                if (pick.IsStack)
                {
                    stack = pick.Id;
                }

                DockSurfaceId surface =
                    layout.Surfaces[(int)Next(ref state, (uint)layout.Surfaces.Count)].Id;
                DockSide side = sides[Next(ref state, 4)];
                float share = 0.1f + (0.1f * Next(ref state, 8));

                // A floating surface to dock whole, when there is one.
                DockSurfaceId floating = Docking.NoDock;
                foreach (DockSurface each in layout.Surfaces)
                {
                    if (each.Kind == DockSurfaceKind.Floating)
                    {
                        floating = each.Id;
                    }
                }

                DockOutcome outcome = Next(ref state, 17) switch
                {
                    0 => layout.InsertTab(panel, stack, (int)Next(ref state, 4) - 1),
                    1 => layout.InsertBeside(panel, stack, side, share),
                    2 => layout.InsertAtEdge(panel, surface, side, share),
                    3 => layout.MoveToTab(panel, stack, (int)Next(ref state, 4) - 1),
                    4 => layout.MoveBeside(panel, stack, side, share),
                    5 => layout.MoveToEdge(panel, surface, side, share),
                    6 => layout.Float(panel, new Rectangle(0.0f, 0.0f, 300.0f, 200.0f)),
                    7 => layout.Close(panel),
                    8 => layout.Show(panel),
                    9 => layout.DockSurfaceInto(floating, stack),
                    10 => layout.DockSurfaceBeside(floating, stack, side, share),
                    11 => layout.DockSurfaceAtEdge(floating, surface, side, share),
                    12 => layout.MoveStackInto(
                        stack, layout.StackOf(panel), (int)Next(ref state, 4) - 1),
                    13 => layout.MoveStackBeside(stack, layout.StackOf(panel), side, share),
                    14 => layout.MoveStackToEdge(stack, surface, side, share),
                    15 => layout.FloatStack(stack, new Rectangle(0.0f, 0.0f, 300.0f, 200.0f)),
                    _ => layout.Maximize(stack),
                };

                done += outcome.Ok ? 1 : 0;
                Assert.True(
                    layout.CheckInvariants(out string why),
                    string.Create(
                        CultureInfo.InvariantCulture, $"seed {seed}, step {step}: {why}"));
            }

            // Most did something.
            Assert.True(done > 1000);
        }
    }

    /// A closed panel forgotten is remembered no more: shown again it is new to the layout (its
    /// place gone), and forgetting what is not closed is refused, changing nothing.
    [Fact]
    public void AClosedPanelForgottenHasNoPlaceLeftAndForgettingOneNotClosedIsRefused()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        Assert.True(layout.InsertTab("scene", central).Ok);
        Assert.True(layout.InsertBeside("outline", central, DockSide.Start).Ok);

        // Docked, not closed.
        Assert.Equal("it is not closed", layout.Forget("outline").Refused);
        Assert.Equal("it is not closed", layout.Forget("never").Refused);
        Assert.True(layout.Close("outline").Ok);
        Assert.NotNull(layout.FindHidden("outline"));
        Assert.True(layout.Forget("outline").Ok);
        Assert.Null(layout.FindHidden("outline"));
        Assert.Empty(layout.Hidden);
        Assert.Equal("it was never closed", layout.Show("outline").Refused);

        // Once is all.
        Assert.False(layout.Forget("outline").Ok);

        // Docked again from new, it is at the place it is given, not where it was.
        Assert.True(layout.InsertTab("outline", central).Ok);
        Assert.Equal(central, layout.StackOf("outline"));
        Holds(layout);
    }

    /// A share asked for past the ends is kept to between a twentieth and nineteen twentieths:
    /// neither side of a split is left with nothing, nor a negative share.
    [Fact]
    public void AShareAskedPastTheEndsKeepsBothSidesOfTheSplit()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        Assert.True(layout.InsertTab("scene", central).Ok);
        Assert.True(layout.InsertBeside("hierarchy", central, DockSide.Start, 2.0f).Ok);
        DockNode root = Root(layout, layout.MainSurface);
        Assert.True(Near(root.Weights[0], 0.95f));
        Assert.True(Near(root.Weights[1], 0.05f));
        Assert.True(layout.InsertBeside("console", central, DockSide.Bottom, -1.0f).Ok);
        DockNode split = layout.FindNode(layout.FindNode(central)!.Parent)!;
        Assert.Equal(DockAxis.Vertical, split.Axis);
        Assert.True(Near(split.Weights[1], 0.05f));
        Holds(layout);
    }

    // A small generator of its own (a linear congruential one), the same runs every time.
    private static uint Next(ref uint state, uint below)
    {
        state = (state * 1664525) + 1013904223;
        return (state >> 8) % below;
    }

    private static bool Near(double a, double b, double epsilon = 1.2e-5) =>
        System.Math.Abs(a - b)
            < epsilon * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    private static void Holds(DockLayout layout) =>
        Assert.True(layout.CheckInvariants(out string why), why);

    private static DockNode Root(DockLayout layout, DockSurfaceId surface) =>
        layout.FindNode(layout.FindSurface(surface)!.Root)!;

    // A float of two stacks side by side: profiler | memory, counters (counters active).
    private static DockSurfaceId MakeFloat(DockLayout layout)
    {
        Assert.True(layout.InsertTab("scene", layout.CentralStack).Ok);
        Assert.True(layout.Float(
            "profiler",
            new Rectangle(100.0f, 80.0f, 400.0f, 300.0f),
            out DockSurfaceId floating).Ok);
        DockNodeId first = layout.StackOf("profiler");
        Assert.True(layout.InsertBeside("memory", first, DockSide.End).Ok);
        Assert.True(layout.InsertTab("counters", layout.StackOf("memory")).Ok);
        return floating;
    }

    // hierarchy | scene (central), with the console, log under the scene.
    private static void MakeStacks(DockLayout layout)
    {
        Assert.True(layout.InsertTab("scene", layout.CentralStack).Ok);
        Assert.True(layout.InsertBeside(
            "hierarchy", layout.CentralStack, DockSide.Start, 0.25f).Ok);
        Assert.True(layout.InsertBeside(
            "console", layout.CentralStack, DockSide.Bottom, 0.3f).Ok);
        Assert.True(layout.InsertTab("log", layout.StackOf("console")).Ok);
        Assert.True(layout.Activate("console").Ok);
    }
}
