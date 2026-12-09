namespace Diligent.GUI;

/// The parts of TextEffects a run may set apart from each other.
public enum TextEffectPart : byte
{
    TextEffectOutline = 1,
    TextEffectShadow = 2,
    TextEffectGlow = 4,
}

/// One styled span of a rich text, or an inline icon. A style field left unset takes the label's
/// (its font family, size and text colour).
public partial class TextRun
{
}

/// A markup problem: where, in bytes, and what. The offending text stays in the runs.
public partial class TextMarkupDiagnostic
{
}

/// A rich text: its runs in order, and what parsing its markup reported.
public partial class TextDocument
{
}

/// The parser TextRuns.bf keeps out of the public surface, and the number reading it shares
/// with the layout.
internal static partial class TextRunsDetail
{
    public partial class MarkupFrame
    {
    }

    public partial class TextMarkupParser
    {
    }
}
