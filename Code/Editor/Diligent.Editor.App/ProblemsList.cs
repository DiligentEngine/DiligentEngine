using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.GUI;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

// What a code page's check found, under its code: a line saying how many errors and warnings there
// are ("No problems" when none), then a row each, its severity's icon, its place ("12:4", the file
// before it when the problem is in another, a shader's include) and its message, errors first.
// Choosing a row, by a click or the arrow keys, tells the page, which takes its code there. It
// replaces the old pages' error boxes, inert text, and the GUI page's one-line status. The editor's,
// as a part of its kit, until something outside the editor needs it. It fills a panel of the page's
// markup.

/// One thing a check found.
public sealed class CodeProblem
{
    public CodeSeverity Severity = CodeSeverity.Error;

    public string Message = string.Empty;

    /// Empty: the page's own code; else the file it is in (an include).
    public string File = string.Empty;

    /// From 0.
    public uint Line;

    /// From 0.
    public uint Column;

    /// False: the check named the line alone (the whole of it is marked).
    public bool AtColumn = true;

    public CodeProblem()
    {
    }

    public CodeProblem(CodeSeverity severity, string message, string file, uint line, uint column,
        bool atColumn = true)
    {
        Severity = severity;
        Message = message;
        File = file;
        Line = line;
        Column = column;
        AtColumn = atColumn;
    }

    /// The problems a code editor's diagnostics are (its own code's), appended.
    public static void Of(IReadOnlyList<CodeDiagnostic> diagnostics,
        List<CodeProblem> outProblems)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(outProblems);
        foreach (CodeDiagnostic d in diagnostics)
        {
            outProblems.Add(new CodeProblem(d.Severity, d.Message, string.Empty,
                d.Range.Start.Line, d.Range.Start.Column));
        }
    }
}

