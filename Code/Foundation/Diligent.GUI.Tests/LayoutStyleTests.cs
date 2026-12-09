using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// What a node asks of layout: the lengths, the grid tracks, the constraints a container
/// measures with, the slot set that records what code pinned, and the record itself.
///
/// NOT PORTED FROM A BEEF SUITE, because the Beef had none for this file: its layout cases all
/// go through a node and a scene, which are inside the module's cycle and not ported yet. These
/// check the parts that answer on their own, and one of them stands in for a check the Beef got
/// from its compiler; see TheSlotNameTableCoversEverySlot.
public class LayoutStyleTests
{
    [Fact]
    public void ALengthResolvesAgainstItsBaseOrDeclinesTo()
    {
        Assert.Equal(12.0f, LayoutLength.Px(12.0f).Resolve(200.0f));

        // A percentage needs the container's length, and says so when it has none.
        Assert.Equal(50.0f, LayoutLength.Percent(25.0f).Resolve(200.0f));
        Assert.Null(LayoutLength.Percent(25.0f).Resolve(-1.0f));

        // A calc is its pixels plus its percentage of the base.
        Assert.Equal(60.0f, LayoutLength.Calc(10.0f, 25.0f).Resolve(200.0f));
        Assert.Null(LayoutLength.Calc(10.0f, 25.0f).Resolve(-1.0f));

        // Auto, the content sizes and none wait for layout, which knows the content.
        Assert.Null(new LayoutLength().Resolve(200.0f));
        Assert.True(new LayoutLength().IsAuto);
        Assert.Null(LayoutLength.None().Resolve(200.0f));
        Assert.Null(new LayoutLength(LayoutLengthKind.MinContent, 0.0f).Resolve(200.0f));
    }

    [Fact]
    public void LengthsAndTracksCompareByValue()
    {
        Assert.Equal(LayoutLength.Px(4.0f), LayoutLength.Px(4.0f));
        Assert.NotEqual(LayoutLength.Px(4.0f), LayoutLength.Percent(4.0f));
        Assert.NotEqual(LayoutLength.Calc(1.0f, 2.0f), LayoutLength.Calc(1.0f, 3.0f));

        // A fixed track is the same length both ways; a flex one is a share and no length.
        GridTrack fixedTrack = GridTrack.Fixed(120.0f);
        Assert.Equal(LayoutLength.Px(120.0f), fixedTrack.Min);
        Assert.Equal(LayoutLength.Px(120.0f), fixedTrack.Max);
        Assert.Equal(0.0f, fixedTrack.Fr);

        GridTrack flex = GridTrack.Flex(1.0f);
        Assert.True(flex.Min.IsAuto);
        Assert.Equal(1.0f, flex.Fr);
        Assert.NotEqual(fixedTrack, flex);

        Assert.Equal(new GridPlacement(2, 3), new GridPlacement(2, 3));
        Assert.NotEqual(new GridPlacement(2, 3), new GridPlacement(2, 1));

        // A placement spans one track until told otherwise.
        Assert.Equal(1, new GridPlacement().Span);
    }

    [Fact]
    public void ConstraintsAreUnboundedUntilAContainerBoundsThem()
    {
        LayoutConstraints open = new LayoutConstraints();
        Assert.True(LayoutConstraints.IsUnbounded(open.Max.X));
        Assert.True(LayoutConstraints.IsUnbounded(open.Max.Y));
        Assert.False(LayoutConstraints.IsUnbounded(1.0e28f));
        Assert.False(open.ExactWidth);

        // A percentage base below zero means the container does not know its own size yet.
        Assert.Equal(-1.0f, open.PercentBase.X);

        // Tight fixes both axes at one size, which even a size the child's style gives takes.
        LayoutConstraints tight = LayoutConstraints.Tight(new Float2(80.0f, 20.0f),
            new Float2(300.0f, 200.0f));
        Assert.Equal(tight.Min, tight.Max);
        Assert.True(tight.ExactWidth);
        Assert.True(tight.ExactHeight);
        Assert.Equal(300.0f, tight.PercentBase.X);
        Assert.NotEqual(open, tight);
    }

    [Fact]
    public void ASlotSetHoldsSlotsPast64()
    {
        // The reason the set is two words rather than one: the slots outgrew a single word, and a
        // set that silently dropped the ones past 64 would lose every text and font slot.
        Assert.True((int)StyleSlot.SlotCount > 64);

        StyleSlotSet width = StyleSlots.SlotBit(StyleSlot.SlotWidth);
        StyleSlotSet aspect = StyleSlots.SlotBit(StyleSlot.SlotAspectRatio);
        Assert.True((int)StyleSlot.SlotAspectRatio >= 64, "a slot in the second word");

        Assert.True(width.Has(StyleSlot.SlotWidth));
        Assert.False(width.Has(StyleSlot.SlotHeight));
        Assert.True(aspect.Has(StyleSlot.SlotAspectRatio));
        Assert.False(aspect.Has(StyleSlot.SlotWidth));

        StyleSlotSet both = width | aspect;
        Assert.True(both.Has(StyleSlot.SlotWidth));
        Assert.True(both.Has(StyleSlot.SlotAspectRatio));
        Assert.True(both.Any);
        Assert.Equal(width, both & width);
        Assert.False((both & StyleSlots.SlotBit(StyleSlot.SlotHeight)).Any);
        Assert.False(new StyleSlotSet().Any);

        // Complement: everything the set does not hold.
        Assert.False((~both).Has(StyleSlot.SlotWidth));
        Assert.True((~both).Has(StyleSlot.SlotHeight));
    }

