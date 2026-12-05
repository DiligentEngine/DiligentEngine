using System;
using System.Globalization;
using System.Threading;
using Xunit;
using Path = Diligent.Core.IO.Path;
using Process = Diligent.Core.Process;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Core.Tests;

/// Running a child process, and starting one without waiting.
///
/// The Beef ran all but the detached cases on Unix alone, through /bin/sh. These run on both, each
/// case naming the command twice, because the half of the port being written is Windows and a
/// rewritten Run that is only exercised elsewhere is not exercised.
public class ProcessTests
{
    private const string Filler = "line of fifty characters to fill the output ......";

    /// A child that exits with <paramref name="code"/>.
    private static (string Exe, string[] Args) Exiting(int code) =>
        OperatingSystem.IsWindows()
            ? ("cmd.exe", ["/c", "exit", code.ToString(CultureInfo.InvariantCulture)])
            : ("/bin/sh", ["-c", $"exit {code}"]);

    /// A child that prints each argument it was given, so that one holding a space shows whether
    /// it arrived whole. cmd re-emits the quoting it received, and printf brackets each argument,
    /// so each platform says it its own way.
    private static (string Exe, string[] Args) EchoingItsArguments() =>
        OperatingSystem.IsWindows()
            ? ("cmd.exe", ["/c", "echo", "a", "two words", "b"])
            : ("/bin/sh", ["-c", "printf '[%s]' \"$@\"", "sh", "a", "two words", "b"]);

    private static string ArgumentsWholeLooksLike() =>
        OperatingSystem.IsWindows() ? "\"two words\"" : "[two words]";

    /// About 200 KiB of output, the last line distinct from the rest.
    private static (string Exe, string[] Args) Loud() =>
        OperatingSystem.IsWindows()
            ? ("powershell.exe",
                [
                    "-NoProfile",
                    "-NonInteractive",
                    "-Command",
                    $"1..4000 | ForEach-Object {{ '{Filler}' }}; 'END'",
                ])
            : ("/bin/sh",
                [
                    "-c",
                    $"i=0; while [ $i -lt 4000 ]; do echo '{Filler}'; i=$((i+1)); done; echo END",
                ]);

    /// A child that will not end on its own.
    private static (string Exe, string[] Args) Sleeping() =>
        OperatingSystem.IsWindows()
            ? ("cmd.exe", ["/c", "ping", "-n", "31", "127.0.0.1"])
            : ("/bin/sh", ["-c", "sleep 30"]);

    /// A started child runs on its own: Start returns once it is up, whatever it does after.
    [Fact]
    public void AStartedChildRunsOnItsOwn()
    {
        (string exe, string[] args) = Exiting(0);
        Assert.True(Process.Start(exe, args));
    }

    /// The exit code separates three outcomes: it ran and succeeded, it ran and refused, or it
    /// never ran at all.
    [Fact]
    public void TheExitCodeSeparatesRefusingFromNotRunning()
    {
        (string exe, string[] args) = Exiting(0);
        ProcessResult ok = new ProcessResult();
        Process.Run(exe, args, ok);
        Assert.True(ok.Ran);
        Assert.True(ok.Ok);

        (exe, args) = Exiting(3);
        ProcessResult refused = new ProcessResult();
        Process.Run(exe, args, refused);
        Assert.True(refused.Ran);
        Assert.False(refused.Ok);
        Assert.Equal(3, refused.ExitCode);

        ProcessResult missing = new ProcessResult();
        Process.Run("no_such_program_anywhere_at_all", [], missing);
        Assert.False(missing.Ran);
        Assert.False(missing.TimedOut);
        Assert.Contains(
            "could not start", missing.Output, StringComparison.Ordinal);
    }

    /// Every argument reaches the child whole, spaces and all, which is what ArgumentList buys
    /// over the command line the Beef had to build and quote by hand.
    [Fact]
    public void EveryArgumentReachesTheChildWhole()
    {
        (string exe, string[] args) = EchoingItsArguments();
        ProcessResult result = new ProcessResult();
        Process.Run(exe, args, result);

        Assert.True(result.Ok, result.Output);
        Assert.Contains("a", result.Output, StringComparison.Ordinal);
        Assert.Contains("b", result.Output, StringComparison.Ordinal);
        Assert.Contains(ArgumentsWholeLooksLike(), result.Output, StringComparison.Ordinal);
    }

