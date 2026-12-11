using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Fonts;
using Xunit;

namespace Diligent.GUI.Tests;

/// A UINode that counts what it is told: its text style changing, and a part's style.
internal sealed class TellingNode : UINode
{
    public int TextChanges { get; set; }

    public int PartChanges { get; set; }

    public string LastPart { get; set; } = string.Empty;

    protected override void OnTextStyleChange() => TextChanges++;

    protected override void OnPartStyleChange(ReadOnlySpan<char> part)
    {
        PartChanges++;
        LastPart = part.ToString();
    }
}

/// A widget that may be its focus group's current member (a checked radio).
internal sealed class GroupMember : UIWidget
{
    public bool Current { get; set; }

    public override bool IsCurrentInGroup => Current;
}

/// A widget reporting a state of its own.
internal sealed class CheckedWidget : UIWidget
{
    public override uint WidgetStateFlags => WidgetStates.Checked;
}

/// A bridge that keeps what it is sent.
internal sealed class RecordingBridge : IAccessibilityBridge
{
    public List<AccessTreeUpdate> Updates { get; } = [];

    public List<string> Spoken { get; } = [];

    public bool IsListening => true;

    public void Update(AccessTreeUpdate update)
    {
        AccessTreeUpdate copy = new AccessTreeUpdate();
        copy.Set(update);
        Updates.Add(copy);
    }

    public void Announce(ReadOnlySpan<char> text, AnnouncePriority priority) =>
        Spoken.Add(text.ToString());
}

/// What the widget base does beyond the ported tests: classes, ids and their restyles, the widget
/// states, the text style and its pins, inline styles, the animated layer, part styles, drag and
/// drop from markup's properties, the reflected UINode and UIWidget tables, directional
/// navigation's scores, scopes and entries, and the accessibility model's types.
///
/// ALL THIRTY THREE CASES OF THE BEEF SUITE.
public class WidgetBaseTests
{
    /// A focusable widget at (x, y), `w` by `h`, id `id`, the last child of `parent`.
    private static UIWidget Cell(Node parent, string id, float x, float y, float w = 40.0f,
        float h = 20.0f)
    {
        UIWidget cell = new UIWidget
        {
            Id = id,
            TabFocusable = true,
            Position = new Float2(x, y),
            Size = new Float2(w, h),
        };

        parent.AddChild(cell);
        return cell;
    }

    /// A widget that takes no focus at (x, y), `w` by `h`, the last child of `parent`.
    private static UIWidget Area(Node parent, float x, float y, float w, float h)
    {
        UIWidget area = new UIWidget
        {
            Position = new Float2(x, y),
            Size = new Float2(w, h),
        };

        parent.AddChild(area);
        return area;
    }

    private static string NameOf(Node node)
    {
        StringBuilder text = new StringBuilder();
        node.DebugName(text);
        return text.ToString();
    }

    // === CSS identity ===

    [Fact]
    public void ClassesAndIdsRestyleOnlyWhenTheyChange()
    {
        UIWidget w = new UIWidget();
        w.ClearStyleDirty();
        w.AddClass("primary");

        // The selectors it matches change.
        Assert.True(w.IsStyleDirty && w.IsStyleSubtreeDirty);
        w.ClearStyleDirty();

        // There already, no class, and absent.
        w.AddClass("primary");
        w.AddClass("");
        w.RemoveClass("absent");
        Assert.False(w.IsStyleDirty);
        w.RemoveClass("primary");
        Assert.True(w.IsStyleDirty && w.IsStyleSubtreeDirty);
        w.ClearStyleDirty();
        w.Id = "ok";
        Assert.True(w.IsStyleDirty && w.IsStyleSubtreeDirty);
        w.AddClass("a");
        w.AddClass("b");
        Assert.Equal(2, w.Classes.Count);
        Assert.Equal("a", w.Classes[0]);
        Assert.Equal("b", w.Classes[1]);
    }

    [Fact]
    public void AWidgetsDebugNameIsItsTypeAndItsId()
    {
        UIWidget w = new UIWidget();
        Assert.Equal("UIWidget", NameOf(w));
        w.Id = "ok";
        Assert.Equal("UIWidget #ok", NameOf(w));
    }

    [Fact]
    public void AWidgetsPlaceAmongItsParentsWidgetsCountsWidgetsOnly()
    {
        UIWidget lone = new UIWidget();
        lone.PositionAmongWidgets(out int position, out int count);
        Assert.Equal(1, position);
        Assert.Equal(1, count);

        Node parent = new Node();

        // Not a widget.
        _ = NodeFixtures.Box(parent);
        UIWidget a = Area(parent, 0.0f, 0.0f, 1.0f, 1.0f);
        _ = NodeFixtures.Box(parent);
        UIWidget b = Area(parent, 0.0f, 0.0f, 1.0f, 1.0f);
        a.PositionAmongWidgets(out position, out count);
        Assert.Equal(1, position);
        Assert.Equal(2, count);
        b.PositionAmongWidgets(out position, out count);
        Assert.Equal(2, position);
        Assert.Equal(2, count);

        // The children changed: numbered again.
        UIWidget c = Area(parent, 0.0f, 0.0f, 1.0f, 1.0f);
        b.PositionAmongWidgets(out position, out count);
        Assert.Equal(2, position);
        Assert.Equal(3, count);
        c.PositionAmongWidgets(out position, out count);
        Assert.Equal(3, position);
        Assert.Equal(3, count);
        parent.SetChildIndex(c, 0);
        a.PositionAmongWidgets(out position, out count);
        Assert.Equal(2, position);
        Assert.Equal(3, count);
    }

