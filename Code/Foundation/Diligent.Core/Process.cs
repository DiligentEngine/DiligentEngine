using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Diligent.Core;

/// Running a child process to completion.
///
/// On <see cref="System.Diagnostics.Process"/>, which is the platform calls one layer down, as
/// Core.IO is on the framework's file APIs. What Core owns is the contract above it: the
/// three-way exit code of <see cref="ProcessResult"/>, the combined output bounded to its last
/// 16 MiB, and a timeout that kills what it started.
///
/// Arguments go through ArgumentList, so each one is passed whole and the platform does its own
/// quoting. The Beef had to join them into one command line and quote each by hand, because its
/// process API took a command line; a good half of the quoting code here is gone with it.
public static class Process
{
    /// What is kept of a tool's output: its END, which is where a build's errors are, bounded so
    /// a runaway tool cannot fill memory. The first 64 KiB was kept once, and an export's build
    /// showed only its start.
    private const int MaxOutputChars = 16 * 1024 * 1024;

    private const int ReadChunk = 4096;

    /// Runs <paramref name="executable"/> with <paramref name="arguments"/> and BLOCKS until it
    /// exits, capturing its combined standard output and standard error.
    ///
    /// No shell, and each argument passed whole: nothing in them is interpreted, which is what
    /// makes it safe to hand a caller supplied path. (An executable naming no folder is resolved
    /// on PATH by the platform, where the Beef's would not have been. The path's own contents are
    /// still never interpreted.)
    ///
    /// With <paramref name="timeoutMilliseconds"/> (negative: none), a run past it is killed with
    /// what it started, and the result says it TimedOut: there was no limit once, so a hung tool
    /// held the cook for good.
    ///
    /// For cook time tool invocations. Do NOT call it on a thread that must stay responsive.
    public static void Run(
        string executable,
        IReadOnlyList<string> arguments,
        ProcessResult outResult,
        int timeoutMilliseconds = -1)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(outResult);

        outResult.ExitCode = -1;
        outResult.TimedOut = false;
        outResult.Output = string.Empty;

        ProcessStartInfo startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using System.Diagnostics.Process? child = StartOrNull(startInfo);
        if (child is null)
        {
            // The exit code stays negative, which is how a caller tells "could not start it" from
            // "ran and refused".
            outResult.Output = $"could not start {executable}";
            return;
        }

        // Drained BEFORE waiting: a child that fills its pipe blocks until someone reads, and
        // waiting first would deadlock against exactly the tool whose diagnostic is wanted.
        //
        // CONCURRENTLY, one task per pipe, because these reads block. Reading them by turns
        // instead deadlocks the moment a child writes hard to one and stays silent on the other:
        // the turn to read the quiet pipe never returns, and the busy one fills. tint is the
        // specimen; it prints whole shaders to stdout and nothing to stderr, and hung the cook on
        // the first file bigger than a pipe buffer.
        Task<string> output = Task.Run(() => Drain(child.StandardOutput));
        Task<string> error = Task.Run(() => Drain(child.StandardError));

        // The wait is the timeout's: a child killed with what it started closes its pipes, and
        // the drains end with them.
        if (!WaitFor(child, timeoutMilliseconds))
        {
            Kill(child);
            outResult.TimedOut = true;
        }

        // Appended rather than interleaved: two pipes cannot be merged after the fact, and a
        // caller wants the whole diagnostic, not its exact ordering.
        StringBuilder combined = new StringBuilder();
        _ = combined.Append(output.GetAwaiter().GetResult());
        _ = combined.Append(error.GetAwaiter().GetResult());
        outResult.Output = KeepTail(combined);

