using System;
using System.Collections.Generic;
using System.IO;
using Diligent.Core.Logging;
using Xunit;

namespace Diligent.Behavior.Pipeline.Tests;

/// A REAL `dotnet build`, over a project this case writes.
///
/// Slow by nature, three of them in one case for that reason: a restore and a compile each, which
/// is seconds rather than the milliseconds every other case here costs. Worth paying once, because
/// the parser's cases prove only that MSBuild's words are read correctly and not that the build
/// runs, finds its output, or reports a real compiler's real complaint.
///
/// SCRATCH UNDER THE TEST'S OWN FOLDER, removed first and last: the battery runs suites in
/// parallel and a shared temporary path would have two of them building into one directory.
[Collection("BehaviorProjectBuild")]
public class ProjectBuilderTests
{
    private const string Scratch = "scratch_behavior_build";

    /// A process that exits while a child it started still holds its output is seen to exit at
    /// once: the build's worker nodes outlive it that way, and a wait that also waited for its
    /// output waited until the timeout.
    [Fact]
    public void AProcessIsSeenToExitWhileAChildStillHoldsItsOutput()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // the shell below is a POSIX one
        }

        System.Diagnostics.ProcessStartInfo start = new System.Diagnostics.ProcessStartInfo("sh")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("sleep 20 & echo started");
        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)!;
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        while (!BehaviorProjectBuilder.WaitForProcess(process, TestContext.Current.CancellationToken))
        {
            Assert.True(watch.ElapsedMilliseconds < 10000, "the exit was not seen");
        }

        BehaviorProjectBuilder.StopReading(process);
        Assert.True(watch.ElapsedMilliseconds < 10000);
    }

    /// A build's log that cannot be deleted (on Windows, still held by a build node outliving
    /// the build it was killed with) is left, and the build's caller goes on: a throw there, on a
    /// pool thread, took the whole editor down. A directory at the log's path fails the delete
    /// on every platform.
    [Fact]
    public void ALogThatCannotBeDeletedIsLeftWithoutAThrow()
    {
        string root = Fresh("held");
        string log = Path.Combine(root, "build.log");
        _ = Directory.CreateDirectory(log);
        BehaviorProjectBuilder.DeleteLog(log);
        Assert.True(Directory.Exists(log));
        string file = Path.Combine(root, "gone.log");
        File.WriteAllText(file, "x");
        BehaviorProjectBuilder.DeleteLog(file);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void AProjectThatCompilesBuildsAndItsAssemblyIsFound()
    {
        string root = Fresh("ok");
        string project = WriteProject(root, "Game",
            "public sealed class Turret { public float Spin = 2.0f; }");

        BehaviorBuildResult result = BehaviorProjectBuilder.Build(project, "Debug",
            Path.Combine(root, "out"), BehaviorProjectBuilder.DefaultTimeoutSeconds,
            TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, result.Output);
        Assert.False(result.HasErrors);

        // The assembly, where the output directory asked for it: the cook's next step cannot open
        // what the build will not name.
        Assert.NotEqual(string.Empty, result.AssemblyPath);
        Assert.True(File.Exists(result.AssemblyPath), result.AssemblyPath);
        Assert.Equal("Game.dll", Path.GetFileName(result.AssemblyPath));
    }

    /// A build its caller gives up on is STOPPED, not left to run: the editor cancels the build of
    /// a project's code as the project closes, and a build left behind kept compiling with nobody
    /// waiting for it. A build already cancelled when it starts stops at once, its process gone.
    [Fact]
    public void ACancelledBuildIsStopped()
    {
        string root = Fresh("cancelled");
        string project = WriteProject(root, "Game",
            "public sealed class Turret { public float Spin = 2.0f; }");

        using System.Threading.CancellationTokenSource cancel =
            new System.Threading.CancellationTokenSource();
        cancel.Cancel();
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        BehaviorBuildResult result = BehaviorProjectBuilder.Build(project, "Debug",
            Path.Combine(root, "out"), BehaviorProjectBuilder.DefaultTimeoutSeconds, cancel.Token);

        Assert.False(result.Succeeded);
        Assert.Contains("cancelled", result.Output, StringComparison.Ordinal);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), clock.Elapsed.ToString());
        Assert.False(File.Exists(Path.Combine(root, "out", "Game.dll")));
    }

    [Fact]
    public void ACompilerErrorComesBackAtItsSourceLine()
    {
        string root = Fresh("bad");

        // Line 3 column 44 by construction: the brace is missing, so the compiler reports where
        // it expected one. What is asserted is the FILE and that a line was given, since a
        // compiler is free to move a column between versions.
        string project = WriteProject(root, "Game", string.Join('\n',
        [
            "public sealed class Turret",
            "{",
            "    public void Fire() { int x = nosuchthing; }",
            "}",
        ]));

        BehaviorBuildResult result = BehaviorProjectBuilder.Build(project, "Debug",
            Path.Combine(root, "out"), BehaviorProjectBuilder.DefaultTimeoutSeconds,
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.True(result.HasErrors, result.Output);
        Assert.Equal(string.Empty, result.AssemblyPath);

        BehaviorBuildDiagnostic error = result.Diagnostics[0];
        Assert.Equal(BehaviorBuildSeverity.Error, error.Severity);
        Assert.EndsWith("Behavior.cs", error.File, StringComparison.Ordinal);
        Assert.True(error.Line > 0, error.ToString());
        Assert.StartsWith("CS", error.Code, StringComparison.Ordinal);
    }

    /// A build that succeeds with a warning says what the warning is, at its source line, not only
    /// how many there were.
    [Fact]
    public void ABuildThatSucceedsLogsItsWarnings()
    {
        string root = Fresh("warns");
        string project = WriteProject(root, "Game", string.Join('\n',
        [
            "public sealed class Turret",
            "{",
            "    public void Fire() { int unused = 0; }",
            "}",
        ]));

        CaptureLogger capture = new CaptureLogger();
        GlobalLogger.Init(capture);
        BehaviorBuildResult result;
        try
        {
            result = BehaviorProjectBuilder.Build(project, "Debug", Path.Combine(root, "out"),
                BehaviorProjectBuilder.DefaultTimeoutSeconds, TestContext.Current.CancellationToken);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }

        Assert.True(result.Succeeded, result.Output);
        BehaviorBuildDiagnostic warning = Assert.Single(result.Diagnostics);
        Assert.Equal(BehaviorBuildSeverity.Warning, warning.Severity);
        Assert.Contains(capture.Warnings, line => line.Contains(warning.Code, StringComparison.Ordinal)
            && line.Contains("Behavior.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void AMissingProjectIsRefusedWithoutRunningABuild()
    {
        BehaviorBuildResult result = BehaviorProjectBuilder.Build(
            Path.Combine(Fresh("absent"), "NotThere.csproj"), "Debug", string.Empty,
            BehaviorProjectBuilder.DefaultTimeoutSeconds, TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Single(result.Diagnostics);
        Assert.Contains("no project at", result.Diagnostics[0].Message, StringComparison.Ordinal);

        // A refusal that never started a process says so, rather than looking like a build that
        // returned nothing.
        Assert.Equal(-1, result.ExitCode);
    }

    /// A scratch directory of its own per case, emptied first.
    private static string Fresh(string name)
    {
        string path = Path.Combine(Scratch, name);
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }

        Directory.CreateDirectory(path);
        return path;
    }

    /// The warnings logged while it is the global logger.
    private sealed class CaptureLogger : ILogger
    {
        public LogLevel MinimumLogLevel { get; set; } = LogLevel.Trace;

        public string Name => "capture";

        public List<string> Warnings { get; } = [];

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Write(LogLevel logLevel, ReadOnlySpan<char> message)
        {
            if (logLevel == LogLevel.Warning)
            {
                lock (Warnings)
                {
                    Warnings.Add(message.ToString());
                }
            }
        }
    }

    /// A game-shaped project: one source file, nothing referenced, the engine's own target
    /// framework. NOT referencing Diligent.Behavior on purpose, since what is under test is the
    /// build and not the contract; the description layer's cases are the ones that need a real
    /// behaviour to reflect over.
    private static string WriteProject(string root, string name, string source)
    {
        File.WriteAllText(Path.Combine(root, "Behavior.cs"), source);
        string project = Path.Combine(root, name + ".csproj");
        File.WriteAllText(project, string.Join('\n',
        [
            "<Project Sdk=\"Microsoft.NET.Sdk\">",
            "  <PropertyGroup>",
            "    <TargetFramework>net11.0</TargetFramework>",
            "    <Nullable>enable</Nullable>",
            "    <ImplicitUsings>enable</ImplicitUsings>",

            // A game's project is its author's, so nothing here imposes the engine's analysers:
            // a warning in a game must not fail its build.
            "    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>",
            "    <EnableDefaultItems>true</EnableDefaultItems>",
            "  </PropertyGroup>",
            "</Project>",
        ]));
        return project;
    }
}