    // === States ===

    [Fact]
    public void WidgetStatesAreOneBitEachAndNoneByDefault()
    {
        Assert.Equal(0u, WidgetStates.None);
        Assert.Equal(1u, WidgetStates.Checked);
        Assert.Equal(2u, WidgetStates.Indeterminate);
        Assert.Equal(4u, WidgetStates.Editable);
        Assert.Equal(8u, WidgetStates.PlaceholderShown);
        Assert.Equal(16u, WidgetStates.Selected);
        UIWidget plain = new UIWidget();
        Assert.Equal(WidgetStates.None, plain.WidgetStateFlags);
        CheckedWidget checkedOne = new CheckedWidget();
        UIWidget asWidget = checkedOne;
        Assert.Equal(WidgetStates.Checked, asWidget.WidgetStateFlags);
    }

    [Fact]
    public void ATooltipAndItsInteractivityAnswerThroughNode()
    {
        UIWidget w = new UIWidget();
        Node asNode = w;
        Assert.Empty(asNode.TooltipText);
        Assert.False(asNode.IsTooltipInteractive);
        w.Tooltip = "Saves the file";
        w.TooltipInteractive = true;
        Assert.Equal("Saves the file", asNode.TooltipText);
        Assert.True(asNode.IsTooltipInteractive);
    }

    [Fact]
    public void AccessibilityOverridesMarkTheNodeForTheNextUpdate()
    {
        UIWidget w = new UIWidget();
        w.ClearAccessDirty();
        w.AccessRoleName = "button";
        Assert.True(w.IsAccessDirty);
        w.ClearAccessDirty();
        w.AccessLabel = "Close";
        Assert.True(w.IsAccessDirty);
        w.ClearAccessDirty();
        w.AccessLabelledBy = "title";
        Assert.True(w.IsAccessDirty);
        w.ClearAccessDirty();
        w.AccessDescribedBy = "hint";
        Assert.True(w.IsAccessDirty);
        w.ClearAccessDirty();
        w.AccessControls = "panel";
        Assert.True(w.IsAccessDirty);
        w.ClearAccessDirty();
        w.AccessHidden = true;
        Assert.True(w.IsAccessDirty && w.AccessHidden);
        Assert.Equal("button", w.AccessRoleName);
        Assert.Equal("Close", w.AccessLabel);
        Assert.Equal("panel", w.AccessControls);
    }

    // === Drag and drop in markup ===

    [Fact]
    public void TheDragModeReadsAsItsNameAndBlockOwnsThePress()
    {
        UIWidget w = new UIWidget();
        Assert.Equal("auto", w.DragModeName);
        Assert.False(w.OwnsPressDrag(new Float2(1.0f, 1.0f)));
        w.DragModeName = "  block ";
        Assert.Equal("block", w.DragModeName);
        Assert.True(w.OwnsPressDrag(new Float2(1.0f, 1.0f)));
        w.DragModeName = "none";
        Assert.Equal("none", w.DragModeName);
        Assert.False(w.OwnsPressDrag(new Float2(1.0f, 1.0f)));

        // Not a mode: auto.
        w.DragModeName = "sideways";
        Assert.Equal("auto", w.DragModeName);
    }

    [Fact]
    public void AWidgetWithADragTypeDragsItsValueAndLabel()
    {
        UIWidget w = new UIWidget();
        DragRequest none = new DragRequest();

        // No type: the press passes up.
        Assert.False(w.HandleDragRequested(none));

        w.DragType = "card";
        w.DragValue = "7";
        DragRequest byValue = new DragRequest();
        Assert.True(w.HandleDragRequested(byValue));
        Assert.Equal("card", byValue.Payload.Type);
        Assert.Equal("7", byValue.Payload.Value as string);

        // No label: the value.
        Assert.Equal("7", byValue.Payload.Label);

        w.DragLabel = "Seven";
        DragRequest labelled = new DragRequest();
        Assert.True(w.HandleDragRequested(labelled));
        Assert.Equal("Seven", labelled.Payload.Label);

        w.DragModeName = "none";
        Assert.False(w.HandleDragRequested(new DragRequest()));
        w.DragModeName = "block";
        Assert.False(w.HandleDragRequested(new DragRequest()));
    }

    [Fact]
    public void ADropReasonTakesTheDropAndSaysWhy()
    {
        UIWidget w = new UIWidget
        {
            DropTypes = "card",
            DropReason = "Move it here",
        };

        DragPayload payload = new DragPayload();
        payload.Type = "card";
        DropQuery query = new DropQuery(payload);
        w.HandleDragQuery(query);

        // The source's preferred effect.
        Assert.Equal(DropEffect.Move, query.Effect);
        Assert.Equal("Move it here", query.Reason);

        DragPayload other = new DragPayload();
        other.Type = "photo";
        DropQuery refused = new DropQuery(other);
        w.HandleDragQuery(refused);
        Assert.Equal(DropEffect.None, refused.Effect);
        Assert.Empty(refused.Reason);

        w.DropReason = "";
        DropQuery silent = new DropQuery(payload);
        w.HandleDragQuery(silent);

        // Its drop types still take it.
        Assert.Equal(DropEffect.Move, silent.Effect);
        Assert.Empty(silent.Reason);
    }