        if (!outResult.TimedOut)
        {
            outResult.ExitCode = child.ExitCode;
        }
    }

    /// Starts <paramref name="executable"/> with <paramref name="arguments"/> and returns without
    /// waiting: the child runs on its own, its output going where the parent's does. Each argument
    /// passed whole, as <see cref="Run"/>'s. False when it could not be started.
    public static bool Start(string executable, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        ProcessStartInfo startInfo = new ProcessStartInfo(executable) { UseShellExecute = false };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using System.Diagnostics.Process? child = StartOrNull(startInfo);
        return child is not null;
    }

    /// Starts <paramref name="program"/> with <paramref name="arguments"/> (each one whole) and
    /// leaves it running: it outlives this process. A program that names no folder is searched on
    /// PATH; on Windows a .cmd or a .bat found there runs through cmd.exe, since that is how most
    /// editors put themselves on PATH. True once it started, false when it could not be found or
    /// started. It does not wait, so a thread that must stay responsive (the UI's, opening an
    /// outside editor) may call it.
    ///
    /// Less detached than the Beef's, which forked twice and called setsid so the child reparented
    /// to init in a session of its own, and which asked for a new process group on Windows.
    /// Neither is reachable from here: forking a process with a managed runtime in it is not
    /// something the runtime supports, and ProcessStartInfo has no creation flags. What survives
    /// is that nothing waits on the child and nothing of this process's is handed to it, so it
    /// keeps running when this one ends.
    public static bool LaunchDetached(string program, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (string.IsNullOrEmpty(program))
        {
            return false;
        }

        string? found = FindProgram(program);
        if (found is null)
        {
            return false;
        }

        ProcessStartInfo startInfo;
        if (OperatingSystem.IsWindows() && IsScript(found))
        {
            // CreateProcess runs an executable, not a .cmd or a .bat; cmd.exe runs those. Its
            // command line is built by hand, because cmd.exe parses its own and the framework's
            // ArgumentList quoting is the C runtime's: `cmd /d /s /c "<line>"` takes everything
            // between the outer quotes as the command, as it stands, which is what the Beef did
            // for the same reason.
            string shell = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");

            StringBuilder line = new StringBuilder();
            _ = line.Append("/d /s /c \"");
            AppendWindowsArgument(line, found);
            foreach (string argument in arguments)
            {
                _ = line.Append(' ');
                AppendWindowsArgument(line, argument);
            }

            _ = line.Append('"');

            startInfo = new ProcessStartInfo(shell)
            {
                Arguments = line.ToString(),
                UseShellExecute = false,
                CreateNoWindow = true,
            };
        }
        else
        {
            startInfo = new ProcessStartInfo(found) { UseShellExecute = false };
            foreach (string argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }
        }

        using System.Diagnostics.Process? child = StartOrNull(startInfo);
        return child is not null;
    }

    /// <paramref name="program"/> as a path that exists, searching PATH when it names no folder,
    /// and on Windows trying the suffixes a program is found under. Null when there is no such
    /// program.
    ///
    /// The Beef asked SearchPathW, which is Windows only and adds one default extension at a
    /// time. This is the same search written out, which also answers on Linux.
    private static string? FindProgram(string program)
    {
        // A name with a folder in it is taken as it stands.
        if (program.AsSpan().IndexOfAny('/', '\\') >= 0)
        {
            return File.Exists(program) ? program : null;
        }

        string[] suffixes = OperatingSystem.IsWindows()
            ? ["", ".exe", ".cmd", ".bat"]
            : [""];

        string? path = Environment.GetEnvironmentVariable("PATH");
        if (path is null)
        {
            return null;
        }

        foreach (string folder in path.Split(System.IO.Path.PathSeparator))
        {
            if (folder.Length == 0)
            {
                continue;
            }

            foreach (string suffix in suffixes)
            {
                string candidate = System.IO.Path.Combine(folder, program + suffix);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static bool IsScript(string program) =>
        program.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
        program.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

    /// One argument of a cmd.exe command line, which the callee parses again: quoted only when it
    /// needs it (empty, or holding whitespace or quotes). Quoting every one breaks callees that
    /// parse their own command line, notably cmd.exe, which does not take a quoted "/c".
    private static void AppendWindowsArgument(StringBuilder line, string argument)
    {
        bool needsQuotes = argument.Length == 0;
        foreach (char c in argument)
        {
            if (c is ' ' or '\t' or '"')
            {
                needsQuotes = true;
                break;
            }
        }

        if (!needsQuotes)
        {
            _ = line.Append(argument);
            return;
        }

        _ = line.Append('"');
        int i = 0;
        while (i < argument.Length)
        {
            char c = argument[i];
            if (c == '\\')
            {
                // A backslash run is literal unless it precedes the closing quote, where each one
                // is doubled so it is not read as escaping that quote.
                int slashes = 0;
                while (i + slashes < argument.Length && argument[i + slashes] == '\\')
                {
                    slashes++;
                }

                bool beforeClose = i + slashes == argument.Length;
                _ = line.Append('\\', slashes * (beforeClose ? 2 : 1));
                i += slashes;
                continue;
            }

            if (c == '"')
            {
                _ = line.Append('\\');
            }

            _ = line.Append(c);
            i++;
        }

        _ = line.Append('"');
    }

    /// The Beef's process API answered with a Result; this one throws, so the throw is turned
    /// back into the answer at this one place.
    private static System.Diagnostics.Process? StartOrNull(ProcessStartInfo startInfo)
    {
        try
        {
            return System.Diagnostics.Process.Start(startInfo);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException or IOException
            or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool WaitFor(System.Diagnostics.Process child, int timeoutMilliseconds)
    {
        if (timeoutMilliseconds < 0)
        {
            child.WaitForExit();
            return true;
        }

        return child.WaitForExit(timeoutMilliseconds);
    }

    private static void Kill(System.Diagnostics.Process child)
    {
        try
        {
            child.Kill(entireProcessTree: true);
            child.WaitForExit();
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException
            or System.ComponentModel.Win32Exception or AggregateException)
        {
            // It ended between the timeout and the kill, or the platform will not kill a tree.
        }
    }

    /// Reads ONE pipe to its end, bounded as it grows so a runaway tool cannot fill memory.
    ///
    /// Its own caller runs a second copy of this for the other pipe; see <see cref="Run"/> for
    /// why they cannot share one.
    private static string Drain(StreamReader stream)
    {
        StringBuilder text = new StringBuilder();
        char[] chunk = new char[ReadChunk];
        while (true)
        {
            int read;
            try
            {
                read = stream.Read(chunk, 0, chunk.Length);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException
                or InvalidOperationException)
            {
                break;
            }

            if (read <= 0)
            {
                break;
            }

            _ = text.Append(chunk, 0, read);

            // Bounded at a chunk's cost: the oldest goes, the end is kept.
            if (text.Length > MaxOutputChars + (MaxOutputChars / 4))
            {
                _ = text.Remove(0, text.Length - MaxOutputChars);
            }
        }

        return text.ToString();
    }

    /// The last MaxOutputChars of the text, the rest before it dropped.
    private static string KeepTail(StringBuilder text)
    {
        if (text.Length > MaxOutputChars)
        {
            _ = text.Remove(0, text.Length - MaxOutputChars);
        }

        return text.ToString();
    }
}
