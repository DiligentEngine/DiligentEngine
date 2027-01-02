// The namespace is DockingTests, not Docking.Tests: the module's own static class is Docking, and
// a namespace of that name would shadow it here.

namespace Diligent.GUI.DockingTests;

using System;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;
using MemoryStream = Diligent.Core.IO.MemoryStream;

/// A dock layout saved and restored: through the engine's text serializer and back whole; another
/// version refused; a broken layout refused and the current one left as it was; panels not
/// registered kept as placeholders, registered ones not named put at their default place; a
/// floating window off every screen brought back onto one.
public class DockDocumentTests
{
    [Fact]
    public void ALayoutThroughTextAndBackWhole()
    {
        DockLayoutDocument saved = new DockLayoutDocument();
        Sample(saved.Layout);
        string text = Save(saved);
        DockLayoutDocument loaded = new DockLayoutDocument();
        Assert.True(Load(text, loaded));
        DockLayout l = loaded.Layout;
        Assert.True(l.CheckInvariants(out string why), why);
        Assert.Equal(2, l.Surfaces.Count);
        Assert.Equal(l.StackOf("console"), l.StackOf("log"));
        Assert.Equal(1u, l.FindNode(l.StackOf("console"))!.Active);
        Assert.NotNull(l.FindHidden("inspector"));
        Assert.True(Near(
            l.FindSurface(l.SurfaceOf(l.StackOf("profiler")))!.Bounds.X, 1500.0f));

        // Nothing lost or changed on the way.
        Assert.Equal(text, Save(loaded));

        // Operations go on from where it was: new ids do not collide.
        DockLayout copy = new DockLayout();
        copy.Set(l);
        Assert.True(copy.InsertTab("assets", copy.StackOf("hierarchy")).Ok);
        Assert.True(copy.CheckInvariants(out why), why);
    }

    [Fact]
    public void ALayoutOfAnotherVersionIsRefused()
    {
        DockLayoutDocument saved = new DockLayoutDocument();
        Sample(saved.Layout);
        string text = Save(saved);
        string stale = Replaced(
            text,
            "<u32 name=\"version\">1</u32>",
            "<u32 name=\"version\">2</u32>",
            out int found);

        // The document's version, stored once.
        Assert.Equal(1, found);
        DockLayoutDocument loaded = new DockLayoutDocument();
        Assert.False(Load(stale, loaded));
    }

    [Fact]
    public void ABrokenLayoutIsRefusedAndTheCurrentOneStays()
    {
        DockLayout current = new DockLayout();
        Sample(current);
        DockLayoutDocument saved = new DockLayoutDocument();
        saved.Layout.Set(current);
        string was = Save(saved);

        // A panel docked in two stacks in the text.
        string broken = Replaced(
            was, "<string>hierarchy</string>", "<string>scene</string>", out int found);

        // Its stack's, and a closed panel's neighbour.
        Assert.True(found >= 1);
        DockLayoutDocument read = new DockLayoutDocument();

        // It reads, but does not hold together.
        Assert.True(Load(broken, read));
        DockOutcome adopted = current.Adopt(read.Layout, default);
        Assert.False(adopted.Ok);
        Assert.Equal("a panel docked twice", adopted.Refused);
        saved.Layout.Set(current);

        // Unchanged.
        Assert.Equal(was, Save(saved));

        // Ids past the next one made (a file edited by hand): a new node would collide.
        string behind = Replaced(
            was,
            "<u32 name=\"nextNode\">8</u32>",
            "<u32 name=\"nextNode\">3</u32>",
            out found);
        Assert.Equal(1, found);
        Assert.True(Load(behind, read));
        Assert.Equal(
            "a node's id past the next one made",
            current.Adopt(read.Layout, default).Refused);
    }

    [Fact]
    public void PlaceholdersKeptRegisteredPanelsItDoesNotNameAtTheirDefaultPlaceFloatsBroughtOnScreen()
    {
        DockLayoutDocument saved = new DockLayoutDocument();
        Sample(saved.Layout);
        string text = Save(saved);
        DockLayoutDocument read = new DockLayoutDocument();
        Assert.True(Load(text, read));
        DockLayout layout = new DockLayout();
        DockDefault[] known =
        [
            // Named: stays where it is.
            new DockDefault("scene", true, DockSide.End, 0.25f),

            // Not named: at the bottom.
            new DockDefault("assets", false, DockSide.Bottom, 0.25f),

            // Not named: a central tab.
            new DockDefault("documents", true, DockSide.End, 0.25f),
        ];

        Rectangle[] screens = [new Rectangle(0.0f, 0.0f, 1280.0f, 720.0f)];
        Assert.True(layout.Adopt(read.Layout, known, screens).Ok);

        // Not registered: kept, a placeholder.
        Assert.NotEqual(Docking.NoDock, layout.StackOf("hierarchy"));
        Assert.Equal(layout.CentralStack, layout.StackOf("documents"));
        DockNodeId assets = layout.StackOf("assets");
        Assert.NotEqual(Docking.NoDock, assets);

        // Along the bottom.
        Assert.Equal(
            assets,
            layout.FindNode(layout.FindSurface(layout.MainSurface)!.Root)!.Children[^1]);

        // Closed stays closed.
        Assert.NotNull(layout.FindHidden("inspector"));

        // The profiler floated at 1500 across, off the one screen: back on it.
        DockSurface? floating =
            layout.FindSurface(layout.SurfaceOf(layout.StackOf("profiler")));
        Assert.NotNull(floating);
        Assert.True(floating.Bounds.X + floating.Bounds.Width <= 1280.0f);
        Assert.True(Near(floating.Bounds.Width, 500.0f));
        Assert.True(layout.CheckInvariants(out string why), why);
    }

