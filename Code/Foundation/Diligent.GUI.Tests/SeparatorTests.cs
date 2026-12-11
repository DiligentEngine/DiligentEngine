using Xunit;

namespace Diligent.GUI.Tests;

/// Separator and Spacer: oriented by their parent's flex direction; a separator's line stretched
/// across, as thick as its thickness; a spacer flexible or of a fixed size.
///
/// ALL THREE CASES OF THE BEEF SUITE.
public class SeparatorTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    /// A panel `w` by `h`, the last child of `parent`.
    private static Panel Fixed(Node parent, float w, float h)
    {
        Panel p = new Panel();
        p.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(w);
            s.Height = LayoutLength.Px(h);
        });

        parent.AddChild(p);
        return p;
    }

    [Fact]
    public void MarkupAndSheetsSetASeparatorsThicknessAndASpacersSize()
    {
        Node? tree = MarkupFixtures.Load(
            "<Panel flex-direction=\"row\"><Separator thickness=\"3\"/><Spacer size=\"8\"/></Panel>");

        Assert.NotNull(tree);
        Assert.Equal(2, tree.ChildCount);
        Assert.True(Near(((Separator)tree.GetChildAt(0)!).Thickness, 3.0f));
        Assert.True(Near(((Spacer)tree.GetChildAt(1)!).Space, 8.0f));
    }

    [Fact]
    public void InAColumnItLiesAcrossTheColumnInARowItStandsTheRowsHeight()
    {
        Bed column = new Bed(FlexDirection.Column);
        _ = Fixed(column.Line, 50.0f, 20.0f);
        Separator across = new Separator();
        column.Line.AddChild(across);
        column.Root.UpdateLayout();
        Assert.False(across.IsVertical);
        Assert.True(Near(across.Size.X, 200.0f));
        Assert.True(Near(across.Size.Y, 1.0f));

        Bed row = new Bed(FlexDirection.Row);
        _ = Fixed(row.Line, 50.0f, 20.0f);
        Separator up = new Separator
        {
            Thickness = 2.0f,
        };

        row.Line.AddChild(up);
        row.Root.UpdateLayout();
        Assert.True(up.IsVertical);
        Assert.True(Near(up.Size.X, 2.0f));

        // Stretched, though the row centres its items.
        Assert.True(Near(up.Size.Y, 100.0f));
    }

    [Fact]
    public void ASpacerFlexibleTakesTheRoomLeftSizedItHoldsItsLength()
    {
        Bed row = new Bed(FlexDirection.Row);
        _ = Fixed(row.Line, 40.0f, 20.0f);
        Spacer gap = new Spacer();
        row.Line.AddChild(gap);
        Panel last = Fixed(row.Line, 40.0f, 20.0f);
        row.Root.UpdateLayout();
        Assert.True(Near(gap.Size.X, 120.0f));

        // Pushed to the end.
        Assert.True(Near(last.Position.X, 160.0f));

        gap.Space = 12.0f;
        row.Root.UpdateLayout();
        Assert.True(Near(gap.Size.X, 12.0f));
        Assert.True(Near(last.Position.X, 52.0f));

        Bed column = new Bed(FlexDirection.Column);
        Spacer tall = new Spacer
        {
            Space = 30.0f,
        };

        column.Line.AddChild(tall);
        column.Root.UpdateLayout();
        Assert.True(Near(tall.Size.Y, 30.0f));
    }

    /// A root holding a 200 by 100 line of one direction, its items centred across.
    private sealed class Bed
    {
        public Bed(FlexDirection direction)
        {
            Root = SceneFixtures.NewScene(400.0f, 300.0f);
            Line = new Panel();

            Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
            Line.EditLayoutStyle(s =>
            {
                s.Direction = direction;
                s.Width = LayoutLength.Px(200.0f);
                s.Height = LayoutLength.Px(100.0f);
                s.AlignItems = Align.Center;
            });

            Root.AddChild(Line);
        }

        public SceneRoot Root { get; }

        public Panel Line { get; }
    }
}
