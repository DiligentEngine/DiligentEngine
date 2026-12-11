using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;
using GraphId = System.UInt64;

namespace Diligent.GUI.ToolkitTests;

/// A small dataflow graph: a Number (out "value": float, many), a Colour (out "rgb": color), and a
/// Mix (in "a": float, in "b": float, out "result": float); each change kept.
public sealed class GraphBed
{
    public GraphBed()
    {
        GraphNodeInfo numberNode = new GraphNodeInfo
        {
            Title = "Number",
        };

        numberNode.AddPin(
            new GraphPinInfo("value", GraphPinDirection.Output, "float", true));
        GraphNodeInfo colourNode = new GraphNodeInfo
        {
            Title = "Colour",
        };

        colourNode.AddPin(
            new GraphPinInfo("rgb", GraphPinDirection.Output, "color", true));
        GraphNodeInfo mixNode = new GraphNodeInfo
        {
            Title = "Mix",
        };

        mixNode.AddPin(new GraphPinInfo("a", GraphPinDirection.Input, "float"));
        mixNode.AddPin(new GraphPinInfo("b", GraphPinDirection.Input, "float"));
        mixNode.AddPin(
            new GraphPinInfo("result", GraphPinDirection.Output, "float", true));
        Graph.AddNodeType(new GraphNodeType("number", "Number", "Values"), numberNode);
        Graph.AddNodeType(new GraphNodeType("colour", "Colour", "Values"), colourNode);
        Graph.AddNodeType(new GraphNodeType("mix", "Mix", "Maths"), mixNode);
        numberNode.Type = "number";
        colourNode.Type = "colour";
        mixNode.Type = "mix";
        Number = Graph.AddNode(numberNode);
        Colour = Graph.AddNode(colourNode);
        mixNode.Position = new Float2(200.0f, 0.0f);
        Mix = Graph.AddNode(mixNode);
        Graph.SetOnChange(change =>
        {
            GraphChange copy = new GraphChange();
            copy.Set(change);
            Changes.Add(copy);
        });
    }

    public GraphSet Graph { get; } = new GraphSet();

    public List<GraphChange> Changes { get; } = [];

    public GraphId Number { get; }

    public GraphId Colour { get; }

    public GraphId Mix { get; }

    public int LinkCount => Graph.State.Links.Count;

    public GraphLinkInfo Link(GraphId fromNode, string outward, GraphId toNode, string inward) =>
        new GraphLinkInfo
        {
            Kind = GraphLinkKind.Pins,
            FromNode = fromNode,
            FromPin = Graph.FindPin(fromNode, outward, GraphPinDirection.Output),
            ToNode = toNode,
            ToPin = Graph.FindPin(toNode, inward, GraphPinDirection.Input),
        };

    /// What the graph says of `link`, into a check the caller passes.
    public GraphLinkCheck Check(GraphLinkInfo link, GraphLinkCheck check)
    {
        Graph.CheckLink(link, check);
        return check;
    }
}

/// The graph source: nodes, pins, links and frames by stable ids; a link asked for first (allowed
/// or why not, what it replaces); a move a gesture; each other edit one change, told before and
/// after, undone by putting the graph back; node types for a menu, filtered to a pin that fits, a
/// node made linked to it; copies through the application's serializer.
public class GraphSourceTests
{
    [Fact]
    public void NodesPinsAndLinksByIdsThatStayWhenAnotherGoes()
    {
        GraphBed bed = new GraphBed();
        List<GraphId> nodes = [];
        bed.Graph.GetNodes(nodes);
        Assert.Equal(3, nodes.Count);
        GraphNodeInfo? mix = bed.Graph.GetNode(bed.Mix);
        Assert.NotNull(mix);
        Assert.Equal("Mix", mix!.Title);
        Assert.Equal(3, mix.Pins.Count);
        Assert.NotEqual(0UL, mix.Pins[0].Id);
        Assert.NotEqual(mix.Pins[1].Id, mix.Pins[0].Id);

        GraphId link = bed.Graph.Connect(bed.Link(bed.Number, "value", bed.Mix, "a"));
        Assert.NotEqual(0UL, link);
        GraphId[] gone = [bed.Colour];
        Assert.True(bed.Graph.DeleteNodes(gone));

        // The others keep their ids.
        Assert.NotNull(bed.Graph.GetNode(bed.Mix));
        List<GraphLinkInfo> links = [];
        bed.Graph.GetLinks(links);
        Assert.Single(links);
        Assert.Equal(link, links[0].Id);
    }

