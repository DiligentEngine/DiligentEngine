using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Inspector.Tests;

/// The queries: the tree in order with depths and labels, a node described, a selector query, a
/// property set through markup's path, what a screen reader is told.
public class QueriesTests
{
    [Fact]
    public void TheTreeComesInDocumentOrderWithDepthsLabelsAndWhatShows()
    {
        using Bed bed = new Bed();
        List<TreeEntry> tree = [];
        Queries.Tree(bed.Root, tree);

        // The root, the page, the button (and its parts), the label.
        Assert.True(tree.Count >= 4);
        Assert.Same(bed.Root, tree[0].Target);
        Assert.Equal(0u, tree[0].Depth);
        Assert.Same(bed.Page, tree[1].Target);
        Assert.Equal(1u, tree[1].Depth);
        Assert.Equal("Panel #page", tree[1].Label);
        Assert.Same(bed.Ok, tree[2].Target);
        Assert.Equal(2u, tree[2].Depth);
        Assert.Equal("Button #ok .primary", tree[2].Label);
        bool sawNote = false;
        foreach (TreeEntry e in tree)
        {
            if (ReferenceEquals(e.Target, bed.Note))
            {
                sawNote = true;
                Assert.False(e.Shown);
            }
        }

        Assert.True(sawNote);
    }

    [Fact]
    public void ANodeDescribedIdentityStatesForcedOnesMarkedBoxReflectedPropertiesCommandsAndListeners()
    {
        using Bed bed = new Bed();
        bed.Ok.ForcedStyleStates = Node.StateHover;
        bed.Ok.Padding = new Thickness(3.0f);
        _ = bed.Ok.OnCommand("demo.go", (ref CommandEvent command) => { });
        _ = bed.Ok.AddEventListener(EventType.MouseClick, e => { });
        NodeDescription d = new NodeDescription();
        Queries.Describe(bed.Ok, d);
        Assert.Equal("Button", d.Type);
        Assert.Equal("button", d.Tag);
        Assert.Equal("ok", d.Id);
        Assert.Equal("primary", Assert.Single(d.Classes));
        Assert.Equal("hover (forced)", Assert.Single(d.States));
        Assert.True(CoreMath.Abs(d.Padding.Left - 3.0f) < 1e-5f);
        Assert.True(d.Shown);
        Assert.Equal("demo.go", Assert.Single(d.Commands));
        Assert.Equal("click", Assert.Single(d.Listeners));
        bool sawText = false;
        foreach (ReflectedValue p in d.Properties)
        {
            // The property's own name, as the GUI's reflection gives it.
            if (p.Name == "Text")
            {
                sawText = true;
                Assert.Equal("OK", p.Value);
            }
        }

        Assert.True(sawText);
    }

    [Fact]
    public void ASelectorQueryFindsTheWidgetsItMatchesInOrder()
    {
        using Bed bed = new Bed();
        List<Node> buttons = [];
        Queries.Query(bed.Root, "#page > .primary", buttons);
        Assert.Same(bed.Ok, Assert.Single(buttons));
        List<Node> labels = [];
        Queries.Query(bed.Root, "label", labels);
        Assert.True(labels.Count >= 1);
        List<Node> none = [];
        Queries.Query(bed.Root, ".nothing", none);
        Assert.Empty(none);
    }

    [Fact]
    public void APropertySetAsMarkupSetsItTheWidgetsOwnAttributeElseInlineStyle()
    {
        using Bed bed = new Bed();
        Assert.True(Queries.SetProperty(bed.Ok, "text", "Go"));
        Assert.Equal("Go", bed.Ok.Text);
        Assert.True(Queries.SetProperty(bed.Ok, "opacity", "0.5"));
        bool inlineSet = false;
        foreach (InlineStyleDeclaration d in bed.Ok.InlineStyle)
        {
            inlineSet = inlineSet || ((d.Name == "opacity") && (d.Value == "0.5"));
        }

        Assert.True(inlineSet);
        Assert.False(Queries.SetProperty(bed.Ok, "no-such-property", "1"));

        // No widget.
        Assert.False(Queries.SetProperty(bed.Root, "opacity", "1"));
    }

    [Fact]
    public void WhatAScreenReaderIsToldOfANodeAndWhatInTheGUIItWouldTripOn()
    {
        using Bed bed = new Bed();
        AccessDescription ok = new AccessDescription();
        Queries.DescribeAccess(bed.Ok, ok);
        Assert.True(ok.Own);
        Assert.Equal("button", ok.Role);
        Assert.Equal("OK", ok.Name);
        Assert.Contains("activate", ok.Actions);
        AccessDescription page = new AccessDescription();
        Queries.DescribeAccess(bed.Page, page);

        // A panel has no role: what it holds is the window's.
        Assert.False(page.Own);
        Assert.NotEqual(0, page.ReadAs.Length);
        AccessDescription note = new AccessDescription();
        Queries.DescribeAccess(bed.Note, note);

        // Hidden.
        Assert.False(note.Own);

        List<AccessIssue> clean = [];
        Queries.AuditAccess(bed.Root, clean);
        Assert.Empty(clean);
        Button unnamed = new Button();
        bed.Page.AddChild(unnamed);
        bed.Ok.AccessLabelledBy = "nowhere";
        List<AccessIssue> issues = [];
        Queries.AuditAccess(bed.Root, issues);
        Assert.Equal(2, issues.Count);
        Assert.Same(bed.Ok, issues[0].Target);
        Assert.Equal("aria-labelledby names no widget: #nowhere", issues[0].Message);
        Assert.Same(unnamed, issues[1].Target);
        Assert.Equal("a focusable button with no name", issues[1].Message);
    }

