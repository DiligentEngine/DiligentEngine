using Xunit;

namespace Diligent.GUI.Tests;

/// Node's own small types: the weak reference a handle resolves through, the values a sheet
/// captures before it first styles a node, a translated text's argument, and the scope that lets
/// the sheet write without pinning.
///
/// NOT THE BEEF'S CASES, and it has none for these: every ElementTests and NodeTreeTests case that
/// touches them builds a scene. This is the second stage of Node.bf, after ElementTable, and
/// covers exactly what landed.
public class NodeValuesTests
{
    [Fact]
    public void ADefaultedReferenceNamesNothingAndAMadeOneResolvesToItsNode()
    {
        // Zero is the meaningful answer here: a table hands out generations from 1, so a
        // reference left zeroed never resolves.
        Node.ElementRef nothing = default;
        Assert.True(nothing.IsEmpty);
        Assert.Null(nothing.Resolve());

        ElementTable table = new ElementTable();
        Node node = new Node();
        uint slot = table.Take(node);

        Node.ElementRef made = new Node.ElementRef(table, slot, table.Generation(slot));
        Assert.False(made.IsEmpty);
        Assert.Same(node, made.Resolve());

        // A reference with a table but no generation still names nothing.
        Assert.True(new Node.ElementRef(table, slot, 0).IsEmpty);
        Assert.Null(new Node.ElementRef(table, slot, 0).Resolve());
    }

    [Fact]
    public void AReferenceStopsResolvingWhenItsSlotIsFreedOrItsTableClosed()
    {
        ElementTable table = new ElementTable();
        Node node = new Node();
        uint slot = table.Take(node);
        Node.ElementRef made = new Node.ElementRef(table, slot, table.Generation(slot));
        Assert.Same(node, made.Resolve());

        // The node is gone: the reference is stale, though it still names a table and a
        // generation, so it is not empty, it is just not resolving.
        table.Free(slot);
        Assert.Null(made.Resolve());
        Assert.False(made.IsEmpty);

        // A fresh reference to the reused slot resolves to whatever holds it now.
        Node other = new Node();
        uint reused = table.Take(other);
        Node.ElementRef again = new Node.ElementRef(table, reused, table.Generation(reused));
        Assert.Same(other, again.Resolve());

        // The GUI goes: every reference into the table reads as gone.
        table.Close();
        Assert.Null(again.Resolve());
    }

    [Fact]
    public void TheCapturedValuesStartAsANodesOwnDefaults()
    {
        Node.UnstyledValues own = new Node.UnstyledValues();

        // Nothing captured until a sheet first styles the node.
        Assert.False(own.Captured);

        // Opaque, shown, enabled, unclipped, with no padding: what a node is before a sheet.
        Assert.Equal(1.0f, own.Alpha);
        Assert.True(own.Visible);
        Assert.True(own.Enabled);
        Assert.False(own.ClipChildren);
        Assert.True(own.Padding.IsZero);

        // It owns a layout style rather than sharing one.
        Assert.NotNull(own.Layout);
        Assert.NotSame(own.Layout, new Node.UnstyledValues().Layout);
    }

    [Fact]
    public void ATranslationArgumentIsALiteralOrANameAndCopiesDeeply()
    {
        Node.TranslationArgument literal = new Node.TranslationArgument();
        Assert.Empty(literal.Text);
        Assert.False(literal.IsName);

        Node.TranslationArgument named = new Node.TranslationArgument
        {
            Text = "score",
            IsName = true,
        };

        Node.TranslationArgument copy = new Node.TranslationArgument();
        copy.Set(named);
        Assert.Equal("score", copy.Text);
        Assert.True(copy.IsName);

        // The copy is its own: the Beef copied the string because it owned one, and a C# string
        // is immutable, so what is asserted is that the copy does not follow the source.
        named.Text = "lives";
        named.IsName = false;
        Assert.Equal("score", copy.Text);
        Assert.True(copy.IsName);
    }

    [Fact]
    public void AStyleWriteScopeNestsAndRestoresWhatItFound()
    {
        Node node = new Node();
        Assert.False(node.IsStyleWriting);

        using (new Node.StyleWriteScope(node))
        {
            Assert.True(node.IsStyleWriting);

            // Nested: the inner one finds it already on and leaves it on when it ends, which is
            // why the scope remembers what it found rather than clearing the flag.
            using (new Node.StyleWriteScope(node))
            {
                Assert.True(node.IsStyleWriting);
            }

            Assert.True(node.IsStyleWriting);
        }

        Assert.False(node.IsStyleWriting);

        // Two in a row each leave it as they found it.
        using (new Node.StyleWriteScope(node))
        {
            Assert.True(node.IsStyleWriting);
        }

        Assert.False(node.IsStyleWriting);
    }
}
