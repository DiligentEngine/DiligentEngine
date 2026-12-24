using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Pipeline.Core;
using Diligent.Profiling;
using Diligent.Runtime.Client;

namespace Diligent.Editor.App;

// What a page over an asset written as code does whatever its code is: a script, a shader, a GUI
// document or sheet. The asset names its source file (under the project's Sources); the page reads
// it into the code editor of its markup (`page-code`), coloured by the language the page names
// (CodeLanguages), and checks it a moment after each edit, the problems (its own the page's to find)
// shown in the problems list of its markup (`page-problems`) and on their lines; choosing one takes
// the code there. Save writes the source when it changed, then the asset, and asks for a cook; a
// check after it says whether the game takes the new code or keeps the last that built.
//
// One history: each step the code's document keeps (typing merges as the document merges it) is a
// command on the page's stack, so the bar's Undo and Redo, the Edit menu and the code's own Ctrl+Z
// walk one history with the page's other edits (a shader's entry points), and Discard Changes puts
// the code back with the rest. A source that is not there is a problem in the list, the code read
// only.
public abstract class CodeAssetPage : AssetObjectPage, ICodePage
{
    /// How long the code rests after an edit before it is checked, in seconds.
    public const float CheckDelay = 0.6f;

    private const int UndoLimit = 100000;

    private const float FileCheckInterval = 1.0f;

    /// The markup's.
    private readonly CodeEditor? m_code;

    private readonly ProblemsList? m_problems;

    private readonly string m_fileName = string.Empty;

    private readonly string m_sourcePath = string.Empty;

    private readonly bool m_read;

    private readonly uint m_listener;

    private readonly uint m_keyListener;

    private readonly List<CodeProblem> m_found = [];

    /// The source as read or last written.
    private string m_saved = string.Empty;

    /// The code's steps the page's stack holds.
    private int m_steps;

    /// The page walking the code's history: no new step.
    private bool m_stepping;

    private float m_checkIn;

    // The source file's size and time as the page last read or wrote it; the hash of the disk text
    // a refused Save warned about (a second Save overwrites that text); and whether an outside
    // change under unsaved edits has been warned about.
    private long m_diskSize;

    private long m_diskTime;

    private ulong m_refusedSaveHash;

    private bool m_conflictWarned;

    private float m_nextFileCheck = 1.0f;

    [RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage, which reflects; see open question 6.")]
    protected CodeAssetPage(EditorContext context, AssetPageServices services, Instance instance,
        Type type, string markupPath)
        : base(context, services, instance, type, markupPath)
    {
        ArgumentNullException.ThrowIfNull(context);
        m_code = Find<CodeEditor>("page-code");
        UIWidget? host = Find<UIWidget>("page-problems");
        if (host != null)
        {
            m_problems = new ProblemsList(host);
            m_problems.SetOnChoose(GoTo);
        }

        Asset? asset = ObjectAs<Asset>();
        if ((asset != null) && !asset.FileName.IsEmpty && (context.Project != null))
        {
            m_fileName = asset.FileName.Value;
            m_sourcePath = context.Project.SourceFile(m_fileName);
            if (TryReadText(m_sourcePath, out string text))
            {
                m_saved = text;
                m_read = true;
                RememberSourceFile();
            }
        }

        if (m_code == null)
        {
            return;
        }

        m_code.SetText(m_saved);
        m_code.IsReadOnly = !m_read;
        CodeDocument doc = m_code.Document!;

        // The page's stack holds every step: none dropped under it.
        doc.SetUndoLimit(UndoLimit);
        m_steps = doc.UndoCount;
        m_listener = doc.AddChangeListener(change => CodeChanged());

        // The code's own undo keys walk the page's one history.
        m_keyListener = m_code.AddEventListener(EventType.KeyDown, e =>
        {
            KeyEvent key = (KeyEvent)e;
            bool ctrl = (key.Modifiers & Events.KeyModCtrl) != 0;
            bool shift = (key.Modifiers & Events.KeyModShift) != 0;
            KeyCode code = (KeyCode)key.KeyCode;
            if (!ctrl || ((key.Modifiers & (Events.KeyModAlt | Events.KeyModSuper)) != 0))
            {
                return;
            }

            if ((code == KeyCode.Z) && !shift)
            {
                Commands.Undo();
            }
            else if (((code == KeyCode.Z) && shift) || ((code == KeyCode.Y) && !shift))
            {
                Commands.Redo();
            }
            else
            {
                return;
            }

            e.Handled = true;
        }, true);
    }

    public CodeEditor? Code => m_code;

    public ProblemsList? Problems => m_problems;

    public bool SourceRead => m_read;

    public string SourceFileName => m_fileName;

    public IReadOnlyList<CodeProblem> Found => m_found;

    public int ErrorCount
    {
        get
        {
            int errors = 0;
            foreach (CodeProblem p in m_found)
            {
                errors += (p.Severity == CodeSeverity.Error) ? 1 : 0;
            }

            return errors;
        }
    }

    protected string SourcePath => m_sourcePath;

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);
        m_nextFileCheck -= dt;
        if (m_nextFileCheck <= 0.0f)
        {
            m_nextFileCheck = FileCheckInterval;
            CheckSourceOnDisk();
        }