    [Fact]
    public void ALinkIsAskedForFirstAllowedRefusedWithWhyOrWhatItWouldReplace()
    {
        GraphBed bed = new GraphBed();
        GraphLinkCheck check = new GraphLinkCheck();
        _ = bed.Check(bed.Link(bed.Number, "value", bed.Mix, "a"), check);
        Assert.True(check.Allowed);
        Assert.Empty(check.Replaces);

        _ = bed.Check(bed.Link(bed.Colour, "rgb", bed.Mix, "a"), check);
        Assert.False(check.Allowed);
        Assert.Equal("A color does not go into a float", check.Reason);

        GraphLinkInfo backwards = bed.Link(bed.Number, "value", bed.Mix, "a");
        backwards.ToPin = bed.Graph.FindPin(
            bed.Mix, "result", GraphPinDirection.Output);
        Assert.False(bed.Check(backwards, check).Allowed);

        GraphId first = bed.Graph.Connect(bed.Link(bed.Number, "value", bed.Mix, "a"));

        // Linked already.
        Assert.False(
            bed.Check(bed.Link(bed.Number, "value", bed.Mix, "a"), check).Allowed);

        // An input takes one: a second into it replaces the first.
        GraphId other = bed.Graph.AddNode(bed.Graph.GetNode(bed.Number)!);
        _ = bed.Check(bed.Link(other, "value", bed.Mix, "a"), check);
        Assert.True(check.Allowed);
        Assert.Single(check.Replaces);
        Assert.Equal(first, check.Replaces[0]);
        Assert.NotEqual(
            0UL, bed.Graph.Connect(bed.Link(other, "value", bed.Mix, "a")));
        Assert.Equal(1, bed.LinkCount);

        // An output takes many.
        Assert.Empty(
            bed.Check(bed.Link(bed.Number, "value", bed.Mix, "b"), check).Replaces);

        // Where a link may begin: any pin, either way.
        GraphLinkInfo begin = new GraphLinkInfo
        {
            FromNode = bed.Mix,
            FromPin = bed.Graph.FindPin(bed.Mix, "a", GraphPinDirection.Input),
        };

        Assert.True(bed.Check(begin, check).Allowed);

        // Node links (a state machine's) only where the graph takes them; then any two, a node to
        // itself, several.
        GraphLinkInfo transition = new GraphLinkInfo
        {
            Kind = GraphLinkKind.Nodes,
            FromNode = bed.Number,
            ToNode = bed.Number,
        };

        Assert.False(bed.Check(transition, check).Allowed);
        transition.ToNode = 0;
        Assert.False(bed.Check(transition, check).Allowed);
        bed.Graph.NodeLinks = true;
        Assert.True(bed.Check(transition, check).Allowed);
        transition.ToNode = bed.Number;
        Assert.True(bed.Check(transition, check).Allowed);
    }