    [Fact]
    public void AContextMenusIdIsKept()
    {
        UIWidget w = new UIWidget();
        Assert.Empty(w.ContextMenuId);
        w.ContextMenuId = "edit-menu";
        Assert.Equal("edit-menu", w.ContextMenuId);

        // The same again.
        w.ContextMenuId = "edit-menu";
        Assert.Equal("edit-menu", w.ContextMenuId);
    }

    // === Reflection ===

    [Fact]
    public void UINodeAndUIWidgetReflectTheirPropertiesUnderTheirCssNames()
    {
        GuiTypeInfo widgetType = UIWidget.StaticGuiType;
        Assert.Equal("UIWidget", widgetType.Tag);
        Assert.Same(UINode.StaticGuiType, widgetType.Base);
        Assert.Equal("UINode", UINode.StaticGuiType.Tag);
        Assert.Same(Node.StaticGuiType, UINode.StaticGuiType.Base);
        Assert.Empty(UINode.StaticGuiType.OwnProperties);
        Assert.False(widgetType.CanCreate);
        Assert.False(UINode.StaticGuiType.CanCreate);
        Assert.Same(widgetType, MarkupChildHost.StaticGuiType.Base);
        Assert.Equal(15, widgetType.OwnProperties.Count);

        UIWidget w = new UIWidget();
        Node asNode = w;
        Assert.Same(widgetType, asNode.GuiType);

        string[] cssNames =
        [
            "tooltip", "tooltip-interactive", "role", "aria-label", "aria-labelledby",
            "aria-describedby", "aria-controls", "aria-hidden", "context-menu", "drag-type",
            "drag-value", "drag-label", "drag", "drop-reason",
        ];

        foreach (string css in cssNames)
        {
            GuiPropertyInfo? property = widgetType.FindCss(css);
            Assert.True(property != null, $"{css} is reflected");
            Assert.Empty(property!.Access);
            Assert.True(property.CanWrite);
            Assert.True(
                property.IsTranslatable == ((css == "tooltip") || (css == "aria-label")),
                $"{css}'s translatable flag");
        }

        GuiPropertyInfo? id = widgetType.Find("id");

        // A sheet sets no id.
        Assert.NotNull(id);
        Assert.Empty(id.Css);
        Assert.Equal(typeof(bool), widgetType.FindCss("aria-hidden")!.ValueType);

        // Node's, through the chain.
        Assert.NotNull(widgetType.FindCss("nav-up"));

        Assert.True(id.Set(w, "ok"));
        Assert.Equal("ok", w.Id);
        Assert.True(widgetType.FindCss("aria-labelledby")!.Set(w, "title"));
        Assert.Equal("title", w.AccessLabelledBy);
        Assert.True(widgetType.FindCss("drag")!.Set(w, "block"));
        Assert.Equal("block", w.DragModeName);
        Assert.True(widgetType.FindCss("tooltip-interactive")!.Set(w, true));
        Assert.True(w.TooltipInteractive);
        Assert.True(widgetType.FindCss("aria-hidden")!.Set(w, true));
        Assert.True(w.AccessHidden);
        w.Tooltip = "Saves";
        Assert.Equal("Saves", widgetType.FindCss("tooltip")!.Get(w) as string);
    }

    // === Text style ===

    [Fact]
    public void ATextPropertyFromCodePinsItAndTellsTheNodeOnce()
    {
        TellingNode n = new TellingNode();
        n.ClearStyleDirty();
        n.TextColor = new Color(1.0f, 0.0f, 0.0f);
        Assert.True(n.IsStylePinned(StyleSlot.SlotColor));
        Assert.Equal(1, n.TextChanges);

        // What the subtree inherits changed.
        Assert.True(n.IsStyleDirty && n.IsStyleSubtreeDirty);

        // The same.
        n.TextColor = new Color(1.0f, 0.0f, 0.0f);
        Assert.Equal(1, n.TextChanges);

        n.SetTextAlignment(TextHAlign.Center, TextVAlign.Middle);
        Assert.Equal(TextHAlign.Center, n.TextAlignH);
        Assert.Equal(TextVAlign.Middle, n.TextAlignV);
        Assert.True(n.IsStylePinned(StyleSlot.SlotTextAlign));
        Assert.True(n.IsStylePinned(StyleSlot.SlotVerticalAlign));

        // A node's own: one line.
        Assert.Equal(TextWhiteSpace.NoWrap, n.WhiteSpace);
        n.WhiteSpace = TextWhiteSpace.PreWrap;
        Assert.Equal(TextWhiteSpace.PreWrap, n.GetTextStyle().WhiteSpace);
        Assert.True(n.IsStylePinned(StyleSlot.SlotWhiteSpace));
        n.SetLineHeight(-3.0f);

        // Never below 0: normal, as it was, so no change.
        Assert.Equal(0.0f, n.GetTextStyle().LineHeight);
        Assert.Equal(3, n.TextChanges);
        n.SetLineHeight(1.5f, true);
        Assert.True(n.GetTextStyle().LineHeightFactor);
        Assert.True(n.IsStylePinned(StyleSlot.SlotLineHeight));
        n.SetLetterSpacing(2.0f);
        Assert.Equal(2.0f, n.GetTextStyle().LetterSpacing);
        Assert.True(n.IsStylePinned(StyleSlot.SlotLetterSpacing));
        n.SetBreakWords(true);
        Assert.True(n.GetTextStyle().BreakWords);
        Assert.True(n.IsStylePinned(StyleSlot.SlotOverflowWrap));
        n.SetFontItalic(true);
        Assert.True(n.GetTextStyle().Selection.Italic);
        Assert.True(n.IsStylePinned(StyleSlot.SlotFontStyle));
        n.SetFontWeight(0);
        Assert.Equal(1, n.GetTextStyle().Selection.Weight);
        n.SetFontWeight(5000);
        Assert.Equal(1000, n.GetTextStyle().Selection.Weight);
        n.SetFontWeight(700);
        Assert.Equal(700, n.GetTextStyle().Selection.Weight);
        Assert.True(n.IsStylePinned(StyleSlot.SlotFontWeight));
        Assert.Equal(10, n.TextChanges);
    }

