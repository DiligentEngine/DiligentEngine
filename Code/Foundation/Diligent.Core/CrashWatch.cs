using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Diligent.Core.IO;
using Path = Diligent.Core.IO.Path;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Diligent.Core;

/// Runs a program under a watcher that reports how it crashed, a native fault included.
///
/// WHY A SECOND PROCESS: a crash reporter in the crashing process cannot be written in C#. On
/// Linux the runtime owns the fault signals (it turns a null dereference in managed code into a
/// NullReferenceException), so a handler of ours either breaks that or never sees a native fault;
/// on Windows a filter of ours runs on whatever thread faulted, often a driver's, an audio
/// mixer's or a physics worker's, where running managed code means joining a runtime whose heap
/// may be what broke. The runtime has its own reporter that does not run managed code: on a
/// fatal crash it starts `createdump` against itself, which writes a dump and, on Linux, a crash
/// report of every thread's native and managed frames. It is switched on only by environment
/// variables read as the runtime starts, so the program starts itself again with them set, waits,
/// and reads what was left.
///
/// Each executable's Main is `CrashWatch.Run(args, TheRealMain)`, or CrashSender.Run (in
/// Diligent.CrashReport) for a tool whose crashes go to a collector. The watcher writes nothing
/// but the child's run log on a clean exit and returns the child's exit code, so a caller cannot
/// tell it is there; standard input, output and error are the child's own, inherited, so a tool
/// speaking over stdio works.
///
/// Not watched: with <see cref="WatchVariable"/> set to "off", when the runtime's dump is already
/// switched on in the environment (the user's own settings win), under a debugger (it would
/// attach to the watcher), under NativeAOT (no createdump), and where a process cannot start
/// another (Android, the browser).
public static partial class CrashWatch
{
    /// Set in the child to the watcher's process id and the variables it added, which the child
    /// takes out of its own environment so what it starts in turn is not caught up in them; "off"
    /// in the environment runs a program unwatched.
    public const string WatchVariable = "DILIGENT_CRASH_WATCH";

    public const string WatchOff = "off";

    /// Whether this process was started by a watcher, read before <see cref="Run"/> takes the
    /// marker out of the environment: what only the watcher should do (send crash reports) asks.
    public static bool IsWatchedChild =>
        ChildMarker.TryParse(Environment.GetEnvironmentVariable(WatchVariable), out _);

    /// Dumps kept in the folder, the newest first: an editor's heap dump is hundreds of
    /// megabytes, so a crash loop must not fill the disk.
    public const int KeptDumps = 5;

    /// The crashed thread's frames printed; the crash report holds the rest.
    public const int PrintedFrames = 48;

    /// The runtime's own switches, as its documentation names them.
    public const string EnableDumpVariable = "DOTNET_DbgEnableMiniDump";
    public const string DumpTypeVariable = "DOTNET_DbgMiniDumpType";
    public const string DumpNameVariable = "DOTNET_DbgMiniDumpName";
    public const string CrashReportVariable = "DOTNET_EnableCrashReport";

    /// A heap dump: the managed heap and every thread's stack, which is what reading a managed
    /// crash needs. A mini dump (1) has the stacks without the heap.
    private const string HeapDump = "2";

    /// The crash report createdump writes beside the dump (Linux and macOS only).
    public const string CrashReportSuffix = ".crashreport.json";

    /// Set in the child to its run log's path, `%p` standing for its process id: every line the
    /// program logs goes there as well, so the lines before a crash outlive it.
    public const string LogVariable = "DILIGENT_CRASH_LOG";

    /// Run logs kept in the log folder, the newest first.
    public const int KeptLogs = 20;

    private const int SigHup = 1;
    private const int SigTerm = 15;
    private const int PrSetPdeathsig = 1;

    /// Runs <paramref name="main"/> under the watcher, or directly when it is not watched or is
    /// the watched child. Returns what <paramref name="main"/> returned, through the watcher.
    public static int Run(string[] args, Func<string[], int> main)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(main);

        string? watch = Environment.GetEnvironmentVariable(WatchVariable);
        if (ChildMarker.TryParse(watch, out ChildMarker marker))
        {
            EnterChild(marker);
            return main(args);
        }

