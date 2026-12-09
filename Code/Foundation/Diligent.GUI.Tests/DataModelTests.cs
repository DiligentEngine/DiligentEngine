using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A GUI's named values, apart from markup and bindings: a name followed before it is set, what
/// counts as no change, the tween claim, and what a read hands back.
///
/// FIVE OF THE BEEF'S SEVEN DataModelTests cases. The other two, formatting a value as text and
/// converting one to a property's type, are already answered here by GuiValueTests, which has
/// seven cases over those two functions where the Beef had two. Two of the five are adapted
/// rather than copied, each saying why.
public class DataModelTests
{
    [Fact]
    public void ANameReadBeforeItIsSetIsFollowedAndTakesItsFirstValue()
    {
        DataModel model = new DataModel();
        double seen = -1.0;

        using Effect effect = new Effect(() =>
            seen = GuiValue.TryNumber(model.Get("score"), out double n) ? n : -1.0);

        Assert.Equal(-1.0, seen);
        Assert.False(model.Has("score"));

        Assert.True(model.Set("score", 5));
        Assert.Equal(5.0, seen);
        Assert.True(model.Has("score"));
        Assert.Equal(2u, effect.RunCount);
    }

    /// Writing back what was just read is no change, whatever numeric type it comes back as.
    [Fact]
    public void TheSameNumberInAnotherTypeIsNoChange()
    {
        DataModel model = new DataModel();
        Assert.True(model.Set("volume", 3));
        Assert.False(model.Set("volume", 3.0f));
        Assert.False(model.Set("volume", 3.0));
        Assert.True(model.Set("volume", 4.5));
    }

    /// ADAPTED. The Beef made an owned String variant, gave it to the model, DISPOSED it, and
    /// asserted the model still read "Ada": it was testing that the model had copied the text
    /// rather than borrowed it. A C# string is immutable and the model holds the reference, so
    /// there is nothing to dispose and nothing that could invalidate it. What survives from the
    /// case is the half that still means something: text compares by value, so setting the same
    /// text again is no change, and Peek reads it without following it.
    [Fact]
    public void TextComparesByValueSoSettingTheSameTextAgainIsNoChange()
    {
        DataModel model = new DataModel();
        Assert.True(model.Set("player", "Ada"));
        Assert.Equal("Ada", model.Get("player"));

        // A different string object with the same characters is the same value.
        Assert.False(model.Set("player", new string(['A', 'd', 'a'])));
        Assert.Equal("Ada", model.Peek("player"));

        Assert.True(model.Set("player", "Grace"));
        Assert.Equal("Grace", model.Peek("player"));
    }

    [Fact]
    public void ATweenClaimsAName()
    {
        DataModel model = new DataModel();
        Assert.Equal(0ul, model.TweenOwnerOf("x"));
        model.ClaimTween("x", 7);
        Assert.Equal(7ul, model.TweenOwnerOf("x"));

        // Claiming a name the model has never held makes the entry, so the next tween sees it.
        Assert.False(model.Has("x"));
    }

    /// ADAPTED. The Beef's case copied what Get handed back, because Get returned a BORROWED VIEW
    /// of the model's own Variant: without the copy, a wide value such as a Float4 would have been
    /// read through a pointer into storage the next Set overwrote. A read here is the value, not a
    /// view of it, so there is nothing to copy. The behaviour the case was protecting is still
    /// worth asserting, and now holds for a different reason: a boxed value is immutable, so a
    /// value read before a Set still reads the same afterwards.
    [Fact]
    public void AValueReadBeforeAChangeStillReadsTheSameAfterIt()
    {
        DataModel model = new DataModel();
        model.Set("volume", 0.5);
        model.Set("big", new Float4(1.0f, 2.0f, 3.0f, 4.0f));

        object? small = model.Get("volume");
        object? wide = model.Get("big");

        model.Set("big", new Float4(0.0f, 0.0f, 0.0f, 0.0f));
        model.Set("volume", 0.25);

        // What was read is its own value, not a window onto the model's.
        Assert.Equal(0.5, Assert.IsType<double>(small));
        Assert.Equal(4.0f, Assert.IsType<Float4>(wide).W);

        // And the model moved on.
        Assert.Equal(0.25, model.Peek("volume"));
        Assert.Equal(0.0f, Assert.IsType<Float4>(model.Peek("big")).W);
    }

    /// Not the Beef's. A node is a value too, held weakly, so it reads as no node once the node
    /// has gone. The Beef tested that through a script's Gui.SetNode, which the no-scripting
    /// decision dropped, and through bindings, which wait on the widget tree; the model's own half
    /// of it is reachable now that ElementRef is.
    [Fact]
    public void ANodeValueReadsAsNoNodeOnceItsNodeHasGone()
    {
        ElementTable table = new ElementTable();
        Node node = new Node();
        uint slot = table.Take(node);

        DataModel model = new DataModel();
        Assert.True(model.Set("target", new Node.ElementRef(table, slot,
            table.Generation(slot))));

        Assert.Same(node, GuiValue.NodeOf(model.Get("target")));

        // The same handle again is no change, which is what a binding writing back relies on.
        Assert.False(model.Set("target", new Node.ElementRef(table, slot,
            table.Generation(slot))));

        // The node goes: the value still holds a handle, and the handle names nothing.
        table.Free(slot);
        Assert.NotNull(model.Get("target"));
        Assert.Null(GuiValue.NodeOf(model.Get("target")));

        // A value that is not a handle at all is not a node either.
        Assert.Null(GuiValue.NodeOf(model.Get("nothing")));
        Assert.Null(GuiValue.NodeOf(5));
    }
}