    [Fact]
    public void ASheetsTextStyleWritesWithoutPinsOrARestyle()
    {
        TellingNode n = new TellingNode();
        n.ClearStyleDirty();
        UINode.TextStyle style = new UINode.TextStyle();
        style.Set(n.GetTextStyle());
        style.TextColor = new Color(0.0f, 1.0f, 0.0f);
        style.FontFamily = "Roboto";
        using (new Node.StyleWriteScope(n))
        {
            n.ApplyTextStyle(style);
        }

        Assert.Equal(1, n.TextChanges);
        Assert.Equal(new Color(0.0f, 1.0f, 0.0f), n.TextColor);
        Assert.Equal("Roboto", n.GetTextStyle().FontFamily);

        // A copy.
        Assert.NotSame(style, n.GetTextStyle());
        Assert.False(n.IsStylePinned(StyleSlot.SlotColor));
        Assert.False(n.IsStyleDirty);

        // The same.
        n.ApplyTextStyle(style);
        Assert.Equal(1, n.TextChanges);
    }

    [Fact]
    public void ATextStylesLineHeightIsPixelsOrAMultipleOfItsFontSize()
    {
        UINode.TextStyle style = new UINode.TextStyle
        {
            FontSize = 20.0f,
            LineHeight = 1.5f,
        };

        Assert.Equal(1.5f, style.LineHeightPixels);
        style.LineHeightFactor = true;
        Assert.Equal(30.0f, style.LineHeightPixels);

        UINode.TextStyle copy = new UINode.TextStyle();
        Assert.False(copy.Equals(style));
        copy.Set(style);
        Assert.True(copy.Equals(style));
        copy.Selection.Weight = 700;

        // Deep.
        Assert.False(copy.Equals(style));
        Assert.Equal(400, style.Selection.Weight);
    }

    [Fact]
    public void TheUnstyledTextIsCapturedOnce()
    {
        UINode n = new UINode
        {
            TextColor = new Color(1.0f, 0.0f, 0.0f),
        };

        Assert.Equal(new Color(1.0f, 0.0f, 0.0f), n.CaptureUnstyledText().TextColor);
        n.TextColor = new Color(0.0f, 0.0f, 1.0f);

        // The first.
        Assert.Equal(new Color(1.0f, 0.0f, 0.0f), n.CaptureUnstyledText().TextColor);
    }

    [Fact]
    public void ASharedTextStyleGivesTheFontAndColourWithoutPins()
    {
        UINode parent = new UINode
        {
            TextColor = new Color(1.0f, 0.0f, 0.0f),
        };

        parent.SetFontWeight(700);
        TellingNode part = new TellingNode();
        parent.ShareTextStyle(part);
        Assert.Equal(new Color(1.0f, 0.0f, 0.0f), part.TextColor);
        Assert.Equal(700, part.GetTextStyle().Selection.Weight);
        Assert.False(part.IsStylePinned(StyleSlot.SlotColor));
        Assert.False(part.IsStyleWriting);
        Assert.Equal(1, part.TextChanges);

        UINode uncoloured = new UINode();
        parent.ShareTextStyle(uncoloured, false);
        Assert.Equal(Color.White, uncoloured.TextColor);
        Assert.Equal(700, uncoloured.GetTextStyle().Selection.Weight);
    }

    [Fact]
    public void ItsTextIsToldWhenTheWayItRunsChanges()
    {
        Node root = new Node();
        TellingNode n = new TellingNode();
        root.AddChild(n);

        // Left to right, as it was.
        n.OnDirectionChange();
        Assert.Equal(0, n.TextChanges);
        root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        Assert.Equal(1, n.TextChanges);
        Assert.Equal(
            new ParagraphDirection(TextDirection.RightToLeft, false),
            n.TextDirectionFor());

        // Told again, running the same way.
        n.OnDirectionChange();
        Assert.Equal(1, n.TextChanges);
        n.SetLayoutDirection(Node.LayoutDirection.Auto);

        // Each paragraph as it reads; none, as it runs.
        Assert.Equal(new ParagraphDirection(TextDirection.Auto, true), n.TextDirectionFor());
        Assert.Equal(2, n.TextChanges);
    }

