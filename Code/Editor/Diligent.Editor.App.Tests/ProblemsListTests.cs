using System.Collections.Generic;
using Diligent.GUI;

using Xunit;

namespace Diligent.Editor.App.Tests;

/// The problems list: errors first in their places' order, the count said, a row chosen going to
/// its problem, and a code editor's diagnostics as its problems.
public class ProblemsListTests
{
    [Fact]
    public void ErrorsFirstInTheirPlacesOrderTheCountSaidARowChosenGoesToItsProblem()
    {
        SceneRoot root = GuiFixtures.NewScene();
        Panel host = new Panel();
        root.AddChild(host);

        ProblemsList problems = new ProblemsList(host);
        Assert.Equal("No problems", problems.Summary());

        // What the page's check found good.
        problems.SetClean("No problems: compiles class Hero");
        Assert.Equal("No problems: compiles class Hero", problems.Summary());
        problems.SetClean(string.Empty);

        CodeProblem[] found =
        [
            new CodeProblem(CodeSeverity.Warning, "unused variable", string.Empty, 2, 4, true),
            new CodeProblem(CodeSeverity.Error, "no such type", string.Empty, 9, 0, true),
            new CodeProblem(CodeSeverity.Error, "in the include", "Shaders/Common.hlsli", 0, 0,
                true),
            new CodeProblem(CodeSeverity.Error, "missing ;", string.Empty, 3, 7, true),
        ];

        problems.Show(found);
        Assert.Equal("3 errors, 1 warning", problems.Summary());

        IReadOnlyList<CodeProblem> shown = problems.Problems;
        Assert.Equal(4, shown.Count);

        // Its own code's errors by line, then an include's.
        Assert.Equal("missing ;", shown[0].Message);
        Assert.Equal("no such type", shown[1].Message);
        Assert.Equal("in the include", shown[2].Message);
        Assert.Equal(CodeSeverity.Warning, shown[3].Severity);
        Assert.Equal("4:8", ProblemsList.PlaceOf(shown[0]));
        Assert.Equal("Common.hlsli 1:1", ProblemsList.PlaceOf(shown[2]));

        // The check named the line alone.
        CodeProblem lineOnly = new CodeProblem(shown[0].Severity, shown[0].Message, shown[0].File,
            shown[0].Line, shown[0].Column, false);
        Assert.Equal("4", ProblemsList.PlaceOf(lineOnly));

        string chosen = string.Empty;
        problems.SetOnChoose(p => chosen = p.Message);
        problems.Choose(new ModelIndex(1, 0, -1));
        Assert.Equal("no such type", chosen);

        // No such row: nothing.
        problems.Choose(new ModelIndex(9, 0, -1));
        Assert.Equal("no such type", chosen);

        // A code editor's diagnostics are its own code's problems.
        // The Beef set the range's start in place; a C# property hands back a copy of a struct,
        // so the range is built.
        CodePosition at = new CodePosition(5, 2);
        CodeDiagnostic d = new CodeDiagnostic(new CodeRange(at, at), CodeSeverity.Warning,
            "shadowed");

        List<CodeProblem> fromEditor = [];
        CodeProblem.Of([d], fromEditor);
        Assert.Single(fromEditor);
        Assert.Equal(5u, fromEditor[0].Line);
        Assert.Equal(string.Empty, fromEditor[0].File);
        Assert.True(fromEditor[0].AtColumn);

        // A problem at its line alone stays so in the list.
        problems.Show([lineOnly]);
        Assert.False(problems.Problems[0].AtColumn);

        problems.Detach();
    }
}
