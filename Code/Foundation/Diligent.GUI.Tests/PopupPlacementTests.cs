using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Where a popup goes: the side it prefers, the flip when that side has no room, the shrink to
/// what room there is, the clamp into the bounds, and the logical sides read in the direction the
/// anchor is written in.
///
/// NOT PORTED FROM A BEEF SUITE. The Beef checks this through PopupTests, which builds a scene
/// and real menus and so sits inside the module's cycle; EventsTests calls PlacePopup but wants
/// fourteen other cluster types. The placement itself is pure geometry, which is where a flip or
/// a clamp goes wrong, so it is checked here directly.
public class PopupPlacementTests
{
    private static readonly Rect Screen = new Rect(0.0f, 0.0f, 800.0f, 600.0f);

    [Fact]
    public void BelowAndAlignedToTheAnchorsStartByDefault()
    {
        Rect anchor = new Rect(100.0f, 100.0f, 50.0f, 20.0f);
        PlacedPopup placed = PopupPlacing.PlacePopup(anchor, new Float2(200.0f, 100.0f), Screen,
            new PopupPlacement(), rightToLeft: false);

        Assert.Equal(PopupSide.Below, placed.Side);

        // Just under the anchor, its left edges lined up.
        Assert.Equal(120.0f, placed.Position.Y);
        Assert.Equal(100.0f, placed.Position.X);
        Assert.Equal(new Float2(200.0f, 100.0f), placed.Size);
    }

    [Fact]
    public void AGapSitsBetweenTheAnchorAndThePopup()
    {
        Rect anchor = new Rect(100.0f, 100.0f, 50.0f, 20.0f);
        PlacedPopup placed = PopupPlacing.PlacePopup(anchor, new Float2(200.0f, 100.0f), Screen,
            new PopupPlacement { Gap = 8.0f }, rightToLeft: false);

        Assert.Equal(128.0f, placed.Position.Y);
    }

    [Fact]
    public void ItFlipsToTheOtherSideWhenThatSideHasMoreRoom()
    {
        // Twenty pixels below the anchor and five hundred and sixty above it.
        Rect anchor = new Rect(100.0f, 560.0f, 50.0f, 20.0f);
        PlacedPopup placed = PopupPlacing.PlacePopup(anchor, new Float2(200.0f, 100.0f), Screen,
            new PopupPlacement(), rightToLeft: false);

        Assert.Equal(PopupSide.Above, placed.Side);

        // Its bottom edge against the anchor's top.
        Assert.Equal(460.0f, placed.Position.Y);
        Assert.Equal(100.0f, placed.Size.Y);
    }

    [Fact]
    public void WithNoRoomEitherSideItKeepsItsSideAndShrinksToWhatThereIs()
    {
        // Ninety pixels each side, and a popup wanting three hundred: a flip gains nothing, so it
        // stays below and the list it holds will scroll.
        Rect bounds = new Rect(0.0f, 0.0f, 800.0f, 200.0f);
        Rect anchor = new Rect(100.0f, 90.0f, 50.0f, 20.0f);
        PlacedPopup placed = PopupPlacing.PlacePopup(anchor, new Float2(200.0f, 300.0f), bounds,
            new PopupPlacement(), rightToLeft: false);

        Assert.Equal(PopupSide.Below, placed.Side);
        Assert.Equal(90.0f, placed.Size.Y);
        Assert.Equal(110.0f, placed.Position.Y);
    }

    [Fact]
    public void WithoutShrinkItKeepsItsSizeAndIsClampedInstead()
    {
        Rect bounds = new Rect(0.0f, 0.0f, 800.0f, 200.0f);
        Rect anchor = new Rect(100.0f, 90.0f, 50.0f, 20.0f);
        PlacedPopup placed = PopupPlacing.PlacePopup(anchor, new Float2(200.0f, 300.0f), bounds,
            new PopupPlacement { Shrink = false }, rightToLeft: false);

        // The size it asked for, and a popup longer than the room starts at the low edge.
        Assert.Equal(300.0f, placed.Size.Y);
        Assert.Equal(0.0f, placed.Position.Y);
    }

    [Fact]
    public void AlignmentAlongTheSideMirrorsInRightToLeft()
    {
        Rect anchor = new Rect(300.0f, 100.0f, 50.0f, 20.0f);
        Float2 size = new Float2(100.0f, 50.0f);

        // Start is the anchor's left edge reading left to right.
        PlacedPopup ltr = PopupPlacing.PlacePopup(anchor, size, Screen, new PopupPlacement(),
            rightToLeft: false);
        Assert.Equal(300.0f, ltr.Position.X);

        // And its right edge reading right to left, so the two line up on opposite edges.
        PlacedPopup rtl = PopupPlacing.PlacePopup(anchor, size, Screen, new PopupPlacement(),
            rightToLeft: true);
        Assert.Equal(250.0f, rtl.Position.X);
        Assert.Equal(anchor.Right, rtl.Position.X + size.X);
    }

    [Fact]
    public void CentreAlignmentIsTheSameBothDirections()
    {
        Rect anchor = new Rect(300.0f, 100.0f, 50.0f, 20.0f);
        Float2 size = new Float2(100.0f, 50.0f);
        PopupPlacement centred = new PopupPlacement { Align = PopupAlign.Center };

        PlacedPopup ltr = PopupPlacing.PlacePopup(anchor, size, Screen, centred,
            rightToLeft: false);
        PlacedPopup rtl = PopupPlacing.PlacePopup(anchor, size, Screen, centred,
            rightToLeft: true);

        Assert.Equal(275.0f, ltr.Position.X);
        Assert.Equal(ltr.Position.X, rtl.Position.X);
    }

