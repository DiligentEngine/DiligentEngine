using System;
using System.Collections.Generic;
using Diligent.GUI;
using Diligent.Xml;
using Diligent.Xml.Serialization;

namespace Diligent.Samples.GUISandbox;

/// The Code page: GUI.Code's editor as a host uses it. A script in the sandbox's own AngelScript
/// highlighted and folded by the editor's language definition (Data/Editor/Code, read through the
/// XML serialization), a click in the gutter setting a breakpoint, completion from the language's
/// words and the document's own, and a shader beside it.
///
/// WHAT WAITS ON THE SCRIPTING SATELLITES: the Beef's page checked the script with the engine's
/// compiler a moment after each edit (ScriptRuntime.Check), turned what the compiler said into the
/// editor's diagnostics, and completed and hovered over the API the script backend had bound
/// (DescribeBoundApi). Those are out of this port's scope, so the page keeps the half that stands
/// on the editor alone: the check says there is no backend, as the Beef's did when it was built
/// without one, and the diagnostics stay empty. The parsing of a compiler message
/// (`code.as(12,4): error: ...`), the API's types and the member completion and hover over them
/// come back with the script runtime.
public sealed class CodePage : ICodeLanguageService
{
    /// How long the script rests after an edit before it is checked, in seconds.
    public const float CheckDelay = 0.3f;

    // The editors borrow them: they go before the page does.
    private readonly CodeLanguage m_scriptLanguage = new CodeLanguage();
    private readonly CodeLanguage m_shaderLanguage = new CodeLanguage();
    private readonly List<uint> m_breakpoints = [];

    // Borrowed, both: the page's tree holds them.
    private CodeEditor? m_script;
    private Label? m_status;
    private float m_checkIn;
    private uint m_checks;

    /// The characters that open the completion list when typed.
    public string CompletionTriggers => ".:";

    /// How many times the script has been checked, for a test.
    public uint CheckCount => m_checks;

    /// Reads a language definition (the XML of one of Data/Editor/Code's files) into
    /// `outLanguage`, prepared.
    public static bool ReadLanguage(string text, CodeLanguage outLanguage)
    {
        ArgumentNullException.ThrowIfNull(outLanguage);

        XmlDocument doc = new XmlDocument();
        if (doc.Parse(text) != XmlResult.Ok)
        {
            return false;
        }

        XmlSerializer reader = new XmlSerializer(doc);

        // Prepares it once read.
        outLanguage.Serialize(reader);
        return reader.IsOk && (outLanguage.Contexts.Count != 0);
    }

    /// The script's editor, with its language's definition and text, and the label that says how
    /// its last check went (null: none). Checked at once, so the page opens with its status.
    public void AttachScript(CodeEditor editor, string languageXml, string source, Label? status)
    {
        ArgumentNullException.ThrowIfNull(editor);

        m_script = editor;
        m_status = status;
        if (ReadLanguage(languageXml, m_scriptLanguage))
        {
            editor.SetLanguage(m_scriptLanguage);
        }

        editor.SetText(source);
        editor.LanguageService = this;
        editor.SetOnGutterClick(ToggleBreakpoint);
        _ = editor.Document!.AddChangeListener(change => m_checkIn = CheckDelay);
        Check();
    }

    /// The shader's editor: highlighting, folding and its regions; no service.
    public void AttachShader(CodeEditor editor, string languageXml, string source)
    {
        ArgumentNullException.ThrowIfNull(editor);

        if (ReadLanguage(languageXml, m_shaderLanguage))
        {
            editor.SetLanguage(m_shaderLanguage);
        }

        editor.SetText(source);
    }

    /// Counts down to the check an edit asked for.
    public void Update(float deltaTime)
    {
        if (m_checkIn <= 0.0f)
        {
            return;
        }

        m_checkIn -= deltaTime;
        if (m_checkIn <= 0.0f)
        {
            Check();
        }
    }