    /// All of a tool's output is kept, and what is kept when it is too much is the END, where a
    /// build's errors are. The first 64 KiB was kept once, and an export's build showed only its
    /// start.
    [Fact]
    public void AllTheOutputIsKeptAndTheEndIsWhatSurvives()
    {
        (string exe, string[] args) = Loud();
        ProcessResult result = new ProcessResult();
        Process.Run(exe, args, result);

        Assert.True(result.Ok, result.Output);
        Assert.True(
            result.Output.Length > 128 * 1024,
            $"{result.Output.Length} characters");
        Assert.EndsWith("END\n", result.Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    /// A run past its timeout is killed and says so, where there was no limit once and a hung
    /// tool held the cook for good.
    [Fact]
    public void ARunPastItsTimeoutIsKilledAndSaysSo()
    {
        (string exe, string[] args) = Sleeping();
        ProcessResult late = new ProcessResult();

        long started = Environment.TickCount64;
        Process.Run(exe, args, late, 300);

        Assert.True(late.TimedOut);
        Assert.False(late.Ran);
        Assert.True(Environment.TickCount64 - started < 10000, "it was killed, not waited out");
    }

    /// LaunchDetached starts a script that writes its arguments to a file, one per line, and
    /// returns before they are read back: each argument arrives whole, spaces and all. On Windows
    /// the script is a .cmd, which is the case that goes through cmd.exe because CreateProcess
    /// will not run one.
    [Fact]
    public void LaunchDetachedStartsAProgramWithItsArgumentsAndDoesNotWait()
    {
        string folder = CurrentDirectory;
        string record = Path.Join(folder, "scratch_launch_record.txt");
        string script;
        string body;
        if (OperatingSystem.IsWindows())
        {
            script = Path.Join(folder, "scratch_launch.cmd");
            body = "@echo off\r\n(echo %~2& echo %~3)> \"%~1\"\r\n";
        }
        else
        {
            script = Path.Join(folder, "scratch_launch.sh");
            body = "#!/bin/sh\nout=\"$1\"; shift\nprintf '%s\\n' \"$@\" > \"$out.part\"\n"
                + "mv \"$out.part\" \"$out\"\n";
        }

        _ = DeleteFile(record);
        System.IO.File.WriteAllText(script, body);
        if (!OperatingSystem.IsWindows())
        {
            System.IO.File.SetUnixFileMode(
                script,
                System.IO.UnixFileMode.UserRead | System.IO.UnixFileMode.UserWrite
                    | System.IO.UnixFileMode.UserExecute | System.IO.UnixFileMode.GroupRead
                    | System.IO.UnixFileMode.GroupExecute | System.IO.UnixFileMode.OtherRead
                    | System.IO.UnixFileMode.OtherExecute);
        }

        Assert.True(Process.LaunchDetached(script, [record, "two words", "plain"]));

        string recorded = string.Empty;
        for (int attempt = 0; attempt < 500 && recorded.Length == 0; attempt++)
        {
            if (FileExists(record))
            {
                try
                {
                    recorded = System.IO.File.ReadAllText(record);
                }
                catch (System.IO.IOException)
                {
                    // Still being written; the next attempt will see it whole.
                }
            }

            if (recorded.Length == 0)
            {
                Thread.Sleep(10);
            }
        }

        Assert.StartsWith("two words", recorded, StringComparison.Ordinal);
        Assert.Contains("plain", recorded, StringComparison.Ordinal);
        _ = DeleteFile(record);
        _ = DeleteFile(script);
    }

    [Fact]
    public void LaunchDetachedReportsAProgramItCannotFind()
    {
        Assert.False(Process.LaunchDetached("scratch-no-such-program-anywhere", []));
        Assert.False(Process.LaunchDetached(string.Empty, []));
    }
}
