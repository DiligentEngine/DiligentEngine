using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// What the inspector reads of a styled node: where each value came from, and every declaration
// that set it.
//
// THESE ARE THE INSPECTOR'S RECORDS, NOT THE CASCADE'S. Nothing a frame does builds one; they are
// made when something asks why a node looks the way it does, which is why they may own text and
// lists freely where the cascade's own path avoids every allocation it can.
//
// A DECLARATION KEEPS ITS RULE, BORROWED, so the inspector can offer to edit it in place. The rule
// belongs to its sheet and must outlive the explanation, which it does because an explanation is
// read and dropped inside one call.
//
// `Own` IS NOT `Code`. A value nothing set at all is the node's own default; a value a setter
// wrote is Code, and the difference matters to an inspector because the sheet will leave the
// second alone and could still win the first.
//
// A DEEP Set ON EACH, because the Beef's records owned their text and their list and a shallow
// copy would have shared them. The port keeps it for the same reason: two explanations that shared
// a declaration list would change together.

/// One declaration of a property: where it was written and what it said.
public partial class StyleDeclarationSource
{
    /// Its sheet's name; "inline" for the inline style.
    public string Sheet { get; set; } = string.Empty;

    /// Its rule's line in that sheet; 0 means unknown.
    public uint Line { get; set; }

    /// Its rule's selector as written.
    public string Selector { get; set; } = string.Empty;

    /// As written.
    public string Value { get; set; } = string.Empty;

    public bool Important { get; set; }

    public bool Inline { get; set; }

    /// Its rule, borrowed; null for the inline style. See the file comment.
    public StyleRule? Rule { get; set; }

    public void Set(StyleDeclarationSource other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Sheet = other.Sheet;
        Line = other.Line;
        Selector = other.Selector;
        Value = other.Value;
        Important = other.Important;
        Inline = other.Inline;
        Rule = other.Rule;
    }
}

/// A property of a node, its value, and where the value came from.
public partial class StyleExplanation
{
    public string Property { get; set; } = string.Empty;

    public StyleOrigin Origin { get; set; } = StyleOrigin.Own;

    /// The cascade's value; the ancestor's when inherited, and empty for code's or the node's own.
    public string Value { get; set; } = string.Empty;

    /// This node's declarations of it, the winner first; all of them overridden when code set it.
    public List<StyleDeclarationSource> Declarations { get; } = [];

    /// The ancestor whose value it is, borrowed.
    public UIWidget? InheritedFrom { get; set; }

    /// A transition or an animation moves it now.
    public bool Animated { get; set; }

    public void Set(StyleExplanation other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Property = other.Property;
        Origin = other.Origin;
        Value = other.Value;

        Declarations.Clear();
        foreach (StyleDeclarationSource d in other.Declarations)
        {
            StyleDeclarationSource copy = new StyleDeclarationSource();
            copy.Set(d);
            Declarations.Add(copy);
        }

        InheritedFrom = other.InheritedFrom;
        Animated = other.Animated;
    }

    /// Clears it for reuse, which is what ExplainProperty hands out.
    public void Clear()
    {
        Property = string.Empty;
        Origin = StyleOrigin.Own;
        Value = string.Empty;
        Declarations.Clear();
        InheritedFrom = null;
        Animated = false;
    }
}

public partial class StyleManager
{
    /// A sheet for a subtree, its root held weakly so a closed GUI's root reads as gone.
    private partial class SubtreeSheet
    {
        public Element<Node>? Root { get; set; }

        public StyleSheet Sheet { get; } = new StyleSheet();
    }

    /// A compound whose states a rule reads through a descendant or child step, and which states.
    private partial class AncestorStateRead
    {
        public StyleSelectorRule Compound { get; } = new StyleSelectorRule();

        public uint States { get; set; }
    }
}
