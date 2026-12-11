using System;
using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// A root that counts its updates.
internal sealed class CountingScene : SceneRoot
{
    public CountingScene(GUIContext gui)
        : base(gui)
    {
    }

    public int Ticks { get; set; }

    public override void OnUpdate(TimeSpan elapsed) => Ticks++;
}

/// SceneRoot as the coordinator: root lookup, deferred Close through the MutationQueue, and the
/// update loop draining tree edits.
///
/// ALL EIGHT CASES OF THE BEEF SUITE.
public class SceneRootTests
{
    [Fact]
    public void NodesFindTheCoordinatorByWalkingToTheRoot()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Node mid = new Node();
        Node leaf = new Node();
        root.AddChild(mid);
        mid.AddChild(leaf);

        Assert.Same(root, leaf.RootNode);
        Assert.Same(root.ActionManager, leaf.ActionManager);
        Assert.Same(root.MutationQueue, leaf.MutationQueue);
    }

    [Fact]
    public void CloseDefersRemovalUntilUpdateDrainsTheQueue()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Node child = new Node();
        root.AddChild(child);

        child.Close();

        // Not yet: deferred.
        Assert.Equal(1, root.ChildCount);
        Assert.False(root.MutationQueue!.IsEmpty);

        root.Context.Update(SceneFixtures.Frame);

        // Drained.
        Assert.Equal(0, root.ChildCount);
        Assert.True(root.MutationQueue!.IsEmpty);
    }

    [Fact]
    public void CloseWithoutACoordinatorRemovesImmediately()
    {
        // A plain Node, not a SceneRoot.
        Node parent = new Node();
        Node child = new Node();
        parent.AddChild(child);

        child.Close();

        // Immediate fallback.
        Assert.Equal(0, parent.ChildCount);
    }

    [Fact]
    public void UpdateWithNothingQueuedIsHarmless()
    {
        SceneRoot root = SceneFixtures.NewScene();
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(root.ActionManager!.IsEmpty);
        Assert.True(root.MutationQueue!.IsEmpty);
    }

    [Fact]
    public void OnUpdateHookFiresEachUpdate()
    {
        GUIContext gui = new GUIContext();
        CountingScene scene = new CountingScene(gui);
        gui.Update(SceneFixtures.Frame);
        gui.Update(SceneFixtures.Frame);
        Assert.Equal(2, scene.Ticks);
    }

    [Fact]
    public void ANodeFindsItsGUIsRootADetachedSubtreeHasNoneButKeepsItsTop()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Node mid = new Node();
        Node leaf = new Node();
        root.AddChild(mid);
        mid.AddChild(leaf);
        Assert.Same(root, leaf.SceneRoot);
        Assert.Same(root, root.SceneRoot);

        mid.RemoveFromParent();

        // In no GUI now.
        Assert.Null(leaf.SceneRoot);

        // The detached subtree's top.
        Assert.Same(mid, leaf.RootNode);
    }

    [Fact]
    public void MediaQueriesSeeTheRootsLogicalSizeAndItsDensity()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@media (min-resolution: 2dppx) { label { opacity: 0.5; } } "
            + "@media (max-width: 500) { label { color: red; } }", sheet);

        SceneRoot dense = SceneFixtures.NewScene();
        dense.ViewportSize = new Float2(800.0f, 600.0f);
        dense.DisplayScale = 2.0f;
        Label label = new Label();
        dense.AddChild(label);
        ResolvedStyle atDense = new ResolvedStyle();
        sheet.Resolve(label, dense.MediaContext, atDense);

        // 192 dpi at or above 2dppx.
        Assert.True(atDense.Has("opacity"));

        // 400 logical at or below 500.
        Assert.True(atDense.Has("color"));

        SceneRoot standard = SceneFixtures.NewScene();
        standard.ViewportSize = new Float2(800.0f, 600.0f);
        ResolvedStyle atStandard = new ResolvedStyle();
        sheet.Resolve(label, standard.MediaContext, atStandard);
        Assert.False(atStandard.Has("opacity"));

        // 800 logical.
        Assert.False(atStandard.Has("color"));
    }

    [Fact]
    public void EachRootHasItsOwnDisplayScaleItsTreeLaysOutInLogicalUnits()
    {
        // Two windows on monitors of different density, the same tree in each.
        SceneRoot standard = SceneFixtures.NewScene();
        SceneRoot dense = SceneFixtures.NewScene();
        standard.ViewportSize = new Float2(800.0f, 600.0f);
        dense.ViewportSize = new Float2(800.0f, 600.0f);
        dense.DisplayScale = 2.0f;
        Assert.True(NodeFixtures.Near(standard.Size.X, 800.0f));

        // 800 device pixels at 2x.
        Assert.True(NodeFixtures.Near(dense.Size.X, 400.0f));
        Assert.True(NodeFixtures.Near(dense.Size.Y, 300.0f));
        Assert.True(NodeFixtures.Near(dense.MediaContext.Width, 400.0f));
        Assert.True(NodeFixtures.Near(dense.MediaContext.Dpi, 192.0f));

        // A button at logical (10, 10), 40 x 20: at 1x it covers device 10 to 50, at 2x 20 to 100.
        static Button MakeButton(SceneRoot root)
        {
            Button made = new Button
            {
                Position = new Float2(10.0f, 10.0f),
                Size = new Float2(40.0f, 20.0f),
            };

            root.AddChild(made);
            return made;
        }

        Button a = MakeButton(standard);
        Button b = MakeButton(dense);

        // Input arrives in device pixels and hit-tests through the root's scale.
        Assert.Same(a, standard.OverFind(new Float2(30.0f, 20.0f)));

        // Past 50 at 1x.
        Assert.NotSame(a, standard.OverFind(new Float2(70.0f, 40.0f)));

        // Inside 20 to 100 at 2x.
        Assert.Same(b, dense.OverFind(new Float2(70.0f, 40.0f)));

        // Before 20 at 2x.
        Assert.NotSame(b, dense.OverFind(new Float2(15.0f, 15.0f)));

        // Drawing goes through the same scale: the dense root's box lands at twice the place.
        NodeBox area = new NodeBox
        {
            BackgroundColor = new Color(1.0f, 0.0f, 0.0f, 1.0f),
        };

        b.SetBox(area);
        VGContext canvas = new VGContext();
        canvas.SetAnalyticBoxes(true);
        DrawContext dc = new DrawContext(canvas);
        dense.Draw(dc);
        Assert.Equal(6, canvas.GetBatch().BoxVertices.Count);

        // 40 logical to 80 device, halved.
        Assert.True(NodeFixtures.Near(canvas.GetBatch().BoxVertices[0].HalfSize.X, 40.0f));
    }
}