    [Fact]
    public void AHiddenNodesDescendantsDoNotShowInTheTreeThoughTheyAreVisibleThemselves()
    {
        using Bed bed = new Bed();
        Panel held = new Panel();
        bed.Page.AddChild(held);
        Panel inner = new Panel();
        held.AddChild(inner);
        held.Displayed = false;
        List<TreeEntry> tree = [];
        Queries.Tree(bed.Root, tree);
        bool sawInner = false;
        foreach (TreeEntry e in tree)
        {
            if (ReferenceEquals(e.Target, inner))
            {
                sawInner = true;
                Assert.False(e.Shown);
                Assert.Equal(3u, e.Depth);

                // No id, no classes.
                Assert.Equal("Panel", e.Label);
            }

            if (ReferenceEquals(e.Target, bed.Page))
            {
                Assert.True(e.Shown);
            }
        }

        Assert.True(sawInner);
    }

    [Fact]
    public void ANodeThatIsNoWidgetIsDescribedByItsTypeAloneAndAWidgetsStatesAreItsOwnWhenNotForced()
    {
        using Bed bed = new Bed();
        Node plain = new Node();
        bed.Page.AddChild(plain);
        NodeDescription d = new NodeDescription();
        Queries.Describe(plain, d);
        Assert.Equal("Node", d.Type);
        Assert.Empty(d.Tag);
        Assert.Empty(d.Id);
        Assert.Empty(d.States);

        // Disabled and forced disabled: listed once, not marked forced.
        bed.Ok.Enabled = false;
        bed.Ok.ForcedStyleStates = Node.StateDisabled;
        NodeDescription ok = new NodeDescription();
        Queries.Describe(bed.Ok, ok);
        Assert.Equal("disabled", Assert.Single(ok.States));
        Assert.False(ok.Enabled);
    }

    [Fact]
    public void AReflectedPropertyCarriesItsCssNameAndAPropertySetByItsOwnNameGoesInlineByItsCssName()
    {
        using Bed bed = new Bed();
        NodeDescription d = new NodeDescription();
        Queries.Describe(bed.Ok, d);
        bool sawTabIndex = false;
        foreach (ReflectedValue p in d.Properties)
        {
            if (p.Name == "TabIndex")
            {
                sawTabIndex = true;
                Assert.Equal("tab-index", p.CssName);
                Assert.Equal("0", p.Value);
                Assert.False(p.ReadOnly);
            }
        }

        Assert.True(sawTabIndex);
        Assert.True(Queries.SetProperty(bed.Ok, "tabIndex", "2"));
        bool inlineSet = false;
        foreach (InlineStyleDeclaration decl in bed.Ok.InlineStyle)
        {
            inlineSet = inlineSet || ((decl.Name == "tab-index") && (decl.Value == "2"));
        }

        Assert.True(inlineSet);
    }

    [Fact]
    public void AnEmptySelectorMatchesNothing()
    {
        using Bed bed = new Bed();
        List<Node> found = [];
        Queries.Query(bed.Root, string.Empty, found);
        Assert.Empty(found);
    }

    [Fact]
    public void AnAriaRelationNamingSeveralIdsReportsEachMissingOne()
    {
        using Bed bed = new Bed();
        bed.Ok.AccessDescribedBy = "page  gone";
        List<AccessIssue> issues = [];
        Queries.AuditAccess(bed.Root, issues);
        AccessIssue issue = Assert.Single(issues);
        Assert.Same(bed.Ok, issue.Target);
        Assert.Equal("aria-describedby names no widget: #gone", issue.Message);
    }

    /// A root holding a panel (#page) with a button (#ok .primary) and a hidden label.
    private sealed class Bed : IDisposable
    {
        public Bed()
        {
            Root = new SceneRoot(new GUIContext())
            {
                Size = new Float2(300.0f, 200.0f),
            };

            Page.Id = "page";
            Root.AddChild(Page);
            Ok.Id = "ok";
            Ok.AddClass("primary");
            Ok.Text = "OK";
            Page.AddChild(Ok);
            Note.Visible = false;
            Page.AddChild(Note);
            Root.UpdateLayout();
        }

        public SceneRoot Root { get; }

        public Panel Page { get; } = new Panel();

        public Button Ok { get; } = new Button();

        public Label Note { get; } = new Label();

        public void Dispose() => Root.Context.Dispose();
    }
}
