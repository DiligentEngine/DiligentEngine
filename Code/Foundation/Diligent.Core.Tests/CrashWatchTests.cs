using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;
using Path = Diligent.Core.IO.Path;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Core.Tests;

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

    /// END TO END: this suite's own executable, run as a watched child on the one test below,
    /// crashes; the runtime writes the dump the watcher named, and the watcher reports it with
    /// the exit code the child died with. On Linux the fault is native (strlen of null in libc),
    /// which is the case the watcher exists for, and the crashed thread's frames are printed.
    [Fact]
    public void AWatchedChildThatCrashesIsReported()
    {
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsBrowser())
        {
            Assert.Skip("no child processes here");
        }

        string? executable = Environment.ProcessPath;
        Assert.NotNull(executable);

        List<string> arguments = [];
        if (CrashWatch.ProgramName(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            arguments.Add(Environment.GetCommandLineArgs()[0]);
        }

        arguments.Add("-method");
        arguments.Add($"{typeof(CrashWatchTests).FullName}.{nameof(CrashesWhenTheTestAsks)}");

        string folder = System.IO.Path.GetFullPath(Path.Join(Scratch, "watch"));
        _ = RemoveDirectoryRecursive(folder);

        // The child copies this process's environment as it starts.
        Assert.True(SystemPaths.SetEnvironmentVariable(CrashProbeVariable, "1"));
        System.Diagnostics.Process? child;
        try
        {
            child = CrashWatch.StartChild(executable, arguments, "probe", folder, userDumpType: "1");
        }
        finally
        {
            Environment.SetEnvironmentVariable(CrashProbeVariable, null);
        }

        Assert.NotNull(child);
        int id = child.Id;
        StringWriter report = new StringWriter();
        int exitCode = CrashWatch.Watch(child, "probe", folder, report);
        string printed = report.ToString();

        Assert.NotEqual(0, exitCode);
        string dump = CrashWatch.DumpPath(folder, "probe", id);
        Assert.True(FileExists(dump), $"no dump at {dump}; the watcher printed: {printed}");
        Assert.Contains("=== probe crashed: ", printed, StringComparison.Ordinal);
        Assert.Contains("  dump: " + dump, printed, StringComparison.Ordinal);
        if (OperatingSystem.IsLinux())
        {
            Assert.Contains("SIGSEGV", printed, StringComparison.Ordinal);
            Assert.Contains("crashed thread ", printed, StringComparison.Ordinal);
            Assert.Contains("libc.so.6+", printed, StringComparison.Ordinal);
        }

        _ = RemoveDirectoryRecursive(folder);
    }

    /// The child's half of the test above: passes untouched in an ordinary run, and crashes only
    /// in the child that test starts.
    [Fact]
    public unsafe void CrashesWhenTheTestAsks()
    {
        if (Environment.GetEnvironmentVariable(CrashProbeVariable) != "1")
        {
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            _ = StringLength(null);
        }

        Environment.FailFast("the crash watcher's test crashes here");
    }

    [LibraryImport("libc", EntryPoint = "strlen")]
    private static unsafe partial nuint StringLength(byte* text);
}
