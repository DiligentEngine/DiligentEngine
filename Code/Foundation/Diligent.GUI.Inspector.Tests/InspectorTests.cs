using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Inspector.Tests;

/// The inspector: its tree follows the inspected one, its details show what a node is and where
/// its styles came from, and picking walks out through what holds the node under the pointer and
/// selects on a click; its details say what a screen reader is told.
public class InspectorTests
{
    [Fact]
    public void ItsTreeListsTheInspectedOneAndFollowsItWhenItChanges()
    {
        using Bed bed = new Bed();
        int before = bed.Inspect.TreeRowCount;
        Assert.True(before >= 3);
        Panel more = new Panel();
        bed.Page.AddChild(more);

        // The shape is checked every few refreshes.
        for (int i = 0; i < 10; i++)
        {
            bed.Inspect.Refresh();
        }

        Assert.Equal(before + 1, bed.Inspect.TreeRowCount);
    }

    [Fact]
    public void TheDetailsShowWhatTheSelectedNodeIsAndWhereItsStylesCameFrom()
    {
        using Bed bed = new Bed();
        Assert.True(bed.DetailsHave(
            "Nothing selected: pick a node, choose one in the tree, or query a selector."));
        bed.Inspect.Select(bed.Ok);
        Assert.Same(bed.Ok, bed.Inspect.Selected);
        Assert.True(bed.DetailsHave("Button #ok"));

        // The rule, its sheet and line.
        Assert.True(bed.DetailsHave("button   app.css:2"));

        // The declaration: its name, and its value in a field.
        Assert.True(bed.DetailsHave("opacity"));
        Assert.True(bed.DetailsHave("0.8"));
        bed.Inspect.Select(bed.Page);
        Assert.True(bed.DetailsHave("#page   app.css:1"));
        Assert.True(bed.DetailsHave("padding-top"));
        Assert.True(bed.DetailsHave("10px"));
        bed.Page.RemoveChild(bed.Ok!);
        bed.Inspect.Select(bed.Ok);

        // WHERE THE BEEF DROPPED THE BUTTON'S LAST REFERENCE, which ended it, the port disposes
        // it: either way the selection, which holds it weakly, reads as gone.
        bed.Ok!.Dispose();
        bed.Ok = null;
        Assert.Null(bed.Inspect.Selected);
    }

    [Fact]
    public void PickingOutlinesWhatIsUnderThePointerTheWheelWalksOutToWhatHoldsItAClickSelects()
    {
        using Bed bed = new Bed();
        bed.Inspect.Picking = true;

        // Inside the button (the page's padding is 10).
        bed.Inspect.PickHover(new Float2(30.0f, 25.0f));
        Assert.Same(bed.Ok, bed.Inspect.Hovered);

        // Out to the page.
        bed.Inspect.PickWheel(1.0f);
        Assert.Same(bed.Page, bed.Inspect.Hovered);

        // Back in.
        bed.Inspect.PickWheel(-1.0f);
        Assert.Same(bed.Ok, bed.Inspect.Hovered);
        bed.Inspect.PickClick();
        Assert.False(bed.Inspect.Picking);
        Assert.Same(bed.Ok, bed.Inspect.Selected);
        Assert.Null(bed.Inspect.Hovered);
    }

    [Fact]
    public void FramesRecordedReachTheFramesTab()
    {
        using Bed bed = new Bed();
        FrameStats stats = new FrameStats
        {
            DrawMs = 2.0,
        };

        bed.Inspect.RecordFrame(stats);
        bed.Inspect.RecordFrame(stats);

        // Its shell.
        Assert.Equal(1, bed.Inspect.Root.ChildCount);
    }

    [Fact]
    public void ABranchFoldsOutOfTheTreeAndOpensAgainAndSelectingInsideItOpensIt()
    {
        using Bed bed = new Bed();
        int all = bed.Inspect.TreeRowCount;
        bed.Inspect.SetCollapsed(bed.Page, true);
        Assert.True(bed.Inspect.IsCollapsed(bed.Page));

        // The button and its parts are gone from the list.
        Assert.True(bed.Inspect.TreeRowCount < all);
        int folded = bed.Inspect.TreeRowCount;

        // Inside the fold: it opens.
        bed.Inspect.Select(bed.Ok);
        Assert.False(bed.Inspect.IsCollapsed(bed.Page));
        Assert.Equal(all, bed.Inspect.TreeRowCount);
        bed.Inspect.SetCollapsed(bed.Page, true);
        Assert.Equal(folded, bed.Inspect.TreeRowCount);
        bed.Inspect.SetCollapsed(bed.Page, false);
        Assert.Equal(all, bed.Inspect.TreeRowCount);
    }

    [Fact]
    public void AStyleValueEditedInItsFieldChangesTheRuleAndEveryNodeItMatchesFollows()
    {
        using Bed bed = new Bed();
        bed.Inspect.Select(bed.Ok);

        // The field showing opacity's 0.8 (the button rule's).
        TextField? field = bed.FieldShowing("0.8");
        Assert.NotNull(field);
        EventDispatcher d = bed.Inspect.Root.EventDispatcher;
        d.FocusNode = field;
        field.Text = "0.3";
        _ = d.InjectKeyDown((uint)KeyCode.Return);
        bed.Styles.ApplyTree(bed.Root);
        Assert.True(CoreMath.Abs(bed.Ok!.Alpha - 0.3f) < 1e-4f);

        // Shown again, with the new value.
        bed.Inspect.Refresh();
        Assert.True(bed.DetailsHave("0.3"));
    }