    /// The Beef sized its name table by the slot count, so ITS COMPILER refused a slot without a
    /// name. A C# array carries no such bound, and a slot added without a name would instead
    /// throw when something asked for it, which could be a long way from the change that caused
    /// it. This test is that check, moved from the compiler to the suite.
    [Fact]
    public void TheSlotNameTableCoversEverySlot()
    {
        for (StyleSlot slot = 0; slot < StyleSlot.SlotCount; slot++)
        {
            string name = StyleSlots.StyleSlotProperty(slot);
            Assert.False(string.IsNullOrEmpty(name), $"{slot} has no property name");
        }

        Assert.Equal("width", StyleSlots.StyleSlotProperty(StyleSlot.SlotWidth));
        Assert.Equal("aspect-ratio", StyleSlots.StyleSlotProperty(StyleSlot.SlotAspectRatio));
        Assert.Equal("grid-template-columns",
            StyleSlots.StyleSlotProperty(StyleSlot.SlotGridTemplateColumns));
    }

    [Fact]
    public void ARecordStartsAsAFlexColumnThatFillsItsContainer()
    {
        LayoutStyle style = new LayoutStyle();
        Assert.Equal(Display.Flex, style.Kind);
        Assert.Equal(FlexDirection.Column, style.Direction);
        Assert.Equal(Align.Stretch, style.AlignItems);
        Assert.Equal(Position.Static, style.Placement);

        // The GUI's default, not CSS's: width and height include the padding and border.
        Assert.Equal(BoxSizing.BorderBox, style.Sizing);

        // A max with no bound, where a min is auto.
        Assert.Equal(LayoutLengthKind.None, style.MaxWidth.Kind);
        Assert.True(style.MinWidth.IsAuto);
        Assert.Equal(1.0f, style.Shrink);
        Assert.Equal(0.0f, style.Grow);
        Assert.Equal(-1, style.ColumnsRepeatAt);
        Assert.Empty(style.Columns);
    }

    [Fact]
    public void SetCopiesTheTrackListsRatherThanSharingThem()
    {
        LayoutStyle source = new LayoutStyle
        {
            Width = LayoutLength.Px(200.0f),
            Kind = Display.Grid,
            ColumnsRepeatAt = 1,
            ColumnsRepeatSize = 2,
        };

        source.Columns.Add(GridTrack.Fixed(40.0f));
        source.Rows.Add(GridTrack.Flex(1.0f));

        LayoutStyle copy = new LayoutStyle();
        copy.Set(source);
        Assert.Equal(LayoutLength.Px(200.0f), copy.Width);
        Assert.Equal(Display.Grid, copy.Kind);
        Assert.Equal(1, copy.ColumnsRepeatAt);
        Assert.Single(copy.Columns);
        Assert.Equal(GridTrack.Fixed(40.0f), copy.Columns[0]);
        Assert.Single(copy.Rows);

        // This is the whole reason the record is a class: a struct copy would share the lists.
        source.Columns.Add(GridTrack.Fixed(80.0f));
        Assert.Single(copy.Columns);

        // Set on itself leaves it be rather than clearing its own lists mid copy.
        copy.Set(copy);
        Assert.Single(copy.Columns);
    }

    [Fact]
    public void ChangedSlotsNamesEveryPropertyThatDiffers()
    {
        LayoutStyle a = new LayoutStyle();
        LayoutStyle b = new LayoutStyle();
        Assert.False(LayoutStyle.ChangedSlots(a, b).Any);

        b.Width = LayoutLength.Px(10.0f);
        b.Kind = Display.Grid;
        StyleSlotSet changed = LayoutStyle.ChangedSlots(a, b);
        Assert.True(changed.Has(StyleSlot.SlotWidth));
        Assert.True(changed.Has(StyleSlot.SlotDisplay));
        Assert.False(changed.Has(StyleSlot.SlotHeight));

        // The margin is four properties in one field, so each side answers for itself.
        LayoutStyle c = new LayoutStyle();
        LayoutStyle d = new LayoutStyle
        {
            Margin = new Thickness(0.0f, 4.0f, 0.0f, 0.0f),
        };

        StyleSlotSet margins = LayoutStyle.ChangedSlots(c, d);
        Assert.True(margins.Has(StyleSlot.SlotMarginTop));
        Assert.False(margins.Has(StyleSlot.SlotMarginLeft));

        // A percentage margin is the same property as the pixel one beside it.
        LayoutStyle e = new LayoutStyle
        {
            MarginPercent = new Thickness(5.0f, 0.0f, 0.0f, 0.0f),
        };

        Assert.True(LayoutStyle.ChangedSlots(c, e).Has(StyleSlot.SlotMarginLeft));

        // So is a gap's percentage.
        LayoutStyle f = new LayoutStyle
        {
            RowGapPercent = 2.0f,
        };

        Assert.True(LayoutStyle.ChangedSlots(c, f).Has(StyleSlot.SlotRowGap));

        // A repeat that moved is a change to the template, though the tracks are the same.
        LayoutStyle g = new LayoutStyle();
        g.Columns.Add(GridTrack.Flex(1.0f));
        LayoutStyle h = new LayoutStyle
        {
            ColumnsRepeatAt = 0,
            ColumnsRepeatSize = 1,
        };

        h.Columns.Add(GridTrack.Flex(1.0f));
        Assert.True(LayoutStyle.ChangedSlots(g, h).Has(StyleSlot.SlotGridTemplateColumns));

        // And a track list of a different length is too.
        LayoutStyle i = new LayoutStyle();
        Assert.True(LayoutStyle.ChangedSlots(g, i).Has(StyleSlot.SlotGridTemplateColumns));
    }
}
