namespace Diligent.GUI;

/// One property of a resolved style: its text (var() substituted) and its typed value.
public partial class ResolvedProperty
{
}

/// The custom properties an element sees (they inherit). One set is shared, unchanged, by an
/// element and every element below it that sets none of its own, so a sheet's hundreds of tokens
/// on :root are not copied into every element; an element that sets some gets a set of its own
/// (its parent's with its own over them). Kept by name hash, so a var() finds its property
/// without walking the list. A style holds a reference (ReleaseRef, never delete).
public partial class CustomProperties
{
    private partial struct Entry
    {
    }
}

/// The cascaded properties of one element: longhands, var() substituted and parsed.
public partial class ResolvedStyle
{
}

// One @keyframes stop: an offset in [0,1] (0% .. 100%, from/to) + its declarations.
public partial class KeyframeStop
{
}

// An @font-face rule: a face of a family, and the file it is in, which the host loads
// (StyleManager.SetFontFaceLoader).
public partial class FontFaceRule
{
}

// An @spritesheet (RmlUi's): one image's named regions, which a sheet names as images
// (`url(button-normal)`); the style manager writes each such url as the image and its region
// (`url(atlas.png#xywh=0,0,64,32)`).
public partial class Sprite
{
}

public partial class Spritesheet
{
}

// A named @keyframes animation: an ordered list of stops.
public partial class Keyframes
{
}

/// A rule that matched an element, with what orders it in the cascade. The rule is borrowed
/// from its sheet.
public partial struct StyleRuleMatch
{
}

/// One declaration that set a longhand: from a rule (with its origin; borrowed), or the inline
/// style (Rule null).
public partial class DeclarationTrace
{
}

/// A longhand an element's cascade set, with every declaration that set it, the winner first.
public partial class LonghandTrace
{
}

public partial class StyleSheet
{
    // The rules by their subject compound's key, as browsers and RmlUi keep them: its id, else
    // its first class, else its tag; a subject with none is tried on every element. An element
    // tries only the lists its id, classes and tag name, so a sheet of many rules costs what
    // could match. Keys are hashes of the names: a collision only adds candidates, which the full
    // match then turns away.
    private partial class RuleIndex
    {
    }
}
