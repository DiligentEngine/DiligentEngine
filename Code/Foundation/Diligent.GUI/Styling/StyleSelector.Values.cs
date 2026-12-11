using System;

namespace Diligent.GUI;

// A compound selector's pseudo-classes, its `an+b` patterns and its attribute tests.
//
// THE STATE PSEUDO-CLASSES *ARE* NODE'S STATE BITS, not a parallel set mapped across. A selector
// asking for `:hover` ends up testing the same bit the node sets, so matching a state costs one
// mask rather than a translation, and a new state cannot drift between the two.
//
// THE STRUCTURAL ONES TAKE THE BITS NODE LEAVES FREE, which is why their shifts look arbitrary:
// 12 to 17 and 21 sit in the gaps Node's own states do not use. That is deliberate and it is why
// both sets can live in one uint32.
//
// THE DYNAMIC SET IS THE ONES THAT FOLLOW INTERACTION, and it exists so a restyle can be asked to
// ignore them: a pass that computes a widget's resting style, with `applyPseudo` false, masks
// these out rather than enumerating what to keep.
//
// AN `an+b` PATTERN WITH A ZERO STEP IS A SINGLE POSITION, and the general case requires the step
// to divide evenly AND the quotient to be non-negative: `:nth-child(2n+5)` must not match position
// 3 just because the remainder works out.

/// The pseudo-classes a compound can require, as flags. See the file comment.
public static class Pseudo
{
    public const uint None = 0;

    public const uint Hover = Node.StateHover;
    public const uint Focus = Node.StateFocus;
    public const uint Active = Node.StateActive;
    public const uint Disabled = Node.StateDisabled;
    public const uint FocusVisible = Node.StateFocusVisible;
    public const uint Enabled = Node.StateEnabled;
    public const uint FocusWithin = Node.StateFocusWithin;
    public const uint Checked = Node.StateChecked;
    public const uint Indeterminate = Node.StateIndeterminate;
    public const uint ReadOnly = Node.StateReadOnly;
    public const uint ReadWrite = Node.StateReadWrite;
    public const uint PlaceholderShown = Node.StatePlaceholderShown;

    // The structural ones, in the bits Node leaves free. See the file comment.
    public const uint Empty = 1u << 12;
    public const uint FirstChild = 1u << 13;
    public const uint LastChild = 1u << 14;
    public const uint OnlyChild = 1u << 15;
    public const uint FirstOfType = 1u << 16;
    public const uint LastOfType = 1u << 17;

    public const uint Selected = Node.StateSelected;

    /// A drag would drop here.
    public const uint DropTarget = Node.StateDropTarget;

    /// It is being dragged.
    public const uint DragSource = Node.StateDragSource;

    /// A widget at the top of its tree, under no widget: where a theme's tokens go, so every
    /// widget inherits them and a subtree can override them.
    public const uint Root = 1u << 21;

    /// On its way out, until its exit ends and it goes.
    public const uint Leaving = Node.StateLeaving;

    /// On its way in, until its entrance ends.
    public const uint Entering = Node.StateEntering;

    /// The pseudo-classes that follow interaction. See the file comment.
    public const uint DynamicPseudoClasses = Hover | Focus | Active | Disabled | FocusVisible
        | Enabled | FocusWithin | Checked | Indeterminate | ReadOnly | ReadWrite
        | PlaceholderShown | Selected | DropTarget | DragSource | Leaving | Entering;
}

/// `:nth-child(an+b)` and its kin: the positions an+b for n = 0, 1, 2, ..., 1-based.
public partial struct NthPattern : IEquatable<NthPattern>
{
    public NthPattern()
    {
    }

    public NthPattern(int a, int b)
    {
        A = a;
        B = b;
    }

    public int A { get; set; }

    public int B { get; set; } = 1;

    /// Count siblings of the same tag only.
    public bool OfType { get; set; }

    /// Count from the last sibling.
    public bool FromEnd { get; set; }

    public static bool operator ==(NthPattern a, NthPattern b) =>
        (a.A == b.A) && (a.B == b.B) && (a.OfType == b.OfType) && (a.FromEnd == b.FromEnd);

    public static bool operator !=(NthPattern a, NthPattern b) => !(a == b);

    /// Whether this pattern covers a 1-based `position`. See the file comment on the step.
    public bool Matches(int position)
    {
        if (A == 0)
        {
            return position == B;
        }

        int steps = position - B;
        return ((steps % A) == 0) && ((steps / A) >= 0);
    }

    public bool Equals(NthPattern other) => this == other;

    public override bool Equals(object? obj) => (obj is NthPattern other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(A, B, OfType, FromEnd);
}

/// `[name]`, `[name=value]` and the substring forms.
public partial class AttributeTest
{
    public string Name { get; set; } = string.Empty;

    public Op Operation { get; set; } = Op.Exists;

    public string Value { get; set; } = string.Empty;

    public void Set(AttributeTest other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        Operation = other.Operation;
        Value = other.Value;
    }
}
