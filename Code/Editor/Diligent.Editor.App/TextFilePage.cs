using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.GUI;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

// TextFilePage: a file in the project's Code folder that is no asset (a .csproj, a .luaurc), as plain
// text in a code editor. Save writes the file; Discard Changes reads it again. A file that does not
// read shows empty and read-only, and is never saved over. The code editor keeps its own undo, so
// the page's history stays empty and an edit only marks the page unsaved.
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class TextFilePage : UIEditorPage, ICodePage
{
    private readonly string m_file;

    private readonly string m_title;

    private readonly Panel m_content;

    private readonly CodeEditor m_code;

    private uint m_listener;

    private bool m_read;

    private bool m_loading;

    public TextFilePage(string file)
    {
        m_file = file;
        m_title = new string(CorePath.Filename(file));
        m_content = new Panel();
        m_content.AddClass("page");
        m_content.AddClass("code-page");
        m_code = new CodeEditor();
        m_code.AddClass("page-code");
        m_content.AddChild(m_code);
        _ = ReloadFromSource();
        m_listener = m_code.Document!.AddChangeListener(change =>
        {
            if (!m_loading)
            {
                MarkDirty();
            }
        });
    }

    public override string Title => m_title;

    public override Node Content => m_content;

    /// The file it shows, on disk.
    public string File => m_file;

    public CodeEditor Code => m_code;

    public override Result Save()
    {
        // What did not read is not written over.
        if (!m_read)
        {
            return Result.Fail(ErrorCode.NotSupported);
        }

        if (FileSystem.WriteFile(m_file, Encoding.UTF8.GetBytes(m_code.GetText())).IsError)
        {
            GlobalLogger.Log(LogLevel.Error, $"Editor: {m_file} could not be written");
            return Result.Fail(ErrorCode.Unknown);
        }

        ClearDirty();
        return Result.Ok;
    }

    public override bool ReloadFromSource()
    {
        List<byte> bytes = [];
        m_read = FileSystem.ReadFile(m_file, bytes).IsOk;
        m_loading = true;
        m_code.SetText(m_read ? Encoding.UTF8.GetString(bytes.ToArray()) : string.Empty);
        m_loading = false;
        m_code.IsReadOnly = !m_read;
        if (!m_read)
        {
            GlobalLogger.Log(LogLevel.Warning, $"Editor: {m_file} could not be read");
        }

        return m_read;
    }

    public void ShowLine(uint line, uint column)
    {
        m_code.SetCaret(new CodePosition((line > 0) ? (line - 1) : 0,
            (column > 0) ? (column - 1) : 0));
        m_code.ScrollToCaret();
        m_code.RequestFocus();
    }

    /// What the Beef's destructor did: the document no longer calls back here.
    public override void OnClose()
    {
        if (m_listener != 0)
        {
            m_code.Document?.RemoveChangeListener(m_listener);
            m_listener = 0;
        }

        base.OnClose();
    }
}
