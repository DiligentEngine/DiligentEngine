using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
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
    public const int DefaultTimeoutSeconds = 300;

    /// Builds `projectPath` and answers what it printed, parsed.
    ///
    /// `configuration` is the build's, Debug by default: a game's behaviours are edited and
    /// reloaded, so symbols matter more than speed. `outputDirectory` is where the assembly is
    /// asked to land; empty leaves the project's own.
    public static BehaviorBuildResult Build(string projectPath, string configuration = "Debug",
        string outputDirectory = "", int timeoutSeconds = DefaultTimeoutSeconds)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectPath);

        if (!File.Exists(projectPath))
        {
            return Refused($"no project at '{projectPath}'");
        }

        // FULL PATH, because the working directory below is the project's own: a relative path
        // would then be resolved against it a second time and MSBuild would answer MSB1009,
        // "Project file does not exist", about a file that does.
        string fullProjectPath = Path.GetFullPath(projectPath);

        // THE OUTPUT DIRECTORY TOO, and for the same reason: `-o` is resolved against the working
        // directory, which is the project's, while a caller named it relative to its own. Made
        // absolute once here so the build and the search below agree about where it is.
        string fullOutputDirectory = (outputDirectory.Length != 0)
            ? Path.GetFullPath(outputDirectory)
            : string.Empty;

        ProcessStartInfo start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(fullProjectPath) ?? ".",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        // The canonical diagnostic line is what this parses, and MSBuild prints it at any
        // verbosity; quiet keeps everything else out of the way.
        foreach (string argument in new[]
            { "build", fullProjectPath, "-c", configuration, "-v", "q", "--nologo" })
        {
            start.ArgumentList.Add(argument);
        }

        if (fullOutputDirectory.Length != 0)
        {
            start.ArgumentList.Add("-o");
            start.ArgumentList.Add(fullOutputDirectory);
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

            // BOTH STREAMS, READ WHILE IT RUNS. MSBuild writes diagnostics to stdout and the SDK
            // writes some refusals to stderr; reading one to the end before the other deadlocks a
            // process that fills the pipe nobody is draining.
            process.OutputDataReceived += (_, e) => Append(output, e.Data);
            process.ErrorDataReceived += (_, e) => Append(output, e.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (!process.WaitForExit(timeoutSeconds * 1000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // It exited between the wait and the kill, which is the outcome asked for.
                }

                return Refused(
                    $"the build did not finish within {timeoutSeconds} seconds and was stopped");
            }

            // After the exit, so both readers have flushed what the process wrote last.
            process.WaitForExit();
            exitCode = process.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No dotnet on the path: a failure about the machine rather than the game.
            return Refused("dotnet is not on the PATH, so a game's behaviours cannot be built");
        }

        string text = output.ToString();
        List<BehaviorBuildDiagnostic> diagnostics = BehaviorBuildDiagnostics.Parse(text);
        bool succeeded = exitCode == 0;

        GlobalLogger.Log(succeeded ? LogLevel.Information : LogLevel.Error,
            $"Behavior: build of '{Path.GetFileName(projectPath)}' "
            + $"{(succeeded ? "succeeded" : "failed")} with {diagnostics.Count} diagnostic(s)");

        return new BehaviorBuildResult
        {
            Succeeded = succeeded,
            AssemblyPath = succeeded
                ? FindAssembly(fullProjectPath, configuration, fullOutputDirectory)
                : string.Empty,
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
}
