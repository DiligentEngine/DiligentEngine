namespace Diligent.GUI;

// GUI.Code: the code editor (a document of lines, multi-cursor editing, incremental highlighting
// from language definitions its owners supply, diagnostics, completion through a language
// service). A satellite of the GUI: it knows no language; a language's definition and its service
// are its owners'.
//
// CodeDocument.cs: lines, positions, anchors, edits, undo with selections. CodeLanguage.cs and
// CodeLanguage.Definition.cs: a language's definition, its tokenizer. CodeSheet.cs: its default
// sheet, over the theme's tokens. CodeFindBar.cs: the find, replace and go-to-line bar.
// CodeCompletion.cs and CodeCompletionList.cs: the language service (the host's), the completion
// list. CodeEditor*.cs: the view: shaped lines in view, several carets, the keymap's text
// commands. Its widgets' reflection is their [GuiReflect] and [GuiProperty] attributes: the code
// editor an element markup places, its text and settings given in code or markup.
//
// The Beef's `static {}` blocks are the `Coding` static class here, as the port does throughout:
// the sheet, the token names, the fuzzy match and this registration are its members.
public static partial class Coding
{
    private static bool s_codeElementsRegistered;

    /// Registers the code editor's element types (ElementTypes.Register), once: a host calls it at
    /// start-up beside RegisterGuiElements, so markup and scripts can make them.
    public static void RegisterCodeElements()
    {
        if (s_codeElementsRegistered)
        {
            return;
        }

        s_codeElementsRegistered = true;
        ElementTypes.Register(CodeEditor.StaticGuiType);
    }
}
