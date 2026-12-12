using System;
using System.Collections.Generic;
using Diligent.Editor.App;
using Diligent.GUI;

namespace Diligent.Editor.GUI;

/// What the GUI asset page shares with a test: the markup a sheet first previews over, the name its
/// problems go under, and the cook's diagnostics as the page's problems.
public static class GuiPages
{
    /// What a sheet is previewed over with nothing chosen yet: a little of everything a sheet
    /// styles.
    public const string StockPreviewMarkup = """
        <Panel class="page" flex-direction="column" gap="8" padding="16">
            <Label class="title" text="Title"/>
            <Label text="Body text."/>
            <Button text="Button"/>
            <CheckBox text="Check box"/>
            <Slider/>
        </Panel>

        """;

    /// How the problems list names the preview markup's problems (a sheet's page).
    public const string PreviewMarkupName = "preview markup";

    /// The cook's diagnostics as the page's problems, `file` the code they are in (empty: the
    /// page's own), appended. `found` stays the caller's.
    public static void AddProblems(List<GuiDiagnostic> found, string file,
        List<CodeProblem> outProblems)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(outProblems);

        foreach (GuiDiagnostic d in found)
        {
            // The cook names lines: the whole of each is marked.
            outProblems.Add(new CodeProblem(
                (d.Level == GuiDiagnostic.Severity.Error)
                    ? CodeSeverity.Error
                    : CodeSeverity.Warning,
                d.Message, file, (d.Line > 0) ? d.Line - 1 : 0, 0, false));
        }
    }
}
