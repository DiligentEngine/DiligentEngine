namespace Diligent.Behavior.Pipeline.Tests;

using System;
using Xunit;

/// Reading MSBuild's verdict back out of its output.
///
/// EVERY LINE HERE IS ONE A BUILD REALLY PRINTS, copied from a build rather than invented: the
/// compiler's position form, the SDK's fileless refusals, the project suffix MSBuild appends, and
/// the prose that must NOT be mistaken for a diagnostic.
public class BuildDiagnosticsTests
{
    [Fact]
    public void ACompilerErrorCarriesItsFileLineAndColumn()
    {
        BehaviorBuildDiagnostic? d = BehaviorBuildDiagnostics.ParseLine(
            @"C:\Game\Code\Turret.cs(42,9): error CS0103: The name 'spin' does not exist in the current context");

        Assert.NotNull(d);
        Assert.Equal(BehaviorBuildSeverity.Error, d!.Severity);
        Assert.Equal(@"C:\Game\Code\Turret.cs", d.File);
        Assert.Equal(42, d.Line);
        Assert.Equal(9, d.Column);
        Assert.Equal("CS0103", d.Code);
        Assert.Equal("The name 'spin' does not exist in the current context", d.Message);
    }

    /// The trimmer and the AOT compiler put a subcategory before the severity, as MSBuild's
    /// canonical form allows: a NativeAOT publish's warnings, which name what the player would
    /// lose, are read like any other.
    [Fact]
    public void ATrimAnalysisWarningIsAWarningWithItsPlaceAndCode()
    {
        BehaviorBuildDiagnostic? d = BehaviorBuildDiagnostics.ParseLine(
            "/work/Game/Code/Core/C.cs(4): Trim analysis warning IL2057: X.C.Count(String): Unrecognized value passed to the parameter 'typeName' of method 'System.Type.GetType(String)'. It's not possible to guarantee the availability of the target type. [/work/Game/Code/Player/Player.csproj]");

        Assert.NotNull(d);
        Assert.Equal(BehaviorBuildSeverity.Warning, d!.Severity);
        Assert.Equal("/work/Game/Code/Core/C.cs", d.File);
        Assert.Equal(4, d.Line);
        Assert.Equal("IL2057", d.Code);
        Assert.StartsWith("X.C.Count(String): Unrecognized value", d.Message, StringComparison.Ordinal);
    }

    /// Words before "warning" that no code follows are prose, a subcategory or not.
    [Fact]
    public void WordsBeforeASeverityWithNoCodeAreNotADiagnostic()
    {
        Assert.Null(BehaviorBuildDiagnostics.ParseLine(
            "  Restored: the cache warning was cleared for the project."));
    }

    [Fact]
    public void TheProjectMsbuildAppendsIsDropped()
    {
        BehaviorBuildDiagnostic? d = BehaviorBuildDiagnostics.ParseLine(
            @"C:\Game\Code\Turret.cs(7,13): warning CS0168: The variable 'unused' is declared but never used [C:\Game\Game.csproj]");

        Assert.NotNull(d);
        Assert.Equal(BehaviorBuildSeverity.Warning, d!.Severity);
        Assert.Equal("CS0168", d.Code);

        // The message ends at the message: the project it came through is not part of it.
        Assert.Equal("The variable 'unused' is declared but never used", d.Message);
    }

    [Fact]
    public void ADiagnosticWithNoPositionIsStillADiagnostic()
    {
        // The SDK's own refusals arrive this way, and a build that failed for one of them would
        // otherwise report no reason at all.
        BehaviorBuildDiagnostic? d = BehaviorBuildDiagnostics.ParseLine(
            "error NETSDK1045: The current .NET SDK does not support targeting .NET 12.0.");

        Assert.NotNull(d);
        Assert.Equal(BehaviorBuildSeverity.Error, d!.Severity);
        Assert.Equal(string.Empty, d.File);
        Assert.Equal(0, d.Line);
        Assert.Equal("NETSDK1045", d.Code);
    }

    [Fact]
    public void AFileWithoutAPositionKeepsItsFile()
    {
        BehaviorBuildDiagnostic? d = BehaviorBuildDiagnostics.ParseLine(
            @"C:\Game\Game.csproj: error MSB3644: The reference assemblies for .NETFramework were not found");

        Assert.NotNull(d);
        Assert.Equal(@"C:\Game\Game.csproj", d!.File);
        Assert.Equal(0, d.Line);
        Assert.Equal("MSB3644", d.Code);
    }

    [Fact]
    public void ALineNumberWithoutAColumnIsRead()
    {
        BehaviorBuildDiagnostic? d = BehaviorBuildDiagnostics.ParseLine(
            "Turret.cs(42): error CS1002: ; expected");

        Assert.NotNull(d);
        Assert.Equal("Turret.cs", d!.File);
        Assert.Equal(42, d.Line);
        Assert.Equal(0, d.Column);
    }

    [Fact]
    public void ProseIsNotADiagnostic()
    {
        // "error" occurs in ordinary output, and a parser that took every line containing it would
        // invent failures out of a build's own commentary.
        Assert.Null(BehaviorBuildDiagnostics.ParseLine("  Determining projects to restore..."));
        Assert.Null(BehaviorBuildDiagnostics.ParseLine("Build succeeded with 1 error(s)"));
        Assert.Null(BehaviorBuildDiagnostics.ParseLine("Turret.cs(42,9) error CS0103: no colon"));
        Assert.Null(BehaviorBuildDiagnostics.ParseLine(string.Empty));
    }

    [Fact]
    public void TheWholeOutputKeepsOrderAndRepeats()
    {
        string output = string.Join('\n',
        [
            "  Determining projects to restore...",
            @"C:\Game\A.cs(1,1): warning CS0169: unused field",
            @"C:\Game\B.cs(2,2): error CS0103: missing name",
            @"C:\Game\B.cs(2,2): error CS0103: missing name",
            "Build FAILED.",
        ]);

        System.Collections.Generic.List<BehaviorBuildDiagnostic> diagnostics =
            BehaviorBuildDiagnostics.Parse(output);

        // Three, not two: MSBuild repeats a diagnostic once per target framework, and collapsing
        // the repeat would make a two framework build look like a one framework build.
        Assert.Equal(3, diagnostics.Count);
        Assert.Equal(BehaviorBuildSeverity.Warning, diagnostics[0].Severity);
        Assert.Equal("CS0103", diagnostics[2].Code);
    }

    [Fact]
    public void AResultWithOnlyWarningsHasNoErrors()
    {
        BehaviorBuildResult result = new BehaviorBuildResult
        {
            Succeeded = true,
            Diagnostics = BehaviorBuildDiagnostics.Parse(
                @"C:\Game\A.cs(1,1): warning CS0169: unused field"),
        };

        Assert.False(result.HasErrors);
        Assert.Single(result.Diagnostics);
    }
}
