using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// The node tree: ownership, reparenting, z-order, geometry, world-space conversion, hit testing,
/// visibility, invalidation, and event listeners. Derived from eepp Scene::Node behavior.
///
/// ALL EIGHTEEN CASES OF THE BEEF SUITE. The eighteenth dropped a parent's last reference while a
/// child was held elsewhere; the port's disposal cascades, so the case says both halves of that
/// sentence: a child taken out first outlives its parent, and one the parent still holds goes
/// with it.
public class NodeTests
{
    [Fact]
    public void AddChildSetsParentAndCount()
    {
        Node root = new Node();
        Node child = new Node();
        root.AddChild(child);

        Assert.Equal(1, root.ChildCount);
        Assert.Same(child, root.GetChildAt(0));
        Assert.Same(root, child.Parent);
        Assert.True(root.HasChild(child));
    }

    [Fact]
    public void ReparentingRemovesFromOldParent()
    {
        Node a = new Node();
        Node b = new Node();
        Node child = new Node();
        a.AddChild(child);
        b.AddChild(child);

        Assert.Equal(0, a.ChildCount);
        Assert.Equal(1, b.ChildCount);
        Assert.Same(b, child.Parent);
    }

    [Fact]
    public void RemoveChildClearsParent()
    {
        Node root = new Node();
        Node child = new Node();
        root.AddChild(child);
        root.RemoveChild(child);

        Assert.Equal(0, root.ChildCount);
        Assert.Null(child.Parent);
    }

    [Fact]
    public void ChildKeptAliveByTreeAfterExternalRefDrops()
    {
        Node root = new Node();
        Node raw;
        {
            Node child = new Node();
            raw = child;
            root.AddChild(child);

            // The maker's local goes out of scope here; the tree still holds it.
        }

        Assert.Equal(1, root.ChildCount);
        Assert.Same(raw, root.GetChildAt(0));
        Assert.Same(root, raw.Parent);
    }

    [Fact]
    public void ZOrderAndSiblings()
    {
        Node root = new Node();
        Node a = NodeFixtures.Box(root);
        Node b = NodeFixtures.Box(root);
        Node c = NodeFixtures.Box(root);

        Assert.Same(a, root.FirstChild);
        Assert.Same(c, root.LastChild);
        Assert.Same(b, a.NextSibling);
        Assert.Same(a, b.PrevSibling);

        // Move a to the end (topmost).
        a.ToFront();
        Assert.Same(a, root.LastChild);
        a.ToBack();
        Assert.Same(a, root.FirstChild);
    }

    [Fact]
    public void SizeAndLocalBounds()
    {
        Node node = new Node
        {
            Size = new Float2(120.0f, 40.0f),
        };

        Assert.Equal(new Float2(120.0f, 40.0f), node.Size);
        Rect b = node.LocalBounds;
        Assert.Equal(new Rect(0.0f, 0.0f, 120.0f, 40.0f), b);
    }

    [Fact]
    public void WorldPositionAccumulatesParentChain()
    {
        Node root = new Node();
        Node child = NodeFixtures.Box(root);
        root.Position = new Float2(100.0f, 0.0f);
        child.Position = new Float2(10.0f, 5.0f);

        Float2 screen = child.ScreenPosition;
        Assert.True(NodeFixtures.Near(screen.X, 110.0f));
        Assert.True(NodeFixtures.Near(screen.Y, 5.0f));
    }

    [Fact]
    public void HitTestReturnsTopmostChild()
    {
        Node root = new Node
        {
            Size = new Float2(200.0f, 200.0f),
        };

        Node a = NodeFixtures.Box(root);

        // b is topmost in the overlap.
        Node b = NodeFixtures.Box(root);
        a.Size = new Float2(100.0f, 100.0f);
        b.Size = new Float2(100.0f, 100.0f);

        Assert.Same(b, root.OverFind(new Float2(50.0f, 50.0f)));

        // Only root there, then outside all.
        Assert.Same(root, root.OverFind(new Float2(150.0f, 150.0f)));
        Assert.Null(root.OverFind(new Float2(300.0f, 300.0f)));
    }

    [Fact]
    public void HiddenNodeIsNotHitAndHidesSubtree()
    {
        Node root = new Node
        {
            Size = new Float2(100.0f, 100.0f),
            Visible = false,
        };

        Assert.False(root.Visible);
        Assert.Null(root.OverFind(new Float2(50.0f, 50.0f)));
    }

    [Fact]
    public void TreeVisibilityFollowsParents()
    {
        Node root = new Node();
        Node child = NodeFixtures.Box(root);
        Assert.True(child.IsTreeVisible);
        root.Visible = false;
        Assert.False(child.IsTreeVisible);

        // Its own flag is still true.
        Assert.True(child.Visible);
    }

    [Fact]
    public void InvalidationBubblesToAncestors()
    {
        Node root = new Node();
        Node child = NodeFixtures.Box(root);
        root.ClearNeedsRedraw();
        child.ClearNeedsRedraw();

        child.Size = new Float2(10.0f, 10.0f);
        Assert.True(child.NeedsRedraw);

        // Bubbled up.
        Assert.True(root.NeedsRedraw);
    }

    [Fact]
    public void EventListenerFiresOnSizeChange()
    {
        Node node = new Node();
        int fired = 0;
        EventType seen = EventType.Close;
        uint id = node.AddEventListener(EventType.SizeChanged, e =>
        {
            fired++;
            seen = e.Type;
        });

        node.Size = new Float2(10.0f, 10.0f);
        Assert.Equal(1, fired);
        Assert.Equal(EventType.SizeChanged, seen);

        _ = node.RemoveEventListener(id);
        node.Size = new Float2(20.0f, 20.0f);

        // No longer listening.
        Assert.Equal(1, fired);
    }

