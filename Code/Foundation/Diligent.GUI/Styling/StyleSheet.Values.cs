using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// The pieces a sheet holds besides its rules: keyframes, font faces, spritesheets, and the records
// the cascade and the inspector produce.
//
// A MATCH IS ORDERED BY THREE THINGS IN TURN: its origin, then its specificity, then its place in
// its sheet. The origin comes first and outranks any specificity, which is what lets a subtree's
// sheet or a script's style override the GUI's however specific the GUI's rule was.
//
// EVERY ONE OF THESE OWNS TEXT OR LISTS, so each has a deep Set: a sheet copied, or a rule lifted
// into another sheet, must not share the lists it came with. The Beef needed this because its
// values were owned; the port needs it for the same reason the Beef did, which is that a shared
// list mutated through one owner shows up in the other.
//
// A SPRITE'S REGION IS IN ITS IMAGE'S PIXELS, and the style manager is what rewrites a sheet's
// `url(button-normal)` into the image and that region. Nothing here resolves anything.

// One @keyframes stop: an offset in the unit range, and its declarations.
public partial class KeyframeStop
{
    public float Offset { get; set; }

    public List<StyleProperty> Properties { get; } = [];

    public void Set(KeyframeStop other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Offset = other.Offset;
        Properties.Clear();
        foreach (StyleProperty p in other.Properties)
        {
            StyleProperty copy = new StyleProperty();
            copy.Set(p);
            Properties.Add(copy);
        }
    }
}

// An @font-face rule: a face of a family, and the file it is in, which the host loads.
public partial class FontFaceRule
{
    public string Family { get; set; } = string.Empty;

    /// Its src, with url() and quotes taken off.
    public string Source { get; set; } = string.Empty;

    public ushort Weight { get; set; } = 400;

    public bool Italic { get; set; }

    public void Set(FontFaceRule other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Family = other.Family;
        Source = other.Source;
        Weight = other.Weight;
        Italic = other.Italic;
    }
}

// One image's named region. See the file comment.
public partial class Sprite
{
    public Sprite()
    {
    }

    public Sprite(ReadOnlySpan<char> name, float x, float y, float width, float height)
    {
        Name = name.ToString();
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public string Name { get; set; } = string.Empty;

    public float X { get; set; }

    public float Y { get; set; }

    public float Width { get; set; }

    public float Height { get; set; }

    public void Set(Sprite other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        X = other.X;
        Y = other.Y;
        Width = other.Width;
        Height = other.Height;
    }
}

public partial class Spritesheet
{
    public string Name { get; set; } = string.Empty;

    /// Its image's path.
    public string Source { get; set; } = string.Empty;

    public List<Sprite> Sprites { get; } = [];

    public void Set(Spritesheet other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        Source = other.Source;
        Sprites.Clear();
        foreach (Sprite s in other.Sprites)
        {
            Sprite copy = new Sprite();
            copy.Set(s);
            Sprites.Add(copy);
        }
    }
}

// A named @keyframes animation: an ordered list of stops.
public partial class Keyframes
{
    public string Name { get; set; } = string.Empty;

    public List<KeyframeStop> Stops { get; } = [];

    public void Set(Keyframes other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        Stops.Clear();
        foreach (KeyframeStop s in other.Stops)
        {
            KeyframeStop copy = new KeyframeStop();
            copy.Set(s);
            Stops.Add(copy);
        }
    }
}

/// A rule that matched an element, with what orders it in the cascade. The rule is borrowed from
/// its sheet. See the file comment on the three keys.
public partial struct StyleRuleMatch
{
    public StyleRuleMatch()
    {
    }

    public StyleRuleMatch(StyleRule rule, uint origin, long specificity, uint order)
    {
        Rule = rule;
        Origin = origin;
        Specificity = specificity;
        Order = order;
    }

    public StyleRule? Rule { get; set; }

    /// The sheet's place among the origins: the user agent's, the GUI's, a subtree's.
    public uint Origin { get; set; }

    public long Specificity { get; set; }

    /// Its place in its sheet.
    public uint Order { get; set; }
}

/// One declaration that set a longhand: from a rule, with its origin, or from the inline style,
/// where Rule is null.
public partial class DeclarationTrace
{
    public DeclarationTrace()
    {
    }

    public DeclarationTrace(StyleRule? rule, uint origin, ReadOnlySpan<char> value,
        bool important)
    {
        Rule = rule;
        Origin = origin;
        Value = value.ToString();
        Important = important;
    }

    public StyleRule? Rule { get; set; }

    public uint Origin { get; set; }

    /// As written, with a var() not substituted.
    public string Value { get; set; } = string.Empty;

    public bool Important { get; set; }
}

/// A longhand an element's cascade set, with every declaration that set it, the winner first.
public partial class LonghandTrace
{
    public string Name { get; set; } = string.Empty;

    public List<DeclarationTrace> Declarations { get; } = [];

    public void Set(LonghandTrace other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        Declarations.Clear();
        foreach (DeclarationTrace d in other.Declarations)
        {
            Declarations.Add(new DeclarationTrace(d.Rule, d.Origin, d.Value, d.Important));
        }
    }
}