        if (m_checkIn > 0.0f)
        {
            m_checkIn -= dt;
            if (m_checkIn <= 0.0f)
            {
                CheckNow();
            }
        }
    }

    /// The source written when it changed, then the asset; the code checked again, and the user
    /// told whether the game takes it or keeps the last that built.
    public override Result Save()
    {
        if (!m_read)
        {
            Context.Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                $"Not saved: {((m_fileName.Length == 0) ? "its source" : m_fileName)} is not there"));
            return Result.Fail(ErrorCode.NotFound);
        }

        // Changed outside the editor since the page read or wrote it: the first Save says so and
        // writes nothing; a second Save (the user's choice, having been told) overwrites it. Saved
        // over in silence, an edit made in another editor was lost.
        if (TryReadText(m_sourcePath, out string disk))
        {
            ulong diskHash = Hashing.HashBytes(Encoding.UTF8.GetBytes(disk));
            if ((disk != m_saved) && (diskHash != m_refusedSaveHash))
            {
                m_refusedSaveHash = diskHash;
                Context.Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                    $"Not saved: {m_fileName} changed outside the editor. Save again to overwrite it, or Reload to take it"));
                return Result.Fail(ErrorCode.OutOfDate);
            }
        }

        string text = Text();
        if ((text != m_saved) || (m_refusedSaveHash != 0))
        {
            if (!TryWriteText(m_sourcePath, text))
            {
                Context.Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                    $"Could not write {m_fileName}"));
                return Result.Fail(ErrorCode.Unknown);
            }

            m_saved = text;
            RememberSourceFile();
        }

        // The asset, and a cook asked for.
        Result saved = base.Save();
        if (saved.IsError)
        {
            return saved;
        }

        CheckNow();
        bool clean = ErrorCount == 0;
        Context.Notify(clean ? NoticeKind.Success : NoticeKind.Warning, clean
            ? "Saved: it cooks again now"
            : "Saved with errors: the game keeps the last version that built");
        return saved;
    }

    /// Reads the source file and the asset again. Replacing the text drops the code's own history
    /// with the page's.
    public override bool ReloadFromSource()
    {
        string read = string.Empty;
        if (m_read && !TryReadText(m_sourcePath, out read))
        {
            return false;
        }

        if (!base.ReloadFromSource())
        {
            return false;
        }

        if (m_read)
        {
            m_saved = read;
            m_code?.SetText(m_saved);
            RememberSourceFile();
        }

        // The new text marked the page changed.
        ClearDirty();
        CheckSoon();
        return true;
    }

    /// Looks at the source on disk (the page does every second): changed outside the editor, a
    /// clean page reloads it and a dirty one says so once (its Save then asks before overwriting).
    public void CheckSourceOnDisk()
    {
        if (!m_read)
        {
            return;
        }

        if (!FileSystem.TryStat(m_sourcePath, out long size, out long time))
        {
            return;
        }

        if ((size == m_diskSize) && (time == m_diskTime))
        {
            return;
        }

        m_diskSize = size;
        m_diskTime = time;
        if (!TryReadText(m_sourcePath, out string onDisk))
        {
            return;
        }

        if (onDisk == m_saved)
        {
            // Touched, not changed.
            return;
        }

        if (!IsDirty)
        {
            if (ReloadFromSource())
            {
                Context.Notify(NoticeKind.Info, string.Create(CultureInfo.InvariantCulture,
                    $"Reloaded {m_fileName}: it changed outside the editor"));
            }

            return;
        }

        if (!m_conflictWarned)
        {
            m_conflictWarned = true;
            Context.Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                $"{m_fileName} changed outside the editor while it has edits here. Save asks before it overwrites that; Reload takes it"));
        }
    }

    /// Checks the code now (the page's own check), the problems shown in the list and on their
    /// lines.
    public void CheckNow()
    {
        using (GlobalProfiler.ProfileScope("Editor.CodeCheck"))
        {
            m_checkIn = 0.0f;
            m_found.Clear();
            if (m_read)
            {
                CheckCode(Text(), m_found);
            }
            else
            {
                m_found.Add(new CodeProblem(CodeSeverity.Error, (m_fileName.Length == 0)
                    ? "The asset names no source file"
                    : string.Create(CultureInfo.InvariantCulture,
                        $"The source file {m_fileName} is not there (the code cannot be edited)"),
                    string.Empty, 0, 0, false));
            }

            List<CodeDiagnostic> marks = [];
            foreach (CodeProblem p in m_found)
            {
                if ((p.File.Length == 0) && m_read && (m_code != null))
                {
                    marks.Add(new CodeDiagnostic(RangeOf(p), p.Severity, p.Message));
                }
            }

            m_code?.SetDiagnostics([.. marks]);
            if (m_problems != null)
            {
                m_problems.SetClean(m_read ? CleanSummary() : string.Empty);
                m_problems.Show([.. m_found]);
            }

            OnCodeChecked();
        }
    }

    /// Takes the code to `problem` (its own code's: an include's has no place here).
    public void GoTo(CodeProblem problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        if ((m_code == null) || (problem.File.Length > 0))
        {
            return;
        }

        m_code.SetCaret(new CodePosition(problem.Line,
            problem.AtColumn ? problem.Column : 0));
        m_code.ScrollToCaret();
        m_code.RequestFocus();
    }

    public void ShowLine(uint line, uint column)
    {
        if (m_code == null)
        {
            return;
        }

        m_code.SetCaret(new CodePosition((line > 0) ? line - 1 : 0,
            (column > 0) ? column - 1 : 0));
        m_code.ScrollToCaret();
        m_code.RequestFocus();
    }

    /// The code (as read, without a code editor).
    public string Text() => (m_code != null) ? m_code.GetText() : m_saved;

    /// What the Beef's destructor did: what of the code calls back here goes first.
    public override void Detach()
    {
        if (m_code != null)
        {
            _ = m_code.RemoveEventListener(m_keyListener);
            m_code.Document?.RemoveChangeListener(m_listener);
        }

        base.Detach();
    }

    /// Colours the code as `languageId` (the derived page's, once it knows it) and checks it, so the
    /// page opens with its problems.
    protected void OpenCode(string languageId)
    {
        if ((m_code != null) && (Services.Languages != null))
        {
            m_code.SetLanguage(Services.Languages.Find(languageId));
        }

        CheckNow();
    }

    /// What the page's check of `text` finds (a compile's errors), appended.
    protected abstract void CheckCode(string text, List<CodeProblem> outProblems);

    /// After each check (a status, a preview following the code).
    protected virtual void OnCodeChecked()
    {
    }

    /// What the problems line says when the check found none (empty: "No problems"); asked after
    /// CheckCode.
    protected virtual string CleanSummary() => string.Empty;

    /// A check a moment from now, as after an edit (a page's other code changed: a sheet's preview
    /// markup).
    protected void CheckSoon() => m_checkIn = CheckDelay;

    /// A source file's text; false when it does not read.
    private static bool TryReadText(string path, out string text)
    {
        List<byte> bytes = [];
        if (FileSystem.ReadFile(path, bytes).IsError)
        {
            text = string.Empty;
            return false;
        }

        text = Encoding.UTF8.GetString(bytes.ToArray());
        return true;
    }

    private static bool TryWriteText(string path, string text) =>
        FileSystem.WriteFile(path, Encoding.UTF8.GetBytes(text)).IsOk;

    private static bool IsWordByte(char c) =>
        ((c >= 'a') && (c <= 'z')) || ((c >= 'A') && (c <= 'Z')) || ((c >= '0') && (c <= '9'))
        || (c == '_') || (c >= 0x80);

    /// The source file as it now stands is the one the page knows: no refused Save, no warning
    /// given.
    private void RememberSourceFile()
    {
        _ = FileSystem.TryStat(m_sourcePath, out m_diskSize, out m_diskTime);
        m_refusedSaveHash = 0;
        m_conflictWarned = false;
    }

    // Where a problem is marked: the word at its place, or one character; its line's text when the
    // check named no column.
    private CodeRange RangeOf(CodeProblem p)
    {
        CodeDocument doc = m_code!.Document!;
        uint l = (doc.LineCount == 0) ? 0 : System.Math.Min(p.Line, doc.LineCount - 1);
        string text = doc.LineText(l);
        if (!p.AtColumn)
        {
            int first = 0;
            while ((first < text.Length) && ((text[first] == ' ') || (text[first] == '\t')))
            {
                ++first;
            }

            return new CodeRange(new CodePosition(l, (uint)first),
                new CodePosition(l, (uint)text.Length));
        }

        int c = System.Math.Min((int)p.Column, text.Length);
        int end = c;
        while ((end < text.Length) && IsWordByte(text[end]))
        {
            ++end;
        }

        if ((end == c) && (end < text.Length))
        {
            ++end;
        }

        return new CodeRange(new CodePosition(l, (uint)c), new CodePosition(l, (uint)end));
    }

    private void CodeChanged()
    {
        // Typing merged into a step already on the stack changes the code too.
        MarkDirty();
        m_checkIn = CheckDelay;
        if (m_stepping)
        {
            return;
        }

        int steps = m_code!.Document!.UndoCount;
        if (steps > m_steps)
        {
            _ = Commands.Execute(new CodeStepCommand(this));
        }

        m_steps = steps;
    }

    private void Step(TextEditCommand command)
    {
        if (m_code == null)
        {
            return;
        }

        m_stepping = true;
        _ = m_code.Run(command);
        m_stepping = false;

        // Typing after an undo starts a step of its own.
        m_code.Document!.BreakMerge();
        m_steps = m_code.Document.UndoCount;
        m_checkIn = CheckDelay;
    }

    // One of the code's steps on the page's stack: done when pushed (the code did it), its undo and
    // redo the code's.
    private sealed class CodeStepCommand : EditorCommand
    {
        private readonly CodeAssetPage m_page;

        private bool m_done;

        public CodeStepCommand(CodeAssetPage page) => m_page = page;

        public override string TypeId => "code_text";

        public override bool Execute()
        {
            if (m_done)
            {
                m_page.Step(TextEditCommand.Redo);
            }

            m_done = true;
            return true;
        }

        public override void Undo() => m_page.Step(TextEditCommand.Undo);
    }
}