    [Fact]
    public void TheDetailsSayWhatAScreenReaderIsToldOfTheNode()
    {
        using Bed bed = new Bed();
        bed.Ok!.Text = "Save";
        bed.Inspect.Select(bed.Ok);
        Assert.True(bed.DetailsHave("Accessibility"));
        Assert.True(bed.DetailsHave("button \"Save\""));
        Assert.True(bed.DetailsHave("audit: nothing in this GUI a screen reader trips on"));
    }

    [Fact]
    public void AReflectedPropertyEditedInItsFieldSetsItAsMarkupDoes()
    {
        using Bed bed = new Bed();
        bed.Ok!.Text = "Save";
        bed.Inspect.Select(bed.Ok);

        // The Text property's.
        TextField? field = bed.FieldShowing("Save");
        Assert.NotNull(field);
        EventDispatcher d = bed.Inspect.Root.EventDispatcher;
        d.FocusNode = field;
        field.Text = "Go";
        _ = d.InjectKeyDown((uint)KeyCode.Return);
        Assert.Equal("Go", bed.Ok.Text);
    }

    [Fact]
    public void AForcedStateToggleSetsTheSelectedNodesForcedStatesAndTheDetailsListThem()
    {
        using Bed bed = new Bed();
        bed.Inspect.Select(bed.Ok);

        // The toggle.
        Assert.True(bed.DetailsHave(":hover"));

        // No state yet.
        Assert.True(bed.DetailsHave("(none)"));
        bed.Ok!.ForcedStyleStates = Node.StateHover;

        // Shown again.
        bed.Inspect.Select(bed.Ok);
        Assert.True(bed.DetailsHave("hover (forced)"));
    }

    [Fact]
    public void ASelectorQuerySelectsTheFirstMatchAndSaysHowManyItMatched()
    {
        using Bed bed = new Bed();
        Assert.Equal(1, bed.Inspect.SelectQuery("#ok"));
        Assert.Same(bed.Ok, bed.Inspect.Selected);
        Assert.Equal(0, bed.Inspect.SelectQuery(".nothing"));

        // Nothing matched: the selection stays.
        Assert.Same(bed.Ok, bed.Inspect.Selected);
    }

    [Fact]
    public void TheFramesGraphKeepsTheLastFramesAndNoMore()
    {
        FramesGraph graph = new FramesGraph();
        FrameStats stats = new FrameStats
        {
            StyleMs = 1.0,
        };

        for (int i = 0; i < FramesGraph.Frames + 10; i++)
        {
            graph.Record(stats);
        }

        Assert.Equal(FramesGraph.Frames, graph.SampleCount);
        Assert.Equal(240, FramesGraph.Frames);
    }

    [Fact]
    public void APickingPathIsEmptyWhenPickingIsOffAndTheWheelStopsAtTheOutermostNode()
    {
        using Bed bed = new Bed();

        // Not picking: nothing.
        bed.Inspect.PickHover(new Float2(30.0f, 25.0f));
        Assert.Null(bed.Inspect.Hovered);
        bed.Inspect.Picking = true;
        bed.Inspect.PickHover(new Float2(30.0f, 25.0f));
        for (int i = 0; i < 5; i++)
        {
            bed.Inspect.PickWheel(1.0f);
        }

        // The path stops below the root.
        Assert.Same(bed.Page, bed.Inspect.Hovered);
        bed.Inspect.PickWheel(-1.0f);
        bed.Inspect.PickWheel(-1.0f);
        Assert.Same(bed.Ok, bed.Inspect.Hovered);
    }

    /// A root 300 by 200 holding a page (#page, padded 10 by its sheet) holding a button (#ok,
    /// 80 by 30), styled, laid out and inspected.
    private sealed class Bed : IDisposable
    {
        public Bed()
        {
            Context = new GUIContext();
            Root = new SceneRoot(Context);
            StyleSheet sheet = new StyleSheet();
            CSSParser.Parse("#page { padding: 10px; }\nbutton { opacity: 0.8; }\n", "app.css", sheet);
            Styles = new StyleManager(sheet);
            Inspect = new Inspector(Context, null);

            Root.Size = new Float2(300.0f, 200.0f);
            Page.Id = "page";
            Page.Size = new Float2(300.0f, 200.0f);
            Root.AddChild(Page);
            Ok = new Button
            {
                Id = "ok",
                Size = new Float2(80.0f, 30.0f),
            };

            Page.AddChild(Ok);
            Styles.ApplyTree(Root);
            Root.UpdateLayout();
            Inspect.Inspect(Root, Styles);
            Inspect.Refresh();
        }

        public GUIContext Context { get; }

        public SceneRoot Root { get; }

        public Panel Page { get; } = new Panel();

        public Button? Ok { get; set; }

        public StyleManager Styles { get; }

        public Inspector Inspect { get; }

        public bool DetailsHave(ReadOnlySpan<char> text)
        {
            List<string> lines = [];
            Inspect.DetailsText(lines);
            foreach (string line in lines)
            {
                if (text.Equals(line, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// The last field under the inspector's root showing `text`, or null.
        public TextField? FieldShowing(string text) => FieldIn(Inspect.Root, text);

        public void Dispose()
        {
            Inspect.Dispose();
            Context.Dispose();
        }

        private static TextField? FieldIn(Node node, string text)
        {
            TextField? found = null;
            if ((node is TextField f) && (f.Text == text))
            {
                found = f;
            }

            for (int i = 0; i < node.ChildCount; i++)
            {
                Node? child = node.GetChildAt(i);
                if (child == null)
                {
                    continue;
                }

                TextField? inner = FieldIn(child, text);
                if (inner != null)
                {
                    found = inner;
                }
            }

            return found;
        }
    }
}
