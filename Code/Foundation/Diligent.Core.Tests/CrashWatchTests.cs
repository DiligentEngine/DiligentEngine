namespace Diligent.Core.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Diligent.Core.Logging;
using Xunit;
using Path = Diligent.Core.IO.Path;
using static Diligent.Core.IO.FileSystem;

/// The crash watcher: when a program is watched, what its child is given, how a crash is
/// reported, and a real crash of a watched child.
public partial class CrashWatchTests
{
    private const string Scratch = "scratch_crashwatch";

    /// Set in the child of the end to end test, which then crashes in CrashesWhenTheTestAsks.
    private const string CrashProbeVariable = "DILIGENT_CRASH_WATCH_TEST_PROBE";

    [Fact]
    public void AProgramIsWatchedUnlessSomethingSaysNot()
    {
        bool canWatch = System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported
            && !OperatingSystem.IsAndroid() && !OperatingSystem.IsBrowser();
        Assert.Equal(canWatch, CrashWatch.ShouldWatch(null, null, debuggerAttached: false));

        Assert.False(CrashWatch.ShouldWatch("off", null, debuggerAttached: false));
        Assert.False(CrashWatch.ShouldWatch("OFF", null, debuggerAttached: false));

        // The user's own dump settings win, and a debugger would attach to the watcher.
        Assert.False(CrashWatch.ShouldWatch(null, "1", debuggerAttached: false));
        Assert.False(CrashWatch.ShouldWatch(null, null, debuggerAttached: true));
    }

    [Fact]
    public void TheChildMarkerCarriesTheWatcherAndWhatItAdded()
    {
        CrashWatch.ChildMarker marker = new CrashWatch.ChildMarker(4321,
            [CrashWatch.EnableDumpVariable, CrashWatch.DumpNameVariable]);

        Assert.True(CrashWatch.ChildMarker.TryParse(marker.ToString(), out CrashWatch.ChildMarker read));
        Assert.Equal(4321, read.Watcher);
        Assert.Equal([CrashWatch.EnableDumpVariable, CrashWatch.DumpNameVariable], read.Added);

        // "off" and nothing are not a child.
        Assert.False(CrashWatch.ChildMarker.TryParse("off", out _));
        Assert.False(CrashWatch.ChildMarker.TryParse(null, out _));
        Assert.False(CrashWatch.ChildMarker.TryParse("", out _));
    }

    /// The dump is switched on and named for the program and its process id, a crash report is
    /// asked for, and a dump type the user chose is left alone.
    [Fact]
    public void TheChildIsGivenTheRuntimesDump()
    {
        Dictionary<string, string> added = [];
        foreach (KeyValuePair<string, string> variable in
            CrashWatch.ChildEnvironment("crashes", "Tool", userDumpType: null))
        {
            added.Add(variable.Key, variable.Value);
        }

        Assert.Equal("1", added[CrashWatch.EnableDumpVariable]);
        Assert.Equal(Path.Join("crashes", "Tool-%p.dmp"), added[CrashWatch.DumpNameVariable]);
        Assert.Equal("1", added[CrashWatch.CrashReportVariable]);
        Assert.Equal("2", added[CrashWatch.DumpTypeVariable]);
        Assert.Equal(Path.Join("crashes", "Tool-77.dmp"), CrashWatch.DumpPath("crashes", "Tool", 77));

        foreach (KeyValuePair<string, string> variable in
            CrashWatch.ChildEnvironment("crashes", "Tool", userDumpType: "4"))
        {
            Assert.NotEqual(CrashWatch.DumpTypeVariable, variable.Key);
        }
    }

    /// The dump is named for the program, which an apphost's path has no extension to strip from.
    [Fact]
    public void AProgramIsNamedWithoutItsExecutableExtension()
    {
        Assert.Equal("Diligent.Tools.Mcp", CrashWatch.ProgramName("/opt/bin/Diligent.Tools.Mcp"));
        Assert.Equal("Diligent.Tools.Mcp", CrashWatch.ProgramName("/opt/bin/Diligent.Tools.Mcp.dll"));
        Assert.Equal("Diligent.Tools.Editor", CrashWatch.ProgramName(@"C:\Bin\Diligent.Tools.Editor.exe"));
        Assert.Equal("dotnet", CrashWatch.ProgramName("/usr/bin/dotnet"));
    }