        string? executable = Environment.ProcessPath;
        if (!ShouldWatch(watch, Environment.GetEnvironmentVariable(EnableDumpVariable),
                Debugger.IsAttached) || (executable == null))
        {
            return main(args);
        }

        // Under the muxer (`dotnet app.dll`) the process is dotnet, and the program is its first
        // argument.
        List<string> arguments = [];
        if (ProgramName(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            arguments.Add(Environment.GetCommandLineArgs()[0]);
        }

        arguments.AddRange(args);

        string name = ProgramName(Environment.GetCommandLineArgs()[0]);
        string folder = DumpFolder();
        string logFolder = LogFolder();
        System.Diagnostics.Process? child = StartChild(executable, arguments, name, folder,
            Environment.GetEnvironmentVariable(DumpTypeVariable), logFolder);
        if (child == null)
        {
            // Not being able to watch is no reason not to run.
            return main(args);
        }

        return Watch(child, name, folder, Console.Error, logFolder, AfterCrash);
    }

    /// Whether a program not already the child is watched, from what its environment holds.
    public static bool ShouldWatch(string? watchVariable, string? enableDumpVariable,
        bool debuggerAttached)
    {
        if (string.Equals(watchVariable, WatchOff, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(enableDumpVariable) || debuggerAttached)
        {
            return false;
        }

        // NativeAOT has no createdump: a published player's crash is the system's to dump.
        return System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported
            && !RunningSystem.IsAndroid && !OperatingSystem.IsBrowser()
            && !OperatingSystem.IsWasi() && !OperatingSystem.IsIOS();
    }

    /// A program's name from its path: the file name without `.dll` or `.exe`. Not the stem,
    /// since an apphost has no extension and `Diligent.Tools.Mcp` would lose its `.Mcp`.
    public static string ProgramName(string path)
    {
        ReadOnlySpan<char> name = Path.Filename(path);
        if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return name.ToString();
    }

    /// Where dumps go: the user data folder's Crashes.
    public static string DumpFolder() =>
        Path.Join(SystemPaths.GetUserDataDirectory(), "Crashes");

    /// The dump the runtime writes for <paramref name="processId"/>, the name the watcher gave it.
    public static string DumpPath(string folder, string name, int processId) =>
        Path.Join(folder, $"{name}-{processId.ToString(CultureInfo.InvariantCulture)}.dmp");

    /// What the watcher adds to the child's environment. The dump's type is left alone when the
    /// user set one; everything else the watcher only sets when the dump is off, which is the
    /// only time it watches.
    public static List<KeyValuePair<string, string>> ChildEnvironment(string folder, string name,
        string? userDumpType, string? logFolder = null)
    {
        List<KeyValuePair<string, string>> added =
        [
            new(EnableDumpVariable, "1"),
            new(DumpNameVariable, Path.Join(folder, name + "-%p.dmp")),
            new(CrashReportVariable, "1"),
        ];
        if (string.IsNullOrEmpty(userDumpType))
        {
            added.Add(new(DumpTypeVariable, HeapDump));
        }

        if (logFolder != null)
        {
            added.Add(new(LogVariable, Path.Join(logFolder, name + "-%p.log")));
        }

        return added;
    }

    /// Where run logs go: the user data folder's Logs.
    public static string LogFolder() =>
        Path.Join(SystemPaths.GetUserDataDirectory(), "Logs");

    /// The run log of the child <paramref name="processId"/>.
    public static string RunLogPath(string logFolder, string name, int processId) =>
        Path.Join(logFolder, $"{name}-{processId.ToString(CultureInfo.InvariantCulture)}.log");

    /// Keeps the newest <paramref name="keep"/> dumps in <paramref name="folder"/>, each with its
    /// crash report, and deletes the rest. A file that will not go is left.
    public static void PruneDumps(string folder, int keep)
    {
        List<(long Modified, string Path)> dumps = [];
        _ = FileSystem.ListDirectory(folder, (name, isDirectory) =>
        {
            if (!isDirectory && name.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase))
            {
                string path = Path.Join(folder, name);
                if (FileSystem.TryStat(path, out _, out long modified))
                {
                    dumps.Add((modified, path));
                }
            }
        });

        dumps.Sort((a, b) => b.Modified.CompareTo(a.Modified));
        for (int index = Math.Max(keep, 0); index < dumps.Count; ++index)
        {
            // One that will not go is tried again on the next start.
            string dump = dumps[index].Path;
            _ = FileSystem.DeleteFile(dump);
            _ = FileSystem.DeleteFile(dump + CrashReportSuffix);
            string stem = dump[..^".dmp".Length];
            foreach (string suffix in CrashFileSuffixes)
            {
                _ = FileSystem.DeleteFile(stem + suffix);
            }
        }
    }