    // === Inline style, motion and parts ===

    [Fact]
    public void AnInlineDeclarationReplacesOneOfItsNameAndRestylesOnlyOnAChange()
    {
        UINode n = new UINode();
        n.ClearStyleDirty();
        n.SetInlineStyle("width", "10px");
        Assert.Single(n.InlineStyle);
        Assert.True(n.IsStyleDirty);
        Assert.False(n.IsStyleSubtreeDirty);
        n.ClearStyleDirty();
        n.SetInlineStyle("width", "10px");
        Assert.False(n.IsStyleDirty);
        n.SetInlineStyle("width", "20px");
        Assert.True(n.IsStyleDirty);
        Assert.Single(n.InlineStyle);
        Assert.Equal("20px", n.InlineStyle[0].Value);
        n.SetInlineStyle("opacity", "0.5");
        Assert.Equal(2, n.InlineStyle.Count);
        n.RemoveInlineStyle("width");
        Assert.Single(n.InlineStyle);
        Assert.Equal("opacity", n.InlineStyle[0].Name);
        n.ClearStyleDirty();
        n.RemoveInlineStyle("width");
        Assert.False(n.IsStyleDirty);
    }

    [Fact]
    public void TheAnimatedLayerKeepsOneValuePerProperty()
    {
        UINode n = new UINode();
        Assert.False(n.HasMotion);
        MotionValue value = new MotionValue
        {
            Property = "opacity",
        };

        value.To.Number = 0.5f;
        n.ClearStyleDirty();
        MotionValue stored = n.SetMotion(value);

        // A copy.
        Assert.NotSame(value, stored);

        // Applied again, not resolved anew.
        Assert.True(n.IsStyleMotionDirty);
        Assert.False(n.IsStyleDirty);
        Assert.True(n.HasMotion);
        Assert.Same(stored, n.FindMotion("opacity"));
        Assert.Equal(0.5f, stored.To.Number);
        value.Progress = 0.25f;

        // Replaced in place.
        Assert.Same(stored, n.SetMotion(value));
        Assert.Equal(0.25f, stored.Progress);
        Assert.Single(n.MotionValues);
        Assert.Null(n.FindMotion("width"));
        Assert.True(n.RemoveMotion("opacity"));
        Assert.False(n.RemoveMotion("opacity"));
        Assert.False(n.HasMotion);
    }

    [Fact]
    public void APartsStyleIsKeptByNameAndTheNodeIsToldAndRedrawn()
    {
        TellingNode n = new TellingNode();
        n.ClearNeedsRedraw();
        PartStyle style = new PartStyle
        {
            Opacity = 0.5f,
        };

        n.SetPartStyle("thumb", style);
        Assert.Equal(1, n.PartChanges);
        Assert.Equal("thumb", n.LastPart);
        Assert.True(n.NeedsRedraw);

        // Replaced.
        n.SetPartStyle("thumb", style);
        Assert.Equal(2, n.PartChanges);
        n.SetPartStyle("track", style);
        Assert.Equal(3, n.PartChanges);
        Assert.Equal("track", n.LastPart);
        List<string> parts = [];
        n.CollectStyleParts(parts);

        // A plain node paints none of its own.
        Assert.Empty(parts);
        Assert.False(n.SetMarkupAttribute("prefix", "$"));
        Assert.False(n.SetMarkupTemplate("row", "<Label/>"));
    }

    [Fact]
    public void AMarkupChildHostHandsEachChildOnAndIsNotDisplayed()
    {
        Node target = new Node();
        MarkupChildHost host = new MarkupChildHost(node =>
        {
            while (node.ChildCount != 0)
            {
                target.AddChild(node.GetChildAt(0)!);
            }
        });

        Assert.False(host.Displayed);
        Node item = new Node();
        host.AddChild(item);
        Assert.Equal(0, host.ChildCount);
        Assert.Equal(1, target.ChildCount);
        Assert.Same(target, item.Parent);
    }

    // === Directional navigation ===