    [Fact]
    public void EachChangeToldBeforeAndAfterOneEachAMoveAGestureAnUndoPutsTheGraphBack()
    {
        GraphBed bed = new GraphBed();
        GraphId link = bed.Graph.Connect(bed.Link(bed.Number, "value", bed.Mix, "a"));
        Assert.Single(bed.Changes);
        Assert.Empty(bed.Changes[0].Before.Links);
        Assert.Single(bed.Changes[0].After.Links);

        GraphId[] moved = [bed.Number, bed.Mix];
        bed.Graph.BeginMove();
        bed.Graph.PreviewMove(moved, default, new Float2(10.0f, 5.0f));
        bed.Graph.PreviewMove(moved, default, new Float2(30.0f, 15.0f));
        CheckNear(bed.Graph.GetNode(bed.Mix)!.Position.X, 230.0f);

        // Previews are no change.
        Assert.Single(bed.Changes);
        bed.Graph.CommitMove();
        Assert.Equal(2, bed.Changes.Count);
        bed.Graph.BeginMove();
        bed.Graph.PreviewMove(moved, default, new Float2(100.0f, 0.0f));
        bed.Graph.CancelMove();
        CheckNear(bed.Graph.GetNode(bed.Mix)!.Position.X, 230.0f);
        Assert.Equal(2, bed.Changes.Count);

        // Relinked: the same link, its end moved.
        GraphLinkInfo to = bed.Link(bed.Number, "value", bed.Mix, "b");
        Assert.True(bed.Graph.Relink(link, to));
        List<GraphLinkInfo> links = [];
        bed.Graph.GetLinks(links);
        Assert.Single(links);
        Assert.Equal(link, links[0].Id);
        Assert.Equal(to.ToPin, links[0].ToPin);

        // Refused: as it was.
        Assert.False(
            bed.Graph.Relink(link, bed.Link(bed.Colour, "rgb", bed.Mix, "b")));
        bed.Graph.GetLinks(links);
        Assert.Equal(to.ToPin, links[0].ToPin);

        GraphId[] going = [link];
        Assert.True(bed.Graph.Disconnect(going));
        Assert.Equal(0, bed.LinkCount);
        bed.Graph.Apply(bed.Changes[^1], true);
        Assert.Equal(1, bed.LinkCount);

        // Back before the move.
        bed.Graph.Apply(bed.Changes[1], true);
        CheckNear(bed.Graph.GetNode(bed.Mix)!.Position.X, 200.0f);
    }

    [Fact]
    public void NodeTypesForAMenuFilteredToAPinThatFitsANodeMadeLinkedToItInOneChange()
    {
        GraphBed bed = new GraphBed();
        List<GraphNodeType> types = [];
        bed.Graph.GetNodeTypes(0, types);
        Assert.Equal(3, types.Count);

        // From a colour's output: only what takes a colour or anything (none takes a colour here).
        bed.Graph.GetNodeTypes(
            bed.Graph.FindPin(bed.Colour, "rgb", GraphPinDirection.Output), types);
        Assert.Empty(types);

        // From a number's output: the Mix takes it.
        GraphId value = bed.Graph.FindPin(
            bed.Number, "value", GraphPinDirection.Output);
        bed.Graph.GetNodeTypes(value, types);
        Assert.Single(types);
        Assert.Equal("mix", types[0].Type);

        GraphId made = bed.Graph.CreateNode("mix", new Float2(50.0f, 80.0f), value);
        Assert.NotEqual(0UL, made);
        CheckNear(bed.Graph.GetNode(made)!.Position.Y, 80.0f);
        List<GraphLinkInfo> links = [];
        bed.Graph.GetLinks(links);
        Assert.Single(links);
        Assert.Equal(value, links[0].FromPin);
        Assert.Equal(
            bed.Graph.FindPin(made, "a", GraphPinDirection.Input), links[0].ToPin);
        Assert.Single(bed.Changes);
        Assert.Equal("Added Mix", bed.Changes[0].Words);
    }