    /// A document read into one that holds a layout already ends holding the one read, whole: what
    /// it held before goes (no surface, node or closed panel of it is left over).
    [Fact]
    public void AReadIntoADocumentHoldingALayoutReplacesItWhole()
    {
        DockLayoutDocument saved = new DockLayoutDocument();
        Sample(saved.Layout);
        string text = Save(saved);
        DockLayoutDocument reused = new DockLayoutDocument();
        DockLayout had = reused.Layout;
        Assert.True(had.InsertTab("left over", had.CentralStack).Ok);
        Assert.True(had.Float("stray", new Rectangle(10.0f, 10.0f, 200.0f, 100.0f)).Ok);
        Assert.True(had.Float("gone", new Rectangle(20.0f, 20.0f, 200.0f, 100.0f)).Ok);
        Assert.True(had.Close("gone").Ok);
        Assert.True(Load(text, reused));
        DockLayout l = reused.Layout;
        Assert.Equal(Docking.NoDock, l.StackOf("left over"));
        Assert.Equal(Docking.NoDock, l.StackOf("stray"));
        Assert.Null(l.FindHidden("gone"));
        Assert.Equal(2, l.Surfaces.Count);
        Assert.Single(l.Hidden);
        Assert.True(l.CheckInvariants(out string why), why);
        Assert.Equal(text, Save(reused));
    }

    /// The check summed the shares and compared the sum with one: a NaN share made the sum NaN,
    /// which no comparison refuses, so a saved layout with one was adopted and its splits laid out
    /// as NaN. A negative share made up by the others summed to one too.
    [Fact]
    public void ASplitShareThatIsNotAPositiveNumberIsRefused()
    {
        DockLayout layout = new DockLayout();
        Sample(layout);
        Assert.True(layout.CheckInvariants(out string why), why);
        DockNode? split =
            layout.FindNode(layout.FindNode(layout.StackOf("hierarchy"))!.Parent);
        Assert.NotNull(split);
        Assert.Equal(2, split.Weights.Count);
        float first = split.Weights[0];
        float second = split.Weights[1];

        split.Weights[0] = float.NaN;
        Assert.False(layout.CheckInvariants(out why));
        Assert.Contains("positive number", why, StringComparison.Ordinal);

        split.Weights[0] = -0.5f;

        // Summing to one.
        split.Weights[1] = 1.5f;
        Assert.False(layout.CheckInvariants(out why));
        Assert.Contains("positive number", why, StringComparison.Ordinal);

        split.Weights[0] = first;
        split.Weights[1] = second;
        Assert.True(layout.CheckInvariants(out why), why);
    }

    private static bool Near(double a, double b, double epsilon = 1.2e-5) =>
        System.Math.Abs(a - b)
            < epsilon * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    private static string Save(DockLayoutDocument document)
    {
        MemoryStream buffer = new MemoryStream();
        SerializerContext context = XmlSerializerFactory()(buffer, SerializeMode.Write);
        document.Serialize(context.Serializer);
        Assert.True(context.Serializer.Status.IsOk);
        context.Flush(buffer);
        return Encoding.UTF8.GetString(buffer.Bytes);
    }

    // The text read into `into`; whether it read.
    private static bool Load(string text, DockLayoutDocument into)
    {
        MemoryStream buffer = new MemoryStream();
        _ = buffer.Write(Encoding.UTF8.GetBytes(text));
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        SerializerContext context = XmlSerializerFactory()(buffer, SerializeMode.Read);
        into.Serialize(context.Serializer);
        return context.Serializer.Status.IsOk;
    }

    // `text` with each `from` made `to`; how many there were.
    private static string Replaced(string text, string from, string to, out int found)
    {
        found = 0;
        int at = 0;
        while (true)
        {
            at = text.IndexOf(from, at, StringComparison.Ordinal);
            if (at < 0)
            {
                break;
            }

            found++;
            at += from.Length;
        }

        return text.Replace(from, to, StringComparison.Ordinal);
    }

    private static void Sample(DockLayout layout)
    {
        DockNodeId central = layout.CentralStack;
        Assert.True(layout.InsertTab("scene", central).Ok);
        Assert.True(layout.InsertBeside("hierarchy", central, DockSide.Start, 0.2f).Ok);
        Assert.True(layout.InsertAtEdge(
            "console", layout.MainSurface, DockSide.Bottom, 0.3f).Ok);
        Assert.True(layout.InsertTab("log", layout.StackOf("console")).Ok);
        Assert.True(layout.Float(
            "profiler", new Rectangle(1500.0f, 200.0f, 500.0f, 400.0f)).Ok);
        Assert.True(layout.InsertBeside("inspector", central, DockSide.End).Ok);
        Assert.True(layout.Close("inspector").Ok);
    }
}