    [Fact]
    public void AnExitCodeSaysHowTheProcessEnded()
    {
        Assert.Equal("SIGSEGV (exit 139)", CrashWatch.DescribeExit(139, windows: false));
        Assert.Equal("SIGABRT (exit 134)", CrashWatch.DescribeExit(134, windows: false));
        Assert.Equal("exit 1", CrashWatch.DescribeExit(1, windows: false));

        Assert.Equal("access violation (0xC0000005)",
            CrashWatch.DescribeExit(unchecked((int)0xC0000005), windows: true));
        Assert.Equal("unhandled .NET exception (0xE0434352)",
            CrashWatch.DescribeExit(unchecked((int)0xE0434352), windows: true));
        Assert.Equal("exit 0x00000001", CrashWatch.DescribeExit(1, windows: true));
    }

    /// The crashed thread's frames, read from a crash report as createdump writes one: a native
    /// frame as module+offset, a managed one as assembly!method, and a managed one the runtime
    /// could not name said so, since that is the case a freed or generated stub looks like.
    [Fact]
    public void TheCrashedThreadIsReadFromTheCrashReport()
    {
        const string Report = """
            {"payload":{"protocol_version":"1.0.0","process_name":"probe.dll","threads":[
              {"is_managed":"false","crashed":"false","native_thread_id":"0x10","stack_frames":[]},
              {"is_managed":"true","crashed":"true","native_thread_id":"0x383f5d",
               "managed_exception_type":"System.InvalidOperationException",
               "stack_frames":[
                {"is_managed":"false","native_address":"0x7d04774ac922","native_image_offset":"0xac922","native_module":"libc.so.6"},
                {"is_managed":"false","native_address":"0x7d047751cc4f","native_image_offset":"0x11cc4f","unmanaged_name":"wait4","native_module":"libc.so.6"},
                {"is_managed":"true","module_address":"0x0","native_address":"0x7dce720c245d"},
                {"is_managed":"true","native_address":"0x7dce720c1eab","il_offset":"0xa5","method_name":"P.Main(System.String[])","filename":"probe.dll"},
                {"is_managed":"false","native_address":"0x7f00"}]}]},
             "parameters":{}}
            """;

        StringBuilder text = new StringBuilder();
        CrashWatch.FormatCrashedThread(Report, text);
        string printed = text.ToString();

        Assert.Contains("crashed thread 0x383f5d (managed), exception System.InvalidOperationException:",
            printed, StringComparison.Ordinal);
        Assert.Contains("#0 libc.so.6+0xac922\n", printed, StringComparison.Ordinal);
        Assert.Contains("#1 libc.so.6+0x11cc4f wait4\n", printed, StringComparison.Ordinal);
        Assert.Contains("#2 managed code the runtime could not name at 0x7dce720c245d\n", printed,
            StringComparison.Ordinal);
        Assert.Contains("#3 probe.dll!P.Main(System.String[]) +IL 0xa5\n", printed,
            StringComparison.Ordinal);
        Assert.Contains("#4 native code in no module at 0x7f00\n", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("0x10", printed, StringComparison.Ordinal);
    }

    /// The newest dumps stay, each with its crash report, and the older go.
    [Fact]
    public void OnlyTheNewestDumpsAreKept()
    {
        string folder = Path.Join(Scratch, "prune");
        _ = RemoveDirectoryRecursive(folder);
        Assert.True(CreateDirectory(folder));

        DateTime start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int index = 0; index < 4; ++index)
        {
            string dump = Path.Join(folder, $"Tool-{index}.dmp");
            Assert.True(WriteFile(dump, [1]).IsOk);
            Assert.True(WriteFile(dump + CrashWatch.CrashReportSuffix, [1]).IsOk);
            File.SetLastWriteTimeUtc(dump, start.AddMinutes(index));
        }

        Assert.True(WriteFile(Path.Join(folder, "notes.txt"), [1]).IsOk);

        CrashWatch.PruneDumps(folder, keep: 2);

        Assert.False(FileExists(Path.Join(folder, "Tool-0.dmp")));
        Assert.False(FileExists(Path.Join(folder, "Tool-0.dmp" + CrashWatch.CrashReportSuffix)));
        Assert.False(FileExists(Path.Join(folder, "Tool-1.dmp")));
        Assert.True(FileExists(Path.Join(folder, "Tool-2.dmp")));
        Assert.True(FileExists(Path.Join(folder, "Tool-3.dmp" + CrashWatch.CrashReportSuffix)));
        Assert.True(FileExists(Path.Join(folder, "notes.txt")));

        _ = RemoveDirectoryRecursive(folder);
    }

