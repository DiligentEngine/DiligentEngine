using System;
using System.Collections.Generic;
using Diligent.Fonts;

namespace Diligent.GUI;

// A resolved style's typed values written onto a node.
//
// EVERY ASPECT IS THREE-WAY: the sheet's value while it sets one, the node's OWN value back when
// it stops, and code's where code pinned the slot. CaptureUnstyledValues is what makes the middle
// case possible; the pinning check is what makes the third. A property read with no sheet value
// therefore returns to `own`, never to a type default.
//
// IT ALL HAPPENS INSIDE ONE StyleWriteScope, so the setters it calls do not themselves count as
// code pinning the slots it is writing.
//
// THE DIRECTION IS SETTLED FIRST, because the logical sides and the text's start and end all
// follow it. It is NOT inherited through the style: a node that declares none runs as the first
// ancestor that declares one, which the node itself resolves.
//
// A LOGICAL SIDE WINS OVER THE PHYSICAL SIDE IT LANDS ON. `padding-inline-start` and
// `padding-left` can both be set in one sheet; the logical one is applied second so it wins, which
// is what CSS says for equal specificity in this order.
//
// A PERCENTAGE IS LEFT FOR LAYOUT, and a calc() is split: its pixels here, its percent part
// recorded beside them. Resolving a calc() at a percent base of zero is what keeps only the
// pixels.
//
// THE FONT IS ONLY ASKED FOR WHEN THE FAMILY OR THE SIZE IS DECLARED. With neither, the parent's
// or the node's own font object is taken as it is, so an inherited font is shared rather than
// resolved again per node. A family LIST resolves to the first family the service has, and the
// rest become the fallbacks a missing character falls through; when it has none of them the first
// is asked for anyway, since a service may resolve a family it does not list.
//
// font-size's em AND PERCENTAGES ARE OF THE PARENT'S SIZE, which is why it resolves against a
// copy of the length context whose element font size is the parent's.
//
// THE BOX AND THE TRANSFORM ARE OWNED BY THE SHEET ONCE IT SETS ONE: a restyle that drops every
// box property it had set replaces the box with none rather than leaving the last one standing.

public static partial class StyleApplier
{
    /// Applies the supported declarations of `style` to `node`.
    public static void ApplyStyle(UINode node, ResolvedStyle input) =>
        ApplyStyle(node, input, null, null, new LengthContext());

    public static void ApplyStyle(UINode node, ResolvedStyle input, ResourceProvider? resources,
        IFontService? fontService) =>
        ApplyStyle(node, input, resources, fontService, new LengthContext());

    public static void ApplyStyle(UINode node, ResolvedStyle input, ResourceProvider? resources,
        IFontService? fontService, LengthContext lengths)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(input);

        ResolvedStyle style = input;
        if (!input.IsFinalized)
        {
            ResolvedStyle settledCopy = new ResolvedStyle();
            settledCopy.Set(input);
            settledCopy.Finalize();
            style = settledCopy;
        }

        using (new Node.StyleWriteScope(node))
        {
            Node.UnstyledValues own = node.CaptureUnstyledValues();

            if (Free(StyleSlot.SlotOpacity))
            {
                StyleValue? o = style.Value("opacity");
                float alpha = (o != null) ? o.Number : own.Alpha;
                if (alpha != node.Alpha)
                {
                    node.Alpha = alpha;
                }
            }

            // The direction first. See the file comment.
            if (Free(StyleSlot.SlotDirection))
            {
                ReadOnlySpan<char> v = KeywordOf("direction");
                node.SetLayoutDirection(
                    v.Equals("rtl", StringComparison.Ordinal) ? Node.LayoutDirection.RightToLeft
                    : (v.Equals("ltr", StringComparison.Ordinal) ? Node.LayoutDirection.LeftToRight
                        : (v.Equals("auto", StringComparison.Ordinal) ? Node.LayoutDirection.Auto
                            : Node.LayoutDirection.Inherit)));
            }

            bool rtl = node.IsRightToLeft;
            ApplyPadding(node, style, lengths, own, rtl);
            ApplyLayout(node, style, lengths, own, rtl);

            if (Free(StyleSlot.SlotEnabled))
            {
                bool enabled = own.Enabled;
                ReadOnlySpan<char> e = KeywordOf("enabled");
                if (e.Length != 0)
                {
                    bool? b = CSSValues.ParseBool(e);
                    if (b.HasValue)
                    {
                        enabled = b.Value;
                    }
                }

                if (enabled != node.Enabled)
                {
                    node.Enabled = enabled;
                }
            }

            if (Free(StyleSlot.SlotVisibility))
            {
                ReadOnlySpan<char> v = KeywordOf("visibility");
                bool visible = v.Equals("hidden", StringComparison.Ordinal)
                    ? false
                    : (v.Equals("visible", StringComparison.Ordinal) ? true : own.Visible);
                if (visible != node.Visible)
                {
                    node.Visible = visible;
                }
            }

            ApplyText(node, style, lengths, fontService);

            // The box: the sheet's, or none when a restyle drops every box property it had set.
            if (StyleApplierDetail.AnyBoxProperty(style))
            {
                NodeBox nodeBox = new NodeBox();
                StyleApplierDetail.BuildBox(node, style, resources, lengths, nodeBox);
                node.SetBox(nodeBox, true);
            }
            else if (node.IsBoxFromStyle)
            {
                node.SetBox(new NodeBox(), true);
            }

            // The transform about its origin; likewise owned by the sheet once it sets one.
            StyleValue? transform = style.Value("transform");
            StyleValue? origin = style.Value("transform-origin");
            if ((transform != null) || (origin != null))
            {
                List<TransformFunction> none = [];
                node.SetStyleTransform(
                    (transform != null) ? transform.Transforms : none,
                    (origin != null) ? origin.OriginX : new LengthValue(50.0f, LengthUnit.Percent),
                    (origin != null) ? origin.OriginY
                        : new LengthValue(50.0f, LengthUnit.Percent));
            }
            else if (node.IsTransformFromStyle)
            {
                node.SetStyleTransform([], new LengthValue(50.0f, LengthUnit.Percent),
                    new LengthValue(50.0f, LengthUnit.Percent));
            }

            // What the table does not name: a reflected property that takes it by its CSS name.
            StyleApplierDetail.ApplyReflected(node, style, lengths);
        }