    [Fact]
    public void AnOverlappingNeighbourBeatsADiagonallyNearerOneAndTheTraceSaysWhy()
    {
        GuiRoot root = new GuiRoot
        {
            Size = new Float2(400.0f, 400.0f),
        };

        UIWidget from = Cell(root, "from", 100.0f, 100.0f);

        // Nearer, but off the row.
        UIWidget diagonal = Cell(root, "diagonal", 150.0f, 130.0f);

        // Farther, on the row.
        UIWidget row = Cell(root, "row", 260.0f, 100.0f);
        _ = Cell(root, "behind", 20.0f, 100.0f);
        NavTrace trace = new NavTrace();
        Assert.Same(row, Navigation.PickInDirection(
            root, from, from.ScreenBounds, NavDirection.Right, trace));

        // Not the focused widget itself.
        Assert.Equal(3, trace.Candidates.Count);
        Assert.Equal("UIWidget #diagonal", trace.Candidates[0].Name);
        Assert.Equal(NavVerdict.Beaten, trace.Candidates[0].Verdict);

        // Along 10, 10 apart across.
        Assert.Equal(NavTrace.NoOverlapTier + 10.0f + 20.0f, trace.Candidates[0].Score);
        Assert.Equal(NavVerdict.Chosen, trace.Candidates[1].Verdict);
        Assert.Equal(120.0f, trace.Candidates[1].Score);
        Assert.Equal(new Rect(260.0f, 100.0f, 40.0f, 20.0f), trace.Candidates[1].Bounds);
        Assert.Equal(NavVerdict.Behind, trace.Candidates[2].Verdict);
        Assert.True(trace.Candidates[2].Score < 0.0f);

        // Irregular: with nothing on the row, the nearest beyond wins.
        row.Visible = false;
        Assert.Same(diagonal, Navigation.NavigateFrom(root, from, NavDirection.Right, trace));
        Assert.True(trace.Any);
        Assert.Equal(NavDirection.Right, trace.Direction);
        Assert.Equal(from.ScreenBounds, trace.From);
        Assert.False(trace.Overridden);
        Assert.False(trace.Wrapped);
    }

    [Fact]
    public void HiddenDisabledAndClippedAwayWidgetsAreSkipped()
    {
        GuiRoot root = new GuiRoot
        {
            Size = new Float2(400.0f, 400.0f),
        };

        UIWidget from = Cell(root, "from", 10.0f, 10.0f);
        Cell(root, "hidden", 10.0f, 40.0f).Visible = false;
        Cell(root, "disabled", 10.0f, 70.0f).Enabled = false;
        UIWidget clipper = Area(root, 0.0f, 100.0f, 60.0f, 30.0f);
        clipper.ClipChildren = true;

        // Outside its parent's clip.
        _ = Cell(clipper, "clipped", 10.0f, 200.0f);
        UIWidget target = Cell(root, "target", 10.0f, 160.0f);
        NavTrace trace = new NavTrace();
        Assert.Same(target, Navigation.NavigateFrom(root, from, NavDirection.Down, trace));

        // The hidden and the disabled are not weighed.
        Assert.Equal(2, trace.Candidates.Count);
        Assert.Equal("UIWidget #clipped", trace.Candidates[0].Name);
        Assert.Equal(NavVerdict.Clipped, trace.Candidates[0].Verdict);
        Assert.Equal(NavVerdict.Chosen, trace.Candidates[1].Verdict);
        Assert.Equal(130.0f, trace.Candidates[1].Score);
    }

    [Fact]
    public void WithNothingFocusedNavigationEntersAtTheFirstNavigableWidget()
    {
        GuiRoot root = new GuiRoot();
        UIWidget backdrop = Area(root, 0.0f, 0.0f, 400.0f, 400.0f);
        UIWidget first = Cell(root, "first", 100.0f, 100.0f);
        _ = Cell(root, "second", 100.0f, 160.0f);
        NavTrace trace = new NavTrace();
        Assert.Same(first, Navigation.NavigateFrom(root, null, NavDirection.Up, trace));
        Assert.True(trace.Any);
        Assert.Equal(NavDirection.Up, trace.Direction);

        // Focus on what takes none.
        Assert.Same(first, Navigation.NavigateFrom(root, backdrop, NavDirection.Down));
        UIWidget elsewhere = new UIWidget
        {
            TabFocusable = true,
        };

        // Focus outside the root.
        Assert.Same(first, Navigation.NavigateFrom(root, elsewhere, NavDirection.Down));
    }

    [Fact]
    public void AnOverrideComesFirstNoneStopsAndAnIdNotThereFallsBackToThePicker()
    {
        GuiRoot root = new GuiRoot();
        UIWidget a = Cell(root, "a", 10.0f, 10.0f);
        UIWidget b = Cell(root, "b", 10.0f, 40.0f);
        UIWidget c = Cell(root, "c", 300.0f, 300.0f);

        // Geometry would say b.
        a.NavDown = "c";
        NavTrace trace = new NavTrace();
        Assert.Same(c, Navigation.NavigateFrom(root, a, NavDirection.Down, trace));
        Assert.True(trace.Overridden);
        b.NavRight = "none";
        Assert.Null(Navigation.FollowOverride(
            root, b, Node.NavOverride.Right, out bool stop));

        Assert.True(stop);
        Assert.Null(Navigation.NavigateFrom(root, b, NavDirection.Right));
        a.NavDown = "nowhere";
        Assert.Same(b, Navigation.NavigateFrom(root, a, NavDirection.Down, trace));
        Assert.False(trace.Overridden);
        a.NavDown = "auto";
        Assert.Same(b, Navigation.NavigateFrom(root, a, NavDirection.Down));
        a.NavDown = "c";

        // There, but taking no focus: the picker.
        c.Enabled = false;
        Assert.Same(b, Navigation.NavigateFrom(root, a, NavDirection.Down));
    }