    /// The report is written from what a crash left: how it ended, the exception with its stack
    /// and note, and the run log's first and last lines with a mark for what was left out. The
    /// metadata carries the same facts and a signature that ignores the exception's message and
    /// its line numbers, which differ between two crashes at one place.
    [Fact]
    public void AReportIsWrittenFromWhatTheCrashLeft()
    {
        string folder = Path.Join(Scratch, "report");
        string logs = Path.Join(folder, "Logs");
        _ = RemoveDirectoryRecursive(folder);
        Assert.True(CreateDirectory(logs));

        string stem = CrashWatch.CrashStem(folder, "Tool", 77);
        Assert.True(WriteFile(CrashWatch.DumpPath(folder, "Tool", 77), new byte[1000]).IsOk);
        Assert.True(WriteFile(stem + CrashWatch.ExceptionSuffix, Encoding.UTF8.GetBytes(
            "System.InvalidOperationException: the deck is empty (3 cards)\n"
            + "   at Game.Deck.Draw() in /src/Deck.cs:line 40\n"
            + "   at Game.Turn.Run() in /src/Turn.cs:line 12\n"
            + "In: Turn.Run on 'board'\n")).IsOk);
        StringBuilder log = new StringBuilder();
        for (int line = 0; line < 300; ++line)
        {
            log.Append("line ").Append(line).Append('\n');
        }

        Assert.True(WriteFile(CrashWatch.RunLogPath(logs, "Tool", 77),
            Encoding.UTF8.GetBytes(log.ToString())).IsOk);

        DateTime time = new DateTime(2026, 12, 30, 4, 49, 12, DateTimeKind.Utc);
        string? report = CrashWatch.WriteCrashReport(folder, "Tool", 77, unchecked((int)0xE0434352),
            windows: true, logs, time);
        Assert.Equal(stem + CrashWatch.ReportSuffix, report);

        string text = ReadText(report!);
        Assert.StartsWith("Tool crashed: unhandled .NET exception (0xE0434352)\n", text, StringComparison.Ordinal);
        Assert.Contains("time: 2026-12-30T04:49:12Z\n", text, StringComparison.Ordinal);
        Assert.Contains("process: 77\n", text, StringComparison.Ordinal);
        Assert.Contains("dump: " + CrashWatch.DumpPath(folder, "Tool", 77), text, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException: the deck is empty", text, StringComparison.Ordinal);
        Assert.Contains("In: Turn.Run on 'board'", text, StringComparison.Ordinal);
        Assert.Contains("  line 0\n", text, StringComparison.Ordinal);
        Assert.Contains("  line 19\n  ... (80 lines)\n  line 100\n", text, StringComparison.Ordinal);
        Assert.Contains("  line 299\n", text, StringComparison.Ordinal);

        using JsonDocument metadata = JsonDocument.Parse(ReadText(stem + CrashWatch.MetadataSuffix));
        JsonElement root = metadata.RootElement;
        Assert.Equal(CrashWatch.MetadataFormat, root.GetProperty("format").GetInt32());
        Assert.Equal("Tool", root.GetProperty("program").GetString());
        Assert.Equal(77, root.GetProperty("processId").GetInt32());
        Assert.Equal("unhandled .NET exception (0xE0434352)", root.GetProperty("exit").GetString());
        Assert.Equal("System.InvalidOperationException: the deck is empty (3 cards)",
            root.GetProperty("exception").GetString());
        Assert.Equal("Tool-77.dmp", root.GetProperty("dump").GetString());
        Assert.Equal(1000, root.GetProperty("dumpBytes").GetInt64());

        // Another message and other lines, the same place: one signature. Another place: another.
        List<string> frames = [];
        CrashWatch.ManagedFrames("System.InvalidOperationException: the deck is empty (9 cards)\n"
            + "   at Game.Deck.Draw() in /src/Deck.cs:line 52\n"
            + "   at Game.Turn.Run() in /src/Turn.cs:line 14\n", frames);
        Assert.Equal(["at Game.Deck.Draw()", "at Game.Turn.Run()"], frames);
        string again = CrashWatch.Signature("Tool", "unhandled .NET exception (0xE0434352)",
            "System.InvalidOperationException: the deck is empty (9 cards)", frames);
        Assert.Equal(root.GetProperty("signature").GetString(), again);
        Assert.NotEqual(again, CrashWatch.Signature("Tool", "unhandled .NET exception (0xE0434352)",
            "System.InvalidOperationException: x", ["at Game.Deck.Shuffle()"]));

        // Pruning the dump takes the crash's other files with it.
        CrashWatch.PruneDumps(folder, keep: 0);
        Assert.False(FileExists(report!));
        Assert.False(FileExists(stem + CrashWatch.MetadataSuffix));
        Assert.False(FileExists(stem + CrashWatch.ExceptionSuffix));

        _ = RemoveDirectoryRecursive(folder);
    }

    /// END TO END: this suite's own executable, run as a watched child on the one test below,
    /// crashes natively; the runtime writes the dump the watcher named, and the watcher reports it
    /// with the exit code the child died with and writes the report, its run log in it. On Linux
    /// the fault is native (strlen of null in libc), which is the case the watcher exists for,
    /// and the crashed thread's frames are printed.
    [Fact]
    public void AWatchedChildThatCrashesIsReported()
    {
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsBrowser())
        {
            Assert.Skip("no child processes here");
        }

        Probe probe = RunProbe("native");
        Assert.NotEqual(0, probe.ExitCode);
        string dump = CrashWatch.DumpPath(probe.Folder, "probe", probe.Id);
        Assert.True(FileExists(dump), $"no dump at {dump}; the watcher printed: {probe.Printed}");
        Assert.Contains("=== probe crashed: ", probe.Printed, StringComparison.Ordinal);
        Assert.Contains("  dump: " + dump, probe.Printed, StringComparison.Ordinal);
        if (OperatingSystem.IsLinux())
        {
            Assert.Contains("SIGSEGV", probe.Printed, StringComparison.Ordinal);
            Assert.Contains("crashed thread ", probe.Printed, StringComparison.Ordinal);
            Assert.Contains("libc.so.6+", probe.Printed, StringComparison.Ordinal);
        }

        string report = CrashWatch.CrashStem(probe.Folder, "probe", probe.Id) + CrashWatch.ReportSuffix;
        Assert.Contains("  report: " + report, probe.Printed, StringComparison.Ordinal);
        Assert.Equal([report], probe.Sent);
        string text = ReadText(report);
        Assert.Contains("the probe crashes next", text, StringComparison.Ordinal);
        Assert.Contains($"process {probe.Id} started", text, StringComparison.Ordinal);
        if (OperatingSystem.IsLinux())
        {
            Assert.Contains("libc.so.6+", text, StringComparison.Ordinal);
        }

        _ = RemoveDirectoryRecursive(probe.Folder);
    }