        bool Free(StyleSlot slot) => !node.IsStylePinned(slot);

        ReadOnlySpan<char> KeywordOf(ReadOnlySpan<char> name)
        {
            StyleValue? v = style.Value(name);
            return (v != null) ? v.Keyword : default;
        }
    }

    /// The physical name a logical side lands on, by which side is the inline start.
    private static string Logical(ReadOnlySpan<char> prefix, bool start)
    {
        if (prefix.Equals("margin-", StringComparison.Ordinal))
        {
            return start ? "margin-inline-start" : "margin-inline-end";
        }

        if (prefix.Equals("padding-", StringComparison.Ordinal))
        {
            return start ? "padding-inline-start" : "padding-inline-end";
        }

        return start ? "inset-inline-start" : "inset-inline-end";
    }

    private static void ApplyPadding(UINode node, ResolvedStyle style, LengthContext lengths,
        Node.UnstyledValues own, bool rtl)
    {
        Thickness padding = node.PaddingLengths;
        Thickness paddingPercent = node.PaddingPercent;

        Side(StyleSlot.SlotPaddingTop, "padding-top", ref padding.Top, own.Padding.Top,
            ref paddingPercent.Top);
        Side(StyleSlot.SlotPaddingRight, "padding-right", ref padding.Right, own.Padding.Right,
            ref paddingPercent.Right);
        Side(StyleSlot.SlotPaddingBottom, "padding-bottom", ref padding.Bottom,
            own.Padding.Bottom, ref paddingPercent.Bottom);
        Side(StyleSlot.SlotPaddingLeft, "padding-left", ref padding.Left, own.Padding.Left,
            ref paddingPercent.Left);

        // The logical sides second, so they win. See the file comment.
        LogicalSide(StyleSlot.SlotPaddingLeft, Logical("padding-", !rtl), ref padding.Left,
            ref paddingPercent.Left);
        LogicalSide(StyleSlot.SlotPaddingRight, Logical("padding-", rtl), ref padding.Right,
            ref paddingPercent.Right);

        if (!(padding == node.PaddingLengths))
        {
            node.Padding = padding;
        }

        node.PaddingPercent = paddingPercent;

        void Side(StyleSlot slot, ReadOnlySpan<char> name, ref float field, float ownValue,
            ref float percentField)
        {
            if (!Free(slot))
            {
                return;
            }

            // See the file comment on percentages and calc().
            float? percent = PercentOf(name);
            percentField = percent.GetValueOrDefault(0.0f);
            field = LengthOf(name, 0.0f)
                .GetValueOrDefault(percent.HasValue ? 0.0f : ownValue);
        }

        void LogicalSide(StyleSlot slot, ReadOnlySpan<char> name, ref float field,
            ref float percentField)
        {
            if (!Free(slot))
            {
                return;
            }

            float? percent = PercentOf(name);
            if (percent.HasValue)
            {
                percentField = percent.Value;

                // A calc()'s pixels beside its percent.
                field = LengthOf(name, 0.0f).GetValueOrDefault(0.0f);
                return;
            }

            float? v = LengthOf(name, 0.0f);
            if (v.HasValue)
            {
                field = v.Value;
                percentField = 0.0f;
            }
        }

        bool Free(StyleSlot slot) => !node.IsStylePinned(slot);

        float? LengthOf(ReadOnlySpan<char> name, float percentBase)
        {
            StyleValue? v = style.Value(name);
            if ((v == null) || (v.Kind != StyleValueKind.Length))
            {
                return null;
            }

            return CSSValues.ResolveLengthValue(v.Length, lengths, percentBase);
        }

        float? PercentOf(ReadOnlySpan<char> name)
        {
            StyleValue? v = style.Value(name);
            if ((v == null) || (v.Kind != StyleValueKind.Length)
                || (v.Length.PercentPart == 0.0f))
            {
                return null;
            }

            // A calc()'s too: layout adds it to the pixels.
            return v.Length.PercentPart;
        }
    }
}
