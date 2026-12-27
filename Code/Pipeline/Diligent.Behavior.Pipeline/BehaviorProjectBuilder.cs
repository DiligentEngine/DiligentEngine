using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Diligent.Core.Logging;

namespace Diligent.Behavior.Pipeline;

/// Builds a game's own C# project with `dotnet build`.
///
/// DECISION 34 OWES THREE THINGS and this is the first: the build, with its errors at their source
/// line. The second is the description of what the build produced, the third the collectible
/// context that lets a rebuild replace it.
///
/// THE SDK ON THE PATH IS THE SDK USED. The editor ships no compiler and looks for none: a game's
/// project is an ordinary .csproj and `dotnet` builds it the way its author would at a prompt, so
/// a project that builds in an IDE builds here and one that does not fails with the same words. A
/// missing SDK is therefore a diagnostic rather than a crash.
public static class BehaviorProjectBuilder
{
    /// How long a build may take before it is abandoned. A cold restore of a project with package
    /// references is slow, and a hung MSBuild node would otherwise hold a cook for ever.
    public const int DefaultTimeoutSeconds = 600;

    /// Builds `projectPath` and answers what it printed, parsed.
    ///
    /// `configuration` is the build's, Debug by default: a game's behaviours are edited and
    /// reloaded, so symbols matter more than speed. `outputDirectory` is where the assembly is
    /// asked to land; empty leaves the project's own.
    public static BehaviorBuildResult Build(string projectPath, string configuration = "Debug",
        string outputDirectory = "", int timeoutSeconds = DefaultTimeoutSeconds,
        CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectPath);

        if (!File.Exists(projectPath))
        {
            return Refused($"no project at '{projectPath}'");
        }

        // FULL PATH, because the working directory is the project's own: a relative path would
        // then be resolved against it a second time and MSBuild would answer MSB1009, "Project
        // file does not exist", about a file that does.
        string fullProjectPath = Path.GetFullPath(projectPath);

        // THE OUTPUT DIRECTORY TOO, and for the same reason: `-o` is resolved against the working
        // directory, which is the project's, while a caller named it relative to its own. Made
        // absolute once here so the build and the search below agree about where it is.
        string fullOutputDirectory = (outputDirectory.Length != 0)
            ? Path.GetFullPath(outputDirectory)
            : string.Empty;

        BehaviorBuildResult run = Run(["build"], fullProjectPath,
            Path.GetFileName(fullProjectPath), configuration, fullOutputDirectory, timeoutSeconds,
            cancel);
        if (!run.Succeeded)
        {
            return run;
        }