    [Fact]
    public void FramesMadeEditedAndDeletedEachOneChangeMovedWithNodesInOneGesture()
    {
        GraphBed bed = new GraphBed();
        GraphFrameInfo frame = new GraphFrameInfo
        {
            Title = "Inputs",
        };

        GraphId id = bed.Graph.CreateFrame(frame);
        Assert.NotEqual(0UL, id);
        List<GraphFrameInfo> frames = [];
        bed.Graph.GetFrames(frames);
        Assert.Single(frames);
        frame.Set(frames[0]);
        frame.Body = "What feeds the mix";
        Assert.True(bed.Graph.EditFrame(frame));

        // Nothing changed.
        Assert.False(bed.Graph.EditFrame(frame));

        GraphId[] node = [bed.Number];
        GraphId[] framed = [id];
        bed.Graph.BeginMove();
        bed.Graph.PreviewMove(node, framed, new Float2(40.0f, 0.0f));
        bed.Graph.CommitMove();
        bed.Graph.GetFrames(frames);
        CheckNear(frames[0].Position.X, 40.0f);
        CheckNear(bed.Graph.GetNode(bed.Number)!.Position.X, 40.0f);
        Assert.True(bed.Graph.DeleteFrames(framed));
        Assert.Equal(4, bed.Changes.Count);
    }

    [Fact]
    public void NodesCopiedWithTheLinksAmongThemPastedAsNewNodesAtAPlaceOneChange()
    {
        GraphBed bed = new GraphBed();
        BlobFormat format = new BlobFormat();
        bed.Graph.TextFormat = format;
        Assert.NotEqual(
            0UL, bed.Graph.Connect(bed.Link(bed.Number, "value", bed.Mix, "a")));

        // Refused, not in the copy.
        Assert.Equal(
            0UL, bed.Graph.Connect(bed.Link(bed.Colour, "rgb", bed.Number, "value")));
        GraphId[] chosen = [bed.Number, bed.Mix];
        string text = bed.Graph.CopyNodes(chosen);
        Assert.NotEmpty(text);

        List<GraphId> made = [];
        Assert.True(bed.Graph.PasteNodes(text, new Float2(0.0f, 300.0f), made));
        Assert.Equal(2, made.Count);
        Assert.Equal("Number", bed.Graph.GetNode(made[0])!.Title);

        // Its place from the copy's top-left.
        CheckNear(bed.Graph.GetNode(made[1])!.Position.X, 200.0f);
        CheckNear(bed.Graph.GetNode(made[1])!.Position.Y, 300.0f);

        // The copy's own link, between the copies.
        Assert.Equal(2, bed.LinkCount);
        Assert.Equal("Pasted", bed.Changes[^1].Words);
        Assert.False(bed.Graph.PasteNodes("not ours", new Float2(0.0f, 0.0f), made));

        // Nodes of no kind it makes: nothing pasted, and no change told.
        int told = bed.Changes.Count;
        GraphNodeInfo stray = new GraphNodeInfo
        {
            Title = "Stray",
            Type = "unknown",
        };

        GraphId strayId = bed.Graph.AddNode(stray);
        GraphId[] strayIds = [strayId];
        string strays = bed.Graph.CopyNodes(strayIds);
        Assert.NotEmpty(strays);
        Assert.False(bed.Graph.PasteNodes(strays, new Float2(0.0f, 0.0f), made));
        Assert.Empty(made);
        Assert.Equal(told, bed.Changes.Count);
    }

    // Further cases: a link from an output to its own node refused, and a node that may not be
    // deleted staying while its neighbours go.
    [Fact]
    public void ANodeDoesNotFeedItselfAndAnUndeletableNodeStays()
    {
        GraphBed bed = new GraphBed();
        GraphLinkCheck check = new GraphLinkCheck();
        _ = bed.Check(bed.Link(bed.Mix, "result", bed.Mix, "a"), check);
        Assert.False(check.Allowed);
        Assert.Equal("A node does not feed itself", check.Reason);

        bed.Graph.GetNode(bed.Colour)!.Deletable = false;
        GraphId[] both = [bed.Colour, bed.Number];
        Assert.True(bed.Graph.DeleteNodes(both));
        Assert.NotNull(bed.Graph.GetNode(bed.Colour));
        Assert.Null(bed.Graph.GetNode(bed.Number));
    }
}