    /// What the script would be checked with, and what it says without a backend.
    public void Check()
    {
        m_checkIn = 0.0f;
        if (m_script == null)
        {
            return;
        }

        m_script.SetDiagnostics(default);
        if (m_status != null)
        {
            m_status.Text = "No script backend in this build: nothing checks the script";
        }

        m_checks++;
    }

    /// Sets a breakpoint on `line`, or takes away the one there.
    public void ToggleBreakpoint(uint line)
    {
        if (m_script == null)
        {
            return;
        }

        for (int i = 0; i < m_breakpoints.Count; i++)
        {
            if (m_script.MarkerLine(m_breakpoints[i]) == line)
            {
                m_script.RemoveMarker(m_breakpoints[i]);
                m_breakpoints.RemoveAt(i);
                return;
            }
        }

        m_breakpoints.Add(m_script.AddMarker(line, "breakpoint"));
    }

    // === ICodeLanguageService ===

    public void Complete(CodeDocument document, CodeCompletionRequest request,
        List<CodeCompletionItem> outItems)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(outItems);

        string line = document.LineText(request.WordStart.Line);
        uint start = request.WordStart.Column;

        // A member of something we cannot name without the script API.
        if ((start > 0) && (line[(int)start - 1] == '.'))
        {
            return;
        }

        AddLanguageWords(outItems);
        AddDocumentWords(document, request, outItems);
    }

    /// Nothing to say without the script API the backend binds: the hover is the diagnostics' and
    /// the API's half, which waits with them.
    public string? Hover(CodeDocument document, CodePosition at) => null;

    // === Its parts ===

    private static bool IsWordChar(char c) =>
        ((c >= 'a') && (c <= 'z')) || ((c >= 'A') && (c <= 'Z')) || ((c >= '0') && (c <= '9'))
        || (c == '_') || (c >= 0x80);

    private static CodeCompletionItem Item(string label, CodeCompletionKind kind,
        string detail = "") =>
        new CodeCompletionItem
        {
            Label = label,
            Kind = kind,
            Detail = detail,
        };

    /// The script's own names (its functions, variables), as an editor offers the words of the
    /// file: each once, not the word being typed, not what the list holds already.
    private static void AddDocumentWords(CodeDocument document, CodeCompletionRequest request,
        List<CodeCompletionItem> outItems)
    {
        for (uint l = 0; l < document.LineCount; l++)
        {
            string text = document.LineText(l);
            int at = 0;
            while (at < text.Length)
            {
                if (!IsWordChar(text[at]))
                {
                    at++;
                    continue;
                }

                int end = at;
                while ((end < text.Length) && IsWordChar(text[end]))
                {
                    end++;
                }

                bool typing = (l == request.WordStart.Line) && (at == request.WordStart.Column);
                if (((end - at) >= 3) && !typing && !((text[at] >= '0') && (text[at] <= '9')))
                {
                    string word = text[at..end];
                    bool seen = false;
                    foreach (CodeCompletionItem item in outItems)
                    {
                        seen = seen || (item.Label == word);
                    }

                    if (!seen)
                    {
                        outItems.Add(Item(word, CodeCompletionKind.Text));
                    }
                }

                at = end;
            }
        }
    }

    private void AddLanguageWords(List<CodeCompletionItem> outItems)
    {
        foreach (CodeWords words in m_scriptLanguage.Words)
        {
            CodeCompletionKind kind = CodeCompletionKind.Keyword;
            if (words.Token == CodeToken.Type)
            {
                kind = CodeCompletionKind.Type;
            }
            else if (words.Token == CodeToken.Constant)
            {
                kind = CodeCompletionKind.Constant;
            }

            string list = words.List;
            int begin = 0;
            for (int i = 0; i <= list.Length; i++)
            {
                if ((i == list.Length) || (list[i] == ' '))
                {
                    if (i > begin)
                    {
                        outItems.Add(Item(list[begin..i], kind));
                    }

                    begin = i + 1;
                }
            }
        }
    }
}
