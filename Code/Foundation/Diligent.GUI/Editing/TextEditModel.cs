namespace Diligent.GUI;

public enum TextEditCommand : byte
{
    MoveLeft,
    MoveRight,
    MoveWordLeft,
    MoveWordRight,
    MoveLineStart,
    MoveLineEnd,
    MoveUp,
    MoveDown,
    MovePageUp,
    MovePageDown,
    MoveDocumentStart,
    MoveDocumentEnd,
    SelectLeft,
    SelectRight,
    SelectWordLeft,
    SelectWordRight,
    SelectLineStart,
    SelectLineEnd,
    SelectUp,
    SelectDown,
    SelectPageUp,
    SelectPageDown,
    SelectDocumentStart,
    SelectDocumentEnd,
    SelectAll,
    DeleteBackward,
    DeleteForward,
    DeleteWordBackward,
    DeleteWordForward,
    DeleteToLineStart,
    DeleteToLineEnd,
    InsertNewline,
    Undo,
    Redo,
    Cut,
    Copy,
    Paste,
    Count,
}

/// The names TextEditModel.bf keeps out of the public surface, one per command (sized by Count, so
/// a command without a name does not compile).
internal static partial class TextEditModelDetail
{
}

/// What a view knows of the lines it shows the text in (wrapped, they are not the text's own).
public interface ITextLines
{
}

/// What a view knows of where carets stand: Left and Right move across what it shows, which in
/// mixed-direction text is not the order of the bytes.
public interface ITextCaretPlaces
{
}

public partial class TextEditModel
{
    private enum RunKind : byte
    {
        None,
        Typing,
        DeletingBack,
        DeletingForward,
        Other,
    }
}