    /// What an exit code says about how the process ended, for the report's first line: a
    /// signal on Linux and macOS (128 + its number), an NTSTATUS on Windows.
    public static string DescribeExit(int exitCode, bool windows)
    {
        if (windows)
        {
            string hex = "0x" + exitCode.ToString("X8", CultureInfo.InvariantCulture);
            string? what = unchecked((uint)exitCode) switch
            {
                0xC0000005 => "access violation",
                0xC00000FD => "stack overflow",
                0xC0000409 => "fail fast",
                0xC000001D => "illegal instruction",
                0xE0434352 => "unhandled .NET exception",
                _ => null,
            };
            return (what == null) ? $"exit {hex}" : $"{what} ({hex})";
        }

        if (exitCode > 128)
        {
            string? signal = (exitCode - 128) switch
            {
                4 => "SIGILL",
                6 => "SIGABRT",
                7 => "SIGBUS",
                8 => "SIGFPE",
                9 => "SIGKILL",
                11 => "SIGSEGV",
                _ => null,
            };
            if (signal != null)
            {
                return $"{signal} (exit {exitCode.ToString(CultureInfo.InvariantCulture)})";
            }
        }

        return $"exit {exitCode.ToString(CultureInfo.InvariantCulture)}";
    }

    /// Writes the report for a child that left a dump: how it ended, where the dump and crash
    /// report are, and the crashed thread's frames when there is a crash report to read them
    /// from (there is none on Windows).
    public static void WriteReport(TextWriter output, string name, int exitCode, string dump,
        bool windows)
    {
        ArgumentNullException.ThrowIfNull(output);

        StringBuilder text = new StringBuilder();
        text.Append("\n=== ").Append(name).Append(" crashed: ")
            .Append(DescribeExit(exitCode, windows)).Append(" ===\n");
        text.Append("  dump: ").Append(dump).Append('\n');

        string report = dump + CrashReportSuffix;
        List<byte> contents = [];
        if (FileSystem.ReadFile(report, contents).IsOk)
        {
            text.Append("  crash report: ").Append(report).Append('\n');
            try
            {
                FormatCrashedThread(Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(contents)), text);
            }
            catch (Exception exception) when ((exception is JsonException)
                || (exception is InvalidOperationException) || (exception is KeyNotFoundException))
            {
                text.Append("  (the crash report could not be read: ").Append(exception.Message)
                    .Append(")\n");
            }
        }