[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class ProblemsList
{
    private readonly List<CodeProblem> m_problems = [];

    private readonly Model m_model;

    private readonly Label m_summary;

    private readonly ListView m_list;

    /// SetClean's.
    private string m_clean = string.Empty;

    private System.Action<CodeProblem>? m_onChoose;

    private uint m_clickListener;

    /// Fills `host` (a panel of the page's markup): its summary, then its list.
    public ProblemsList(UIWidget host)
    {
        ArgumentNullException.ThrowIfNull(host);
        m_model = new Model(this);
        host.AddClass("problems");
        m_summary = new Label();
        m_summary.AddClass("problems-summary");
        host.AddChild(m_summary);
        m_list = new ListView();
        m_list.AddClass("problems-list");
        RowFactory rows = new RowFactory
        {
            Create = type => MakeRow(),
            Bind = BindRow,
        };
        m_list.SetRowFactory(rows);
        m_list.Model = m_model;

        // A row chosen by the keys or a click goes there; a click on the chosen one again too.
        m_list.SetOnSelectionChanged(Choose);
        m_list.SetOnActivated(Choose);
        m_clickListener = m_list.AddEventListener(EventType.MouseClick,
            e => Choose(new ModelIndex { Row = m_list.CurrentItem, Column = 0 }));
        host.AddChild(m_list);
        Show([]);
    }

    public IReadOnlyList<CodeProblem> Problems => m_problems;

    public ListView List => m_list;

    /// What a row says where it is ("12:4", "Common.hlsli 3:1", "12" for a line alone).
    public static string PlaceOf(CodeProblem p)
    {
        ArgumentNullException.ThrowIfNull(p);
        StringBuilder text = new StringBuilder();
        if (p.File.Length > 0)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{new string(CorePath.Filename(p.File))} ");
        }

        _ = p.AtColumn
            ? text.Append(CultureInfo.InvariantCulture, $"{p.Line + 1}:{p.Column + 1}")
            : text.Append(CultureInfo.InvariantCulture, $"{p.Line + 1}");
        return text.ToString();
    }

    /// Shows `problems` (copied), errors first, each kind in its place's order.
    public void Show(ReadOnlySpan<CodeProblem> problems)
    {
        m_problems.Clear();
        foreach (CodeProblem p in problems)
        {
            m_problems.Add(new CodeProblem(p.Severity, p.Message, p.File, p.Line, p.Column,
                p.AtColumn));
        }

        // Errors, then warnings, then the rest; by file (its own first), line and column.
        for (int i = 1; i < m_problems.Count; i++)
        {
            for (int j = i; (j > 0) && Before(m_problems[j], m_problems[j - 1]); j--)
            {
                (m_problems[j], m_problems[j - 1]) = (m_problems[j - 1], m_problems[j]);
            }
        }

        m_summary.Text = Summary();
        m_model.Reset();
    }

    /// Told of the problem chosen, to take its code there.
    public void SetOnChoose(System.Action<CodeProblem>? onChoose) => m_onChoose = onChoose;

    /// What the summary says with no problems (empty: "No problems"): what a page's check found
    /// good (the class a script compiles). Said at the next Show.
    public void SetClean(string text) => m_clean = text;

    /// "No problems" (or what SetClean said), "1 error", "2 errors, 1 warning".
    public string Summary()
    {
        if (m_problems.Count == 0)
        {
            return (m_clean.Length == 0) ? "No problems" : m_clean;
        }

        int errors = 0;
        int warnings = 0;
        int others = 0;
        foreach (CodeProblem p in m_problems)
        {
            if (p.Severity == CodeSeverity.Error)
            {
                errors++;
            }
            else if (p.Severity == CodeSeverity.Warning)
            {
                warnings++;
            }
            else
            {
                others++;
            }
        }

        StringBuilder text = new StringBuilder();
        Count(text, errors, "error", "errors");
        Count(text, warnings, "warning", "warnings");
        Count(text, others, "note", "notes");
        return text.ToString();
    }

    public void Choose(ModelIndex index)
    {
        if ((index.Row < 0) || (index.Row >= m_problems.Count) || (m_onChoose == null))
        {
            return;
        }

        m_onChoose(m_problems[index.Row]);
    }

    /// What the Beef's destructor did: the list no longer calls back here.
    public void Detach()
    {
        _ = m_list.RemoveEventListener(m_clickListener);
        m_clickListener = 0;
        m_list.Model = null;
    }

    private static void Count(StringBuilder text, int count, string one, string many)
    {
        if (count == 0)
        {
            return;
        }

        if (text.Length > 0)
        {
            _ = text.Append(", ");
        }

        _ = text.Append(CultureInfo.InvariantCulture,
            $"{count} {((count == 1) ? one : many)}");
    }

    private static int Rank(CodeSeverity severity) =>
        (severity == CodeSeverity.Error) ? 0 : ((severity == CodeSeverity.Warning) ? 1 : 2);

    private static bool Before(CodeProblem a, CodeProblem b)
    {
        if (Rank(a.Severity) != Rank(b.Severity))
        {
            return Rank(a.Severity) < Rank(b.Severity);
        }

        if ((a.File.Length == 0) != (b.File.Length == 0))
        {
            return a.File.Length == 0;
        }

        if (a.File != b.File)
        {
            return string.CompareOrdinal(a.File, b.File) < 0;
        }

        return (a.Line != b.Line) ? (a.Line < b.Line) : (a.Column < b.Column);
    }

    private static Panel MakeRow()
    {
        Panel row = new Panel();
        row.AddClass("problem-row");
        GUI.Image icon = new GUI.Image();
        icon.AddClass("problem-icon");
        Label place = new Label();
        place.AddClass("problem-place");
        place.AddClass("mono");
        Label message = new Label();
        message.AddClass("problem-message");
        row.AddChild(icon);
        row.AddChild(place);
        row.AddChild(message);
        return row;
    }

    private void BindRow(Node node, ModelIndex index)
    {
        if ((node is not UIWidget row) || (index.Row < 0) || (index.Row >= m_problems.Count)
            || (row.ChildCount < 3))
        {
            return;
        }

        CodeProblem p = m_problems[index.Row];
        if (row.GetChildAt(0) is GUI.Image icon)
        {
            string name = (p.Severity == CodeSeverity.Error)
                ? "error"
                : ((p.Severity == CodeSeverity.Warning) ? "warning" : "info");
            icon.Source = string.Create(CultureInfo.InvariantCulture,
                $"Editor/Icons/{name}.svg");
        }

        if (row.GetChildAt(1) is Label place)
        {
            place.Text = PlaceOf(p);
        }

        if (row.GetChildAt(2) is Label message)
        {
            message.Text = p.Message;

            // A long one is cut where the row ends.
            message.Tooltip = p.Message;
        }

        foreach (string s in (string[])["error", "warning", "info", "hint"])
        {
            row.RemoveClass(s);
        }

        row.AddClass(Coding.CodeSeverityName(p.Severity));
    }

    // The problems as the list's rows.
    private sealed class Model : IModel
    {
        private readonly ProblemsList m_list;

        public Model(ProblemsList list) => m_list = list;

        public override int RowCount(ModelIndex parent) =>
            parent.IsValid ? 0 : m_list.m_problems.Count;

        public override int ColumnCount() => 1;

        public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display) =>
            ((role != ModelRole.Display) || (index.Row < 0)
                || (index.Row >= m_list.m_problems.Count))
                ? default
                : new Variant(m_list.m_problems[index.Row].Message);

        public void Reset() => NotifyReset();
    }
}