    /// An exception no code catches is written beside the dump, with its stack and its thread's
    /// crash note, and the report and the metadata carry it. Not end to end: the test host
    /// catches an unhandled exception itself and exits as if nothing happened, so the child's
    /// handler is driven here as the runtime calls it.
    [Fact]
    public void AnUnhandledExceptionIsWrittenAndReported()
    {
        string folder = System.IO.Path.GetFullPath(Path.Join(Scratch, "unhandled"));
        _ = RemoveDirectoryRecursive(folder);
        Assert.True(CreateDirectory(folder));
        string stem = CrashWatch.CrashStem(folder, "probe", 42);

        Exception thrown;
        try
        {
            ThrowFromTheProbe();
            throw new System.Diagnostics.UnreachableException();
        }
        catch (InvalidOperationException e)
        {
            thrown = e;
        }

        using (CrashNoteScope note = new CrashNoteScope("probe thread"))
        {
            CrashWatch.WriteUnhandledException(stem, thrown);
        }

        string? report = CrashWatch.WriteCrashReport(folder, "probe", 42, 134, windows: false,
            logFolder: null, DateTime.UtcNow);
        Assert.NotNull(report);
        string text = ReadText(report);
        Assert.Contains("System.InvalidOperationException: the probe throws", text, StringComparison.Ordinal);
        Assert.Contains(nameof(ThrowFromTheProbe), text, StringComparison.Ordinal);
        Assert.Contains("In: probe thread", text, StringComparison.Ordinal);

        using JsonDocument metadata = JsonDocument.Parse(ReadText(stem + CrashWatch.MetadataSuffix));
        Assert.Equal("System.InvalidOperationException: the probe throws",
            metadata.RootElement.GetProperty("exception").GetString());

        _ = RemoveDirectoryRecursive(folder);
    }