        text.Append("  native frames: addr2line -e <module> -f -C <offset>; the managed state, the "
            + "crash note included: dotnet-dump analyze <dump>\n");
        output.Write(text.ToString());
        output.Flush();
    }

    /// The crashed thread of a createdump crash report, one frame a line: a native frame as
    /// module+offset (and its symbol when the report has one), a managed one as assembly!method.
    /// A managed frame with no method is code the runtime could not name, such as a stub or
    /// code that is no longer loaded.
    public static void FormatCrashedThread(string crashReport, StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(text);

        using JsonDocument document = JsonDocument.Parse(crashReport);
        JsonElement threads = document.RootElement.GetProperty("payload").GetProperty("threads");
        foreach (JsonElement thread in threads.EnumerateArray())
        {
            if (Read(thread, "crashed") != "true")
            {
                continue;
            }

            text.Append("  crashed thread ").Append(Read(thread, "native_thread_id") ?? "?")
                .Append((Read(thread, "is_managed") == "true") ? " (managed)" : " (native)");
            string? exception = Read(thread, "managed_exception_type");
            if (exception != null)
            {
                text.Append(", exception ").Append(exception);
            }

            text.Append(":\n");
            if (!thread.TryGetProperty("stack_frames", out JsonElement frames))
            {
                return;
            }

            int index = 0;
            foreach (JsonElement frame in frames.EnumerateArray())
            {
                if (index == PrintedFrames)
                {
                    text.Append("    ... (the rest are in the crash report)\n");
                    break;
                }

                text.Append("    #").Append(index.ToString(CultureInfo.InvariantCulture))
                    .Append(' ').Append(FormatFrame(frame)).Append('\n');
                ++index;
            }

            return;
        }

        text.Append("  (the crash report names no crashed thread)\n");
    }

    private static string FormatFrame(JsonElement frame)
    {
        string? method = Read(frame, "method_name");
        if (Read(frame, "is_managed") == "true")
        {
            if (method == null)
            {
                return "managed code the runtime could not name at " + (Read(frame, "native_address") ?? "?");
            }

            return $"{Read(frame, "filename") ?? "?"}!{method} +IL {Read(frame, "il_offset") ?? "?"}";
        }

        string? module = Read(frame, "native_module");
        if (module == null)
        {
            return "native code in no module at " + (Read(frame, "native_address") ?? "?");
        }

        string line = $"{module}+{Read(frame, "native_image_offset") ?? "?"}";
        string? symbol = Read(frame, "unmanaged_name");
        return (symbol == null) ? line : $"{line} {symbol}";
    }

    private static string? Read(JsonElement element, string property) =>
        (element.TryGetProperty(property, out JsonElement value)
            && (value.ValueKind == JsonValueKind.String))
            ? value.GetString()
            : (value.ValueKind == JsonValueKind.True) ? "true"
            : (value.ValueKind == JsonValueKind.False) ? "false" : null;

    /// Starts the child with the runtime's dump on, or null when it will not start.
    public static System.Diagnostics.Process? StartChild(string executable,
        IReadOnlyList<string> arguments, string name, string folder, string? userDumpType,
        string? logFolder = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        List<KeyValuePair<string, string>> added = ChildEnvironment(folder, name, userDumpType,
            logFolder);
        ProcessStartInfo start = new ProcessStartInfo(executable) { UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        List<string> names = [];
        foreach (KeyValuePair<string, string> variable in added)
        {
            start.Environment[variable.Key] = variable.Value;
            names.Add(variable.Key);
        }

        start.Environment[WatchVariable] = new ChildMarker(Environment.ProcessId, names).ToString();

        try
        {
            _ = FileSystem.CreateDirectory(folder);

            // One less than kept, so with this run's the folder holds KeptDumps.
            PruneDumps(folder, KeptDumps - 1);
            if (logFolder != null)
            {
                _ = FileSystem.CreateDirectory(logFolder);
                PruneLogs(logFolder, KeptLogs - 1);
            }
            return System.Diagnostics.Process.Start(start);
        }
        catch (Exception exception) when ((exception is System.ComponentModel.Win32Exception)
            || (exception is InvalidOperationException) || (exception is PlatformNotSupportedException))
        {
            Console.Error.WriteLine($"{name}: running without the crash watcher: {exception.Message}");
            return null;
        }
    }

    /// Waits for the child, reports a crash it left a dump for, and returns its exit code. The
    /// report is printed and written beside the dump, its log's first and last lines in it when
    /// <paramref name="logFolder"/> holds the child's run log, and <paramref name="afterCrash"/>
    /// is handed the report's path.
    public static int Watch(System.Diagnostics.Process child, string name, string folder,
        TextWriter report, string? logFolder = null, Action<string>? afterCrash = null)
    {
        ArgumentNullException.ThrowIfNull(child);

        using (child)
        using (WindowsJob? job = OperatingSystem.IsWindows() ? WindowsJob.Create(child) : null)
        using (SignalForwarding signals = new SignalForwarding(child.Id))
        {
            child.WaitForExit();
            int exitCode = child.ExitCode;
            bool windows = OperatingSystem.IsWindows();
            string dump = DumpPath(folder, name, child.Id);
            if (FileSystem.FileExists(dump)
                || FileSystem.FileExists(CrashStem(folder, name, child.Id) + ExceptionSuffix))
            {
                WriteReport(report, name, exitCode, dump, windows);
                string? written = WriteCrashReport(folder, name, child.Id, exitCode, windows,
                    logFolder, DateTime.UtcNow);
                if (written != null)
                {
                    report.Write($"  report: {written}\n");
                    report.Flush();
                    afterCrash?.Invoke(written);
                }
            }
            else if (!windows && (exitCode == 128 + 9))
            {
                // No dump is written for SIGKILL; the out of memory killer is the usual sender.
                report.Write($"\n=== {name} was killed (SIGKILL): no dump; the system log says whether "
                    + "it ran out of memory ===\n");
                report.Flush();
            }

            return exitCode;
        }
    }

    /// The child's side: the watcher's variables out of the environment, so what it starts is
    /// not caught up in them (a launcher's editor watches itself), and on Linux, the child ends
    /// when its watcher does, killed or not.
    private static void EnterChild(ChildMarker marker)
    {
        // Read before they are taken out: where this run's crash files and log go.
        string id = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        string? dumpName = Environment.GetEnvironmentVariable(DumpNameVariable);
        string? logName = Environment.GetEnvironmentVariable(LogVariable);

        foreach (string variable in marker.Added)
        {
            Environment.SetEnvironmentVariable(variable, null);
        }

        Environment.SetEnvironmentVariable(WatchVariable, null);

        if ((dumpName != null) && dumpName.EndsWith(".dmp", StringComparison.Ordinal))
        {
            s_crashStem = dumpName.Replace("%p", id, StringComparison.Ordinal)[..^".dmp".Length];
            AppDomain.CurrentDomain.UnhandledException += OnChildUnhandledException;
        }

        if (logName != null)
        {
            OpenRunLog(logName.Replace("%p", id, StringComparison.Ordinal));
        }

        if (RunningSystem.IsLinux)
        {
            // SIGTERM, so the child shuts down as it would for a kill by PID.
            _ = SetParentDeathSignal(PrSetPdeathsig, SigTerm);
        }
    }

    /// The child's marker: the watcher's process id, then the variables it added.
    public readonly struct ChildMarker
    {
        public ChildMarker(int watcher, IReadOnlyList<string> added)
        {
            Watcher = watcher;
            Added = added;
        }

        public int Watcher { get; }

        public IReadOnlyList<string> Added { get; }

        public override string ToString() =>
            Watcher.ToString(CultureInfo.InvariantCulture) + ";" + string.Join(',', Added);

        public static bool TryParse(string? text, out ChildMarker marker)
        {
            marker = default;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            int split = text.IndexOf(';', StringComparison.Ordinal);
            string id = (split < 0) ? text : text[..split];
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int watcher))
            {
                return false;
            }

            string[] added = (split < 0)
                ? []
                : text[(split + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries);
            marker = new ChildMarker(watcher, added);
            return true;
        }
    }

    /// The watcher stays while the child runs. Ctrl+C and Ctrl+Break reach the child from the
    /// terminal or console it shares, so the watcher only ignores them; a stop sent to the
    /// watcher alone (a kill by its PID, a closed terminal) it passes on.
    private sealed class SignalForwarding : IDisposable
    {
        private readonly List<PosixSignalRegistration> m_registrations = [];

        public SignalForwarding(int child)
        {
            if (OperatingSystem.IsBrowser() || OperatingSystem.IsWasi())
            {
                return;
            }

            m_registrations.Add(PosixSignalRegistration.Create(PosixSignal.SIGINT,
                context => context.Cancel = true));
            m_registrations.Add(PosixSignalRegistration.Create(PosixSignal.SIGQUIT,
                context => context.Cancel = true));
            if (!OperatingSystem.IsWindows())
            {
                m_registrations.Add(PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
                {
                    context.Cancel = true;
                    _ = SendSignal(child, SigTerm);
                }));
                m_registrations.Add(PosixSignalRegistration.Create(PosixSignal.SIGHUP, context =>
                {
                    context.Cancel = true;
                    _ = SendSignal(child, SigHup);
                }));
            }
        }

        public void Dispose()
        {
            foreach (PosixSignalRegistration registration in m_registrations)
            {
                registration.Dispose();
            }
        }
    }

    [LibraryImport("libc", EntryPoint = "kill")]
    private static partial int SendSignal(int process, int signal);

    [LibraryImport("libc", EntryPoint = "prctl")]
    private static partial int SetParentDeathSignal(int option, nint signal);
}