    [Fact]
    public void AWrapScopeWrapsRoundItsEdges()
    {
        GuiRoot root = new GuiRoot();
        UIWidget menu = Area(root, 0.0f, 0.0f, 100.0f, 200.0f);
        menu.NavScope = NavScope.Wrap;
        UIWidget one = Cell(menu, "one", 10.0f, 10.0f);
        _ = Cell(menu, "two", 10.0f, 40.0f);
        UIWidget three = Cell(menu, "three", 10.0f, 70.0f);

        // Outside the menu, to its right.
        _ = Cell(root, "side", 200.0f, 40.0f);
        NavTrace trace = new NavTrace();
        Assert.Same(one, Navigation.NavigateFrom(root, three, NavDirection.Down, trace));
        Assert.True(trace.Wrapped);

        // Measured from past the top: the focused one too.
        Assert.Equal(3, trace.Candidates.Count);

        // From y -21, 20 high: 10 - (-1).
        Assert.Equal(11.0f, trace.Candidates[0].Score);
        Assert.Same(three, Navigation.NavigateFrom(root, one, NavDirection.Up));

        // Across the line it wraps onto itself.
        Assert.Same(one, Navigation.NavigateFrom(root, one, NavDirection.Left));
    }

    [Fact]
    public void APassScopeHandsItsEdgeOnAndComingBackReturnsToTheRememberedWidget()
    {
        GuiRoot root = new GuiRoot();
        UIWidget menu = Area(root, 0.0f, 0.0f, 100.0f, 200.0f);
        menu.NavScope = NavScope.Pass;
        _ = Cell(menu, "one", 10.0f, 10.0f);
        UIWidget two = Cell(menu, "two", 10.0f, 40.0f);
        UIWidget three = Cell(menu, "three", 10.0f, 70.0f);
        UIWidget side = Cell(root, "side", 200.0f, 40.0f);

        // Nothing to the right inside the menu.
        Assert.Same(side, Navigation.NavigateFrom(root, two, NavDirection.Right));

        // No memory: the picked widget.
        Assert.Same(two, Navigation.NavigateFrom(root, side, NavDirection.Left));
        Navigation.RememberInScopes(three);
        Assert.Same(three, menu.RememberedFocus);

        // The remembered one, not the nearest.
        Assert.Same(three, Navigation.NavigateFrom(root, side, NavDirection.Left));

        menu.NavScope = NavScope.Contain;

        // A dialog's edge.
        Assert.Null(Navigation.NavigateFrom(root, two, NavDirection.Right));
        Assert.Same(menu, Navigation.ContainingScopeOf(two));
        Assert.Null(Navigation.ContainingScopeOf(side));
    }

    [Fact]
    public void EnteringAScopeWithNoMemoryTakesItsDefaultFocusOrAGroupsCurrentMember()
    {
        GuiRoot root = new GuiRoot();
        UIWidget start = Cell(root, "start", 10.0f, 10.0f);
        UIWidget panel = Area(root, 0.0f, 100.0f, 300.0f, 100.0f);
        panel.NavScope = NavScope.Pass;
        panel.DefaultFocusId = "ok";

        // Nearest from above.
        UIWidget cancel = Cell(panel, "cancel", 10.0f, 10.0f);
        UIWidget ok = Cell(panel, "ok", 200.0f, 10.0f);
        Assert.Same(ok, Navigation.NavigateFrom(root, start, NavDirection.Down));
        panel.DefaultFocusId = "missing";
        Assert.Same(cancel, Navigation.NavigateFrom(root, start, NavDirection.Down));

        UIWidget group = Area(root, 0.0f, 300.0f, 300.0f, 50.0f);

        // A scope that wraps, unless it says otherwise.
        group.FocusGroup = true;
        Assert.Equal(NavScope.Wrap, group.NavScope);
        GroupMember first = new GroupMember
        {
            TabFocusable = true,
        };

        group.AddChild(first);
        GroupMember current = new GroupMember
        {
            TabFocusable = true,
            Current = true,
        };

        group.AddChild(current);
        Assert.Same(current, Navigation.EntryInto(group, first));
        current.Current = false;
        Assert.Same(first, Navigation.EntryInto(group, first));
    }

    [Fact]
    public void FocusingAPageByProgramLandsOnItsEntry()
    {
        GuiRoot root = new GuiRoot();
        UIWidget page = Area(root, 0.0f, 0.0f, 300.0f, 300.0f);
        page.NavScope = NavScope.Pass;
        UIWidget first = Cell(page, "first", 10.0f, 10.0f);
        UIWidget second = Cell(page, "second", 10.0f, 40.0f);

        // It takes focus itself.
        Assert.Same(first, Navigation.FocusTargetOf(first));
        Assert.Same(first, Navigation.FocusTargetOf(page));
        page.DefaultFocusId = "second";
        Assert.Same(second, Navigation.FocusTargetOf(page));
        Navigation.RememberInScopes(first);

        // What was last focused there.
        Assert.Same(first, Navigation.FocusTargetOf(page));
        UIWidget empty = Area(root, 0.0f, 0.0f, 10.0f, 10.0f);
        Assert.Null(Navigation.FocusTargetOf(empty));
    }

    // === Accessibility types ===