    private readonly record struct Probe(string Folder, int Id, int ExitCode, string Printed,
        List<string> Sent);

    /// Runs <see cref="CrashesWhenTheTestAsks"/> as a watched child that crashes the way
    /// <paramref name="mode"/> says, and waits for the watcher.
    private static Probe RunProbe(string mode)
    {
        string? executable = Environment.ProcessPath;
        Assert.NotNull(executable);

        List<string> arguments = [];
        if (CrashWatch.ProgramName(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            arguments.Add(Environment.GetCommandLineArgs()[0]);
        }

        arguments.Add("-method");
        arguments.Add($"{typeof(CrashWatchTests).FullName}.{nameof(CrashesWhenTheTestAsks)}");

        string folder = System.IO.Path.GetFullPath(Path.Join(Scratch, "watch-" + mode));
        string logs = Path.Join(folder, "Logs");
        _ = RemoveDirectoryRecursive(folder);

        // The child copies this process's environment as it starts.
        Assert.True(SystemPaths.SetEnvironmentVariable(CrashProbeVariable, mode));
        System.Diagnostics.Process? child;
        try
        {
            child = CrashWatch.StartChild(executable, arguments, "probe", folder, userDumpType: "1",
                logs);
        }
        finally
        {
            Environment.SetEnvironmentVariable(CrashProbeVariable, null);
        }

        Assert.NotNull(child);
        int id = child.Id;
        StringWriter report = new StringWriter();
        List<string> sent = [];
        int exitCode = CrashWatch.Watch(child, "probe", folder, report, logs, sent.Add);
        return new Probe(folder, id, exitCode, report.ToString(), sent);
    }

    /// The child's half of the tests above: passes untouched in an ordinary run, and crashes only
    /// in the child they start, through CrashWatch.Run as a program's Main does, which is what
    /// opens the run log.
    [Fact]
    public void CrashesWhenTheTestAsks()
    {
        string? mode = Environment.GetEnvironmentVariable(CrashProbeVariable);
        if (mode != "native")
        {
            return;
        }

        _ = CrashWatch.Run([], _ =>
        {
            GlobalLogger.Log(LogLevel.Warning, $"the probe crashes next");
            CrashNatively();
            return 0;
        });
    }

    private static void ThrowFromTheProbe() =>
        throw new InvalidOperationException("the probe throws");

    private static unsafe void CrashNatively()
    {
        if (OperatingSystem.IsLinux())
        {
            _ = StringLength(null);
        }

        Environment.FailFast("the crash watcher's test crashes here");
    }

    private static string ReadText(string path)
    {
        List<byte> bytes = [];
        Assert.True(ReadFile(path, bytes).IsOk, $"no file at {path}");
        return Encoding.UTF8.GetString([.. bytes]);
    }

    [LibraryImport("libc", EntryPoint = "strlen")]
    private static unsafe partial nuint StringLength(byte* text);
}