        string assembly = FindAssembly(fullProjectPath, configuration, fullOutputDirectory);
        return new BehaviorBuildResult
        {
            Succeeded = true,
            AssemblyPath = assembly,
            AssemblyPaths = (assembly.Length != 0) ? [assembly] : [],
            Diagnostics = run.Diagnostics,
            Output = run.Output,
            ExitCode = run.ExitCode,
        };
    }

    /// Publishes `projectPath`, an application, for `runtimeIdentifier` into `outputDirectory`: what
    /// an export does with the player it generates. Framework-dependent unless the project itself
    /// asks for NativeAOT, which a project sets in its own file and never here: a property given on
    /// the command line reaches every project the build touches, a source generator's included,
    /// and NativeAOT there fails the publish. Runs like a build: one at a time, its words from a
    /// log file, stopped when `cancel` is.
    public static BehaviorBuildResult Publish(string projectPath, string configuration,
        string runtimeIdentifier, string outputDirectory,
        int timeoutSeconds = DefaultTimeoutSeconds, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectPath);
        ArgumentException.ThrowIfNullOrEmpty(runtimeIdentifier);
        ArgumentException.ThrowIfNullOrEmpty(outputDirectory);
        if (!File.Exists(projectPath))
        {
            return Refused($"no project at '{projectPath}'");
        }

        string fullProjectPath = Path.GetFullPath(projectPath);
        return Run(["publish", "-r", runtimeIdentifier], fullProjectPath,
            Path.GetFileName(fullProjectPath), configuration, Path.GetFullPath(outputDirectory),
            timeoutSeconds, cancel);
    }

    /// Builds `projects` together, in ONE build: the projects of a project's own plugin parts
    /// share the engine they reference, and a build each would check all of it again each time.
    /// They go into a solution of their own for the build, written to the temporary folder and
    /// removed after; each lands in its own output, where the answer's AssemblyPaths find it.
    public static BehaviorBuildResult BuildAll(IReadOnlyList<string> projects,
        string configuration = "Debug", int timeoutSeconds = DefaultTimeoutSeconds,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(projects);
        if (projects.Count == 1)
        {
            return Build(projects[0], configuration, string.Empty, timeoutSeconds, cancel);
        }

        List<string> full = [];
        StringBuilder solution = new StringBuilder("<Solution>\n");
        foreach (string project in projects)
        {
            if (!File.Exists(project))
            {
                return Refused($"no project at '{project}'");
            }

            string path = Path.GetFullPath(project);
            full.Add(path);
            _ = solution.Append("  <Project Path=\"").Append(path).Append("\" />\n");
        }

        _ = solution.Append("</Solution>\n");
        string solutionPath = Path.Combine(Path.GetTempPath(),
            $"diligent-build-{Guid.NewGuid():N}.slnx");
        File.WriteAllText(solutionPath, solution.ToString());
        try
        {
            List<string> names = full.ConvertAll(Path.GetFileName)!;
            BehaviorBuildResult run = Run(["build"], solutionPath, string.Join("', '", names),
                configuration,
                string.Empty, timeoutSeconds, cancel);
            if (!run.Succeeded)
            {
                return run;
            }

            List<string> assemblies = [];
            foreach (string project in full)
            {
                assemblies.Add(FindAssembly(project, configuration, string.Empty));
            }

            return new BehaviorBuildResult
            {
                Succeeded = true,
                AssemblyPaths = assemblies,
                Diagnostics = run.Diagnostics,
                Output = run.Output,
                ExitCode = run.ExitCode,
            };
        }
        finally
        {
            File.Delete(solutionPath);
        }
    }

    /// One `dotnet build` of `target` (a project or a solution, a full path), its diagnostics read
    /// from a log file once it exits; `label` is what the log line calls it.
    ///
    /// NOT FROM ITS OUTPUT, which is the point. MSBuild's worker nodes and the compiler server are
    /// reused across builds, which is most of what makes a build quick, and they outlive the build
    /// holding its output: a caller that waited for that output to end waited on them, and a
    /// finished build held the editor's open until the timeout. So the build's own words go to
    /// a file logger, the output is drained and never waited on, and the wait is for the process.
    private static BehaviorBuildResult Run(IReadOnlyList<string> command, string target,
        string label, string configuration, string outputDirectory, int timeoutSeconds,
        CancellationToken cancel)
    {
        // ONE BUILD AT A TIME in this process. Two builds at once write the same outputs: a game's
        // own, and inside a checkout the engine's, which every game references by project. The
        // cook describing a game's classes and the editor reloading its code, or two cook workers,
        // then fail each other's copies ("being used by another process"). A build waiting here
        // finds what the one before it built up to date, so the wait is short.
        try
        {
            BuildGate.Wait(cancel);
        }
        catch (OperationCanceledException)
        {
            return Refused("the build was cancelled before it started");
        }

        try
        {
            return RunAlone(command, target, label, configuration, outputDirectory, timeoutSeconds,
                cancel);
        }
        finally
        {
            _ = BuildGate.Release();
        }
    }

    private static readonly SemaphoreSlim BuildGate = new SemaphoreSlim(1, 1);

    private static BehaviorBuildResult RunAlone(IReadOnlyList<string> command, string target,
        string label, string configuration, string outputDirectory, int timeoutSeconds,
        CancellationToken cancel)
    {
        string log = Path.Combine(Path.GetTempPath(), $"diligent-build-{Guid.NewGuid():N}.log");
        ProcessStartInfo start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(target) ?? ".",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        // NO MSBUILD SERVER: it builds in a process of its own, which a stopped build (a
        // cancelled one, a closed editor's) leaves building with nobody waiting for it. The
        // reused worker nodes, the build's own children, are what keep it quick, and they stay.
        start.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";

        // The canonical diagnostic line is what this parses, and the file logger writes it at
        // any verbosity; quiet keeps everything else out of the way.
        foreach (string argument in command)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (string argument in new[]
            { target, "-c", configuration, "--nologo", "-noConsoleLogger",
                "-fileLogger", $"-fileLoggerParameters:LogFile={log};Verbosity=quiet" })
        {
            start.ArgumentList.Add(argument);
        }

        if (outputDirectory.Length != 0)
        {
            start.ArgumentList.Add("-o");
            start.ArgumentList.Add(outputDirectory);
        }

        StringBuilder output = new StringBuilder();
        int exitCode;
        try
        {
            using Process? process = Process.Start(start);
            if (process == null)
            {
                return Refused("dotnet could not be started");
            }

            // DRAINED, so a build that prints more than a pipe holds is never blocked writing it.
            process.OutputDataReceived += (_, e) => Append(output, e.Data);
            process.ErrorDataReceived += (_, e) => Append(output, e.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            // In slices, so a cancelled build (its editor closing, its project closed) is
            // STOPPED, not left to run on: the process tree goes, its worker nodes with it.
            long began = Environment.TickCount64;
            long deadline = began + (timeoutSeconds * 1000L);
            while (!WaitForProcess(process, cancel))
            {
                bool cancelled = cancel.IsCancellationRequested;
                if (!cancelled && (Environment.TickCount64 < deadline))
                {
                    continue;
                }

                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // It exited between the wait and the kill, which is the outcome asked for.
                }

                // The kill is asynchronous: the tree's nodes still hold the log until they go.
                _ = process.WaitForExit(5000);
                DeleteLog(log);
                return Refused(cancelled
                    ? "the build was cancelled and stopped"
                    : $"the build did not finish within {timeoutSeconds} seconds and was stopped");
            }

            exitCode = process.ExitCode;
            StopReading(process);
            GlobalLogger.Log(LogLevel.Information,
                $"Behavior: {command[0]} of '{label}' exited after {(Environment.TickCount64 - began) / 1000.0:F1} s");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No dotnet on the path: a failure about the machine rather than the game.
            return Refused("dotnet is not on the PATH, so a game's behaviours cannot be built");
        }

        // The log, and what the process said outside it (a refusal before any logger was up).
        string text = File.Exists(log) ? File.ReadAllText(log) : string.Empty;
        DeleteLog(log);
        lock (output)
        {
            text += output.ToString();
        }

        List<BehaviorBuildDiagnostic> diagnostics = BehaviorBuildDiagnostics.Parse(text);
        bool succeeded = exitCode == 0;

        GlobalLogger.Log(succeeded ? LogLevel.Information : LogLevel.Error,
            $"Behavior: {command[0]} of '{label}' "
            + $"{(succeeded ? "succeeded" : "failed")} with {diagnostics.Count} diagnostic(s)");

        // Every diagnostic at its source line, whatever the outcome: an author whose game does not
        // compile reads why in the editor, and a warning in a build that succeeded is read too.
        foreach (BehaviorBuildDiagnostic diagnostic in diagnostics)
        {
            GlobalLogger.Log(
                (diagnostic.Severity == BehaviorBuildSeverity.Error)
                    ? LogLevel.Error
                    : LogLevel.Warning,
                $"Behavior: {diagnostic}");
        }

        return new BehaviorBuildResult
        {
            Succeeded = succeeded,
            Diagnostics = diagnostics,
            Output = text,
            ExitCode = exitCode,
        };
    }

    private static void Append(StringBuilder output, string? line)
    {
        if (line != null)
        {
            // Two reader threads, one builder: the lock is what keeps a line whole.
            lock (output)
            {
                output.Append(line).Append('\n');
            }
        }
    }

    /// A refusal that never reached a compiler, shaped as a diagnostic so a caller reports one
    /// kind of thing rather than two.
    private static BehaviorBuildResult Refused(string message) => new BehaviorBuildResult
    {
        Succeeded = false,
        Diagnostics =
        [
            new BehaviorBuildDiagnostic
            {
                Severity = BehaviorBuildSeverity.Error,
                Message = message,
            },
        ],
        Output = message,
        ExitCode = -1,
    };

    /// The assembly a successful build produced: the output directory when one was asked for, else
    /// bin/{configuration}/{tfm}/{name}.dll. NEWEST WINS, because a project may target several
    /// frameworks and only one of them is the editor's to load.
    private static string FindAssembly(string projectPath, string configuration,
        string outputDirectory)
    {
        string name = Path.GetFileNameWithoutExtension(projectPath);
        string projectDirectory = Path.GetDirectoryName(Path.GetFullPath(projectPath)) ?? ".";
        string searchRoot = (outputDirectory.Length != 0)
            ? outputDirectory
            : Path.Combine(projectDirectory, "bin", configuration);
        if (!Directory.Exists(searchRoot))
        {
            return string.Empty;
        }

        string best = string.Empty;
        DateTime newest = DateTime.MinValue;
        foreach (string candidate in Directory.EnumerateFiles(searchRoot, name + ".dll",
            SearchOption.AllDirectories))
        {
            DateTime written = File.GetLastWriteTimeUtc(candidate);
            if (written > newest)
            {
                newest = written;
                best = candidate;
            }
        }

        return best;
    }

    /// Deletes a build's log, which a build node or the compiler server outliving the build can
    /// still hold on Windows. A log left in the temp folder costs nothing; a throw here, on a
    /// pool thread, took the whole editor down.
    internal static void DeleteLog(string log)
    {
        try
        {
            File.Delete(log);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GlobalLogger.Log(LogLevel.Debug, $"BehaviorProjectBuilder: the build log {log} is still held and was left: {e.Message}");
        }
    }

    /// Whether `process` has exited, waiting up to a tenth of a second (less when cancelled).
    ///
    /// ON THE PROCESS ALONE. Its worker nodes outlive it holding the output pipes it handed them;
    /// a wait that also waited for those pipes to close (WaitForExit(int), on Windows) answered
    /// no until the timeout, and an editor waited minutes on a build that had finished in seconds.
    internal static bool WaitForProcess(Process process, CancellationToken cancel)
    {
        if (process.HasExited)
        {
            return true;
        }

        _ = cancel.WaitHandle.WaitOne(100);
        return process.HasExited;
    }

    /// Stops reading an exited process's output once what it wrote has had a moment to arrive:
    /// what a worker node still holds open would otherwise keep the readers waiting on it.
    internal static void StopReading(Process process)
    {
        Thread.Sleep(200);
        try
        {
            process.CancelOutputRead();
            process.CancelErrorRead();
        }
        catch (InvalidOperationException)
        {
            // Not reading asynchronously: nothing to stop.
        }
    }
}