    [Fact]
    public void AccessRolesHaveTheNamesMarkupWritesAndLeavesReadWhole()
    {
        Assert.Equal("none", Accessibility.AccessRoleName(AccessRole.None));
        Assert.Equal("radio", Accessibility.AccessRoleName(AccessRole.RadioButton));
        Assert.Equal("progress", Accessibility.AccessRoleName(AccessRole.ProgressIndicator));
        Assert.Equal("textbox", Accessibility.AccessRoleName(AccessRole.TextInput));
        Assert.Equal("textarea", Accessibility.AccessRoleName(AccessRole.MultilineTextInput));
        Assert.Equal("scrollbar", Accessibility.AccessRoleName(AccessRole.ScrollBar));
        for (int i = 0; i < (int)AccessRole.Count; i++)
        {
            Assert.True(Accessibility.AccessRoleNamed(
                Accessibility.AccessRoleName((AccessRole)i), out AccessRole named));

            Assert.Equal((AccessRole)i, named);
        }

        Assert.False(Accessibility.AccessRoleNamed("bogus", out AccessRole role));
        _ = role;

        Assert.True(Accessibility.IsLeafRole(AccessRole.Button));
        Assert.True(Accessibility.IsLeafRole(AccessRole.Row));
        Assert.True(Accessibility.IsLeafRole(AccessRole.ScrollBar));
        Assert.True(Accessibility.IsLeafRole(AccessRole.Label));
        Assert.False(Accessibility.IsLeafRole(AccessRole.None));
        Assert.False(Accessibility.IsLeafRole(AccessRole.List));
        Assert.False(Accessibility.IsLeafRole(AccessRole.Window));
        Assert.False(Accessibility.IsLeafRole(AccessRole.ScrollView));
    }

    [Fact]
    public void AnAccessNodesStatesAndActionsAreOneBitEach()
    {
        Assert.Equal(1u, Accessibility.AccessFocusable);
        Assert.Equal(128u, Accessibility.AccessCollapsed);
        Assert.Equal(512u, Accessibility.AccessOffscreen);
        Assert.Equal(1u, Accessibility.AccessActionBit(AccessAction.Focus));
        Assert.Equal(64u, Accessibility.AccessActionBit(AccessAction.Expand));
        Assert.Equal(128u, Accessibility.AccessActionBit(AccessAction.Collapse));
        AccessNode node = new AccessNode
        {
            States = Accessibility.AccessChecked | Accessibility.AccessFocused,
            Actions = Accessibility.AccessActionBit(AccessAction.Activate),
        };

        Assert.True(node.Has(Accessibility.AccessChecked));
        Assert.True(node.Has(Accessibility.AccessFocused));
        Assert.False(node.Has(Accessibility.AccessMixed));
        Assert.True(node.Takes(AccessAction.Activate));
        Assert.False(node.Takes(AccessAction.SetValue));
        Assert.True(Accessibility.IsAccessItemId(Accessibility.AccessItemIdBit | 5));
        Assert.False(Accessibility.IsAccessItemId(5));
    }

    [Fact]
    public void AnUpdateFindsItsNodesAndCopiesDeeply()
    {
        AccessTreeUpdate update = new AccessTreeUpdate
        {
            Root = 1,
        };

        AccessNode node = new AccessNode
        {
            Id = 7,
            Name = "Save",
        };

        node.Children.Add(9);
        update.Nodes.Add(node);
        Assert.Same(node, update.Find(7));
        Assert.Null(update.Find(8));

        RecordingBridge bridge = new RecordingBridge();
        IAccessibilityBridge asBridge = bridge;
        Assert.True(asBridge.IsListening);
        asBridge.Update(update);
        asBridge.Announce("Level loaded", AnnouncePriority.Polite);
        node.Name = "Changed";
        node.Children.Add(10);
        AccessNode? kept = bridge.Updates[0].Find(7);
        Assert.NotNull(kept);
        Assert.NotSame(node, kept);
        Assert.Equal("Save", kept.Name);
        Assert.Single(kept.Children);
        Assert.Equal(1ul, bridge.Updates[0].Root);
        Assert.Single(bridge.Spoken);
        Assert.Equal("Level loaded", bridge.Spoken[0]);
    }

    /// A neighbour that touches or overlaps a little is still beyond, within a quarter of the
    /// smaller one's size; one that overlaps more is not.
    [Fact]
    public void ANeighbourOverlappingALittleIsStillBeyondButNotOneOverlappingMore()
    {
        Rect from = new Rect(0.0f, 0.0f, 100.0f, 40.0f);
        Assert.True(
            NavigationDetail.Score(
                from, new Rect(0.0f, 35.0f, 100.0f, 40.0f), NavDirection.Down) >= 0.0f,
            "5 px over, inside the 10 px slack");

        Assert.True(
            NavigationDetail.Score(
                from, new Rect(0.0f, 25.0f, 100.0f, 40.0f), NavDirection.Down) < 0.0f,
            "15 px over, past it");

        Assert.True(NavigationDetail.Score(
            from, new Rect(0.0f, 50.0f, 100.0f, 40.0f), NavDirection.Down) >= 0.0f);

        Assert.True(
            NavigationDetail.Score(
                from, new Rect(0.0f, 50.0f, 100.0f, 40.0f), NavDirection.Up) < 0.0f,
            "behind");
    }
}