    [Fact]
    public void TheInlineSidesAreLeftOrRightByDirection()
    {
        Rect anchor = new Rect(100.0f, 100.0f, 50.0f, 20.0f);
        Float2 size = new Float2(100.0f, 50.0f);
        PopupPlacement inlineEnd = new PopupPlacement { Side = PopupSide.InlineEnd };

        // The inline end is the right reading left to right: beyond the anchor's right edge.
        PlacedPopup ltr = PopupPlacing.PlacePopup(anchor, size, Screen, inlineEnd,
            rightToLeft: false);
        Assert.Equal(150.0f, ltr.Position.X);

        // And the left reading right to left: its right edge against the anchor's left.
        PlacedPopup rtl = PopupPlacing.PlacePopup(anchor, size, Screen, inlineEnd,
            rightToLeft: true);
        Assert.Equal(0.0f, rtl.Position.X);
        Assert.Equal(anchor.Left, rtl.Position.X + size.X);

        // Beside a side, the alignment runs down rather than across.
        Assert.Equal(100.0f, ltr.Position.Y);
    }

    [Fact]
    public void AShiftMovesItAlongItsLineAndTurnsRoundInRightToLeft()
    {
        Rect anchor = new Rect(300.0f, 100.0f, 50.0f, 20.0f);
        Float2 size = new Float2(100.0f, 50.0f);

        PlacedPopup ltr = PopupPlacing.PlacePopup(anchor, size, Screen,
            new PopupPlacement { Shift = 12.0f }, rightToLeft: false);
        Assert.Equal(312.0f, ltr.Position.X);

        PlacedPopup rtl = PopupPlacing.PlacePopup(anchor, size, Screen,
            new PopupPlacement { Shift = 12.0f }, rightToLeft: true);
        Assert.Equal(238.0f, rtl.Position.X);
    }

    [Fact]
    public void AtAPointItGoesBelowAndSlidesBackInFromTheEdges()
    {
        // A context menu where there is room: at the pointer.
        PlacedPopup room = PopupPlacing.PlaceAtPoint(new Float2(400.0f, 300.0f),
            new Float2(100.0f, 50.0f), Screen, rightToLeft: false);
        Assert.Equal(new Float2(400.0f, 300.0f), room.Position);
        Assert.Equal(PopupSide.Below, room.Side);

        // And in the far corner: above the pointer, and slid back inside the right edge.
        PlacedPopup corner = PopupPlacing.PlaceAtPoint(new Float2(780.0f, 580.0f),
            new Float2(100.0f, 50.0f), Screen, rightToLeft: false);
        Assert.Equal(PopupSide.Above, corner.Side);
        Assert.Equal(530.0f, corner.Position.Y);
        Assert.Equal(700.0f, corner.Position.X);
        Assert.Equal(Screen.Right, corner.Position.X + corner.Size.X);
    }

    [Fact]
    public void EverySideHasAnOpposite()
    {
        Assert.Equal(PopupSide.Above, PopupPlacing.OppositeSide(PopupSide.Below));
        Assert.Equal(PopupSide.Below, PopupPlacing.OppositeSide(PopupSide.Above));
        Assert.Equal(PopupSide.InlineStart, PopupPlacing.OppositeSide(PopupSide.InlineEnd));
        Assert.Equal(PopupSide.InlineEnd, PopupPlacing.OppositeSide(PopupSide.InlineStart));

        foreach (PopupSide side in new[]
        {
            PopupSide.Below, PopupSide.Above, PopupSide.InlineEnd, PopupSide.InlineStart,
        })
        {
            Assert.Equal(side, PopupPlacing.OppositeSide(PopupPlacing.OppositeSide(side)));
        }
    }
}

/// ModelIndex: the address of a cell in a model.
public class ModelIndexTests
{
    [Fact]
    public void AnIndexIsInvalidUntilItHasARow()
    {
        Assert.False(new ModelIndex().IsValid);
        Assert.Equal(-1, new ModelIndex().Row);
        Assert.Equal(-1, new ModelIndex().InternalId);

        Assert.True(ModelIndex.Make(0).IsValid);
        Assert.True(ModelIndex.Make(7, 2).IsValid);
        Assert.False(new ModelIndex(-1, 0, 0).IsValid);
        Assert.False(new ModelIndex(0, -1, 0).IsValid);
    }

    [Fact]
    public void MakeFillsTheColumnAndTreeIdentityItIsNotGiven()
    {
        ModelIndex plain = ModelIndex.Make(3);
        Assert.Equal(3, plain.Row);
        Assert.Equal(0, plain.Column);
        Assert.Equal(-1, plain.InternalId);

        ModelIndex inTree = ModelIndex.Make(3, 1, 42);
        Assert.Equal(42, inTree.InternalId);
        Assert.Equal(new ModelIndex(3, 1, 42), inTree);

        // The tree identity is part of the address: two cells at the same row and column under
        // different parents are different cells.
        Assert.NotEqual(ModelIndex.Make(3, 1, 42), ModelIndex.Make(3, 1, 43));
    }
}