    [Fact]
    public void AListenerRemovesItselfOrAddsAnotherWhileListenersRun()
    {
        Node node = new Node();
        int first = 0;
        int second = 0;
        int added = 0;
        uint firstId = 0;
        firstId = node.AddEventListener(EventType.SizeChanged, e =>
        {
            first++;

            // Its own: from inside it.
            Assert.True(node.RemoveEventListener(firstId));
            _ = node.AddEventListener(EventType.SizeChanged, inner => added++);
        });

        _ = node.AddEventListener(EventType.SizeChanged, e => second++);
        node.Size = new Float2(10.0f, 10.0f);
        Assert.Equal(1, first);

        // The one after it still ran; the one added waits for the next event.
        Assert.Equal(1, second);
        Assert.Equal(0, added);
        node.Size = new Float2(20.0f, 20.0f);

        // Gone.
        Assert.Equal(1, first);
        Assert.Equal(2, second);
        Assert.Equal(1, added);
        Assert.False(node.RemoveEventListener(firstId));
    }

    [Fact]
    public void ACommandHandlerRemovesItselfWhileItRuns()
    {
        Node node = new Node();
        int ran = 0;
        uint token = 0;
        token = node.OnCommand("go", (ref CommandEvent command) =>
        {
            ran++;
            Assert.True(node.RemoveCommandHandler(token));
        });

        Assert.True(node.HandlesCommand("go"));
        CommandEvent run = new CommandEvent
        {
            Id = "go",
        };

        Assert.True(node.RunCommandHandlers(ref run));
        Assert.Equal(1, ran);
        Assert.False(node.HandlesCommand("go"));
        Assert.False(node.RunCommandHandlers(ref run));
    }

    [Fact]
    public void SettingSameSizeDoesNotNotify()
    {
        Node node = new Node
        {
            Size = new Float2(10.0f, 10.0f),
        };

        int fired = 0;
        _ = node.AddEventListener(EventType.SizeChanged, e => fired++);

        // Unchanged.
        node.Size = new Float2(10.0f, 10.0f);
        Assert.Equal(0, fired);
    }

    [Fact]
    public void AChildsIndexFollowsAddsMovesRemovesAndAMoveToAnotherParent()
    {
        Node root = new Node();
        List<Node> kids = [];
        for (int i = 0; i < 5; i++)
        {
            kids.Add(NodeFixtures.Box(root));
        }

        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(i, root.GetChildIndex(kids[i]));
        }

        root.SetChildIndex(kids[4], 1);
        Assert.Equal(1, root.GetChildIndex(kids[4]));
        Assert.Equal(2, root.GetChildIndex(kids[1]));
        root.RemoveChild(kids[0]);
        Assert.Equal(Node.InvalidIndex, root.GetChildIndex(kids[0]));
        Assert.Equal(0, root.GetChildIndex(kids[4]));
        Assert.Same(kids[4], kids[1].PrevSibling);

        Node other = new Node();
        _ = NodeFixtures.Box(other);
        other.AddChild(kids[3]);
        Assert.Equal(1, other.GetChildIndex(kids[3]));
        Assert.Equal(Node.InvalidIndex, root.GetChildIndex(kids[3]));
        Assert.Equal(2, root.GetChildIndex(kids[2]));
        Assert.Equal(Node.InvalidIndex, root.GetChildIndex(null));
    }

    /// A node added under itself or one below it is refused, so the tree never loops.
    [Fact]
    public void ANodeAddedUnderItselfOrOneBelowItIsRefused()
    {
        Node top = new Node();
        Node middle = new Node();
        Node leaf = new Node();
        top.AddChild(middle);
        middle.AddChild(leaf);

        // The root under its own grandchild, a parent under its child, and itself.
        leaf.AddChild(top);
        leaf.AddChild(middle);
        middle.AddChild(middle);

        Assert.Null(top.Parent);
        Assert.Same(top, middle.Parent);
        Assert.Same(middle, leaf.Parent);
        Assert.Equal(0, leaf.ChildCount);
        Assert.Equal(1, middle.ChildCount);
        Assert.True(top.IsAncestorOrSelf(leaf));
        Assert.True(leaf.IsAncestorOrSelf(leaf));
        Assert.False(leaf.IsAncestorOrSelf(top));
    }
    [Fact]
    public void AChildRemovedFirstOutlivesItsParentOneStillHeldByItGoesWithIt()
    {
        // WHAT THE BEEF DROPPED WAS THE PARENT'S LAST REFERENCE, whose destructor nulled its
        // children's parents and released them; a child the caller held lived on, pointing at
        // nothing. The port's verb is Dispose and it CASCADES, as a C# container disposes what it
        // owns, so the caller says which of the two it means: a child taken out first is its own
        // and outlives its parent, and one the parent still holds goes with it. Both halves are
        // here, because together they are the Beef's sentence.
        Node child = new Node();
        {
            Node parent = new Node();
            parent.AddChild(child);
            parent.RemoveChild(child);
            parent.Dispose();
        }

        Assert.Null(child.Parent);
        Assert.False(child.IsDisposed);

        // It was reaching the freed parent to leave it, in the Beef; here it simply has none.
        Node other = new Node();
        other.AddChild(child);
        Assert.Same(other, child.Parent);

        // Still held by its parent when that goes: it goes too.
        Node kept = new Node();
        Node outer = new Node();
        outer.AddChild(kept);
        outer.Dispose();
        Assert.True(kept.IsDisposed);
        Assert.Null(kept.Parent);
    }
}
