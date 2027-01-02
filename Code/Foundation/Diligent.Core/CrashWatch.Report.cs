namespace Diligent.Core;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Path = Diligent.Core.IO.Path;

/// The crash report: what the watcher writes beside a dump, so a crash can be read without a
/// debugger, and sent on.
///
/// The child keeps a run log (every line it logs, flushed as written) and, when a managed
/// exception goes unhandled, writes the exception with its stack and the thread's crash note. The
/// watcher then writes two files beside the dump, each named
/// `&lt;program&gt;-&lt;pid&gt;` and a suffix: the report, for a person, and the
/// metadata, for a tool, with a signature that is the same for two crashes that ended the same way
/// at the same place.
public static partial class CrashWatch
{
    /// The child's unhandled managed exception, its stack and its crash note.
    public const string ExceptionSuffix = ".exception.txt";

    /// The report a person reads.
    public const string ReportSuffix = ".report.txt";

    /// The report's facts, for a tool.
    public const string MetadataSuffix = ".crash.json";

    /// The metadata's own version, which a reader checks.
    public const int MetadataFormat = 1;

    /// The first lines of the run log in a report: how the program started (its version, its
    /// arguments).
    public const int LogHeadLines = 20;

    /// The last lines of the run log in a report: what it was doing when it crashed.
    public const int LogTailLines = 200;

    /// Frames a signature is made from: enough to tell two crashes apart, few enough that a
    /// change far down the stack does not split one crash into two.
    private const int SignatureFrames = 5;

    /// The files of one crash beside its dump, `&lt;program&gt;-&lt;pid&gt;` then one of
    /// these; a sender's own files join them through <see cref="AddCrashFileSuffix"/>, so pruning
    /// a dump takes them all.
    private static readonly List<string> CrashFileSuffixes =
        [ExceptionSuffix, ReportSuffix, MetadataSuffix];

    /// Where the child writes its exception, `&lt;folder&gt;/&lt;program&gt;-&lt;pid&gt;`, read
    /// from the dump's name.
    private static string? s_crashStem;

    /// Told of each report the watcher writes, with its path: the crash sender. Set before
    /// <see cref="Run"/>, in the watcher; runs on the watcher's thread once the child has gone.
    public static Action<string>? AfterCrash { get; set; }

    /// A file of a crash's that goes when its dump is pruned.
    public static void AddCrashFileSuffix(string suffix)
    {
        if (!CrashFileSuffixes.Contains(suffix))
        {
            CrashFileSuffixes.Add(suffix);
        }
    }

    /// `&lt;folder&gt;/&lt;program&gt;-&lt;pid&gt;`, which every file of one crash starts with.
    public static string CrashStem(string folder, string name, int processId) =>
        Path.Join(folder, $"{name}-{processId.ToString(CultureInfo.InvariantCulture)}");

    /// Keeps the newest <paramref name="keep"/> run logs in <paramref name="folder"/>.
    public static void PruneLogs(string folder, int keep)
    {
        List<(long Modified, string Path)> logs = [];
        _ = FileSystem.ListDirectory(folder, (name, isDirectory) =>
        {
            if (!isDirectory && name.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
            {
                string path = Path.Join(folder, name);
                if (FileSystem.TryStat(path, out _, out long modified))
                {
                    logs.Add((modified, path));
                }
            }
        });

        logs.Sort((a, b) => b.Modified.CompareTo(a.Modified));
        for (int index = Math.Max(keep, 0); index < logs.Count; ++index)
        {
            _ = FileSystem.DeleteFile(logs[index].Path);
        }
    }

    /// The child's run log: Information and up, each line flushed as it is written.
    private static void OpenRunLog(string path)
    {
        FileLogger log = new FileLogger(path, LogLevel.Information,
            ProgramName(Environment.GetCommandLineArgs()[0]), flushEachLine: true);
        if (!log.IsOpen)
        {
            log.Dispose();
            return;
        }

        GlobalLogger.RunLog = log;
        string started = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        string system = RuntimeInformation.OSDescription;
        string architecture = RuntimeInformation.OSArchitecture.ToString();
        string runtime = RuntimeInformation.FrameworkDescription;
        string commandLine = string.Join(' ', Environment.GetCommandLineArgs());
        log.Write(LogLevel.Information, string.Create(CultureInfo.InvariantCulture,
            $"process {Environment.ProcessId} started {started} on {system} ({architecture}), {runtime}; command line: {commandLine}"));
    }

    /// Writes the exception that is ending the child, its whole stack, and the crash note of the
    /// thread it was thrown on. The runtime is still whole here, which a native fault's is not.
    private static void OnChildUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        string? stem = s_crashStem;
        if (stem != null)
        {
            WriteUnhandledException(stem, e.ExceptionObject);
        }
    }

    /// The exception that ends the child, beside its dump: its text and stack, and the crash note
    /// of the thread it was thrown on, which is the thread this runs on.
    internal static void WriteUnhandledException(string stem, object? exception)
    {
        StringBuilder text = new StringBuilder();
        _ = text.Append(exception?.ToString() ?? "(no exception object)").Append('\n');
        ReadOnlySpan<char> note = CrashNoteScope.Current;
        if (!note.IsEmpty)
        {
            _ = text.Append("In: ").Append(note).Append('\n');
        }

        string written = text.ToString();
        _ = FileSystem.WriteFile(stem + ExceptionSuffix, Encoding.UTF8.GetBytes(written));
        GlobalLogger.RunLog?.Write(LogLevel.Critical,
            "unhandled exception: " + FirstLine(written));
    }

    /// Writes the report and the metadata for the child <paramref name="processId"/>, from what it
    /// left: its dump, the runtime's crash report, its exception and its run log.
    /// Returns the report's path, or null when it could not be written.
    public static string? WriteCrashReport(string folder, string name, int processId, int exitCode,
        bool windows, string? logFolder, DateTime timeUtc)
    {
        string stem = CrashStem(folder, name, processId);
        string dump = DumpPath(folder, name, processId);
        string exit = DescribeExit(exitCode, windows);

        StringBuilder text = new StringBuilder();
        _ = text.Append(name).Append(" crashed: ").Append(exit).Append('\n');
        _ = text.Append("time: ").Append(timeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)).Append('\n');
        _ = text.Append("host: ").Append(Environment.MachineName).Append('\n');
        _ = text.Append("system: ").Append(RuntimeInformation.OSDescription).Append(" (")
            .Append(RuntimeInformation.OSArchitecture.ToString()).Append(")\n");
        _ = text.Append("runtime: ").Append(RuntimeInformation.FrameworkDescription).Append('\n');
        _ = text.Append("process: ").Append(processId.ToString(CultureInfo.InvariantCulture)).Append('\n');

        bool hasDump = FileSystem.TryStat(dump, out long dumpBytes, out _);
        _ = text.Append("dump: ").Append(hasDump ? dump : "none").Append('\n');

        List<string> frames = [];
        string exception = ReadText(stem + ExceptionSuffix);
        if (exception.Length > 0)
        {
            _ = text.Append("\nunhandled exception:\n").Append(exception);
            ManagedFrames(exception, frames);
        }

        string crashReport = ReadText(dump + CrashReportSuffix);
        if (crashReport.Length > 0)
        {
            StringBuilder thread = new StringBuilder();
            try
            {
                FormatCrashedThread(crashReport, thread);
            }
            catch (Exception error) when ((error is JsonException)
                || (error is InvalidOperationException) || (error is KeyNotFoundException))
            {
                _ = thread.Append("  (the crash report could not be read: ").Append(error.Message)
                    .Append(")\n");
            }

            _ = text.Append('\n').Append(thread);
            if (frames.Count == 0)
            {
                NativeFrames(thread.ToString(), frames);
            }
        }

        if (logFolder != null)
        {
            string log = RunLogPath(logFolder, name, processId);
            AppendLog(text, log, ReadText(log));
        }

        string signature = Signature(name, exit, FirstLine(exception), frames);
        string report = stem + ReportSuffix;
        if (!FileSystem.WriteFile(report, Encoding.UTF8.GetBytes(text.ToString())).IsOk)
        {
            return null;
        }

        System.IO.MemoryStream json = new System.IO.MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(json, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("format", MetadataFormat);
            writer.WriteString("program", name);
            writer.WriteString("host", Environment.MachineName);
            writer.WriteString("system", RuntimeInformation.OSDescription);
            writer.WriteString("runtime", RuntimeInformation.FrameworkDescription);
            writer.WriteString("time", timeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
            writer.WriteNumber("processId", processId);
            writer.WriteNumber("exitCode", exitCode);
            writer.WriteString("exit", exit);
            writer.WriteString("exception", FirstLine(exception));
            writer.WriteString("signature", signature);
            writer.WriteString("dump", hasDump ? Path.Filename(dump).ToString() : string.Empty);
            writer.WriteNumber("dumpBytes", hasDump ? dumpBytes : 0);
            writer.WriteEndObject();
        }

        return FileSystem.WriteFile(stem + MetadataSuffix, json.ToArray()).IsOk ? report : null;
    }

    /// The same for two crashes of one program that ended the same way at the same place: how
    /// it ended, the exception's type and the top frames, hashed.
    public static string Signature(string name, string exit, string exception, List<string> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);

        // The type alone: the message often carries a value (a path, an index) that differs.
        int colon = exception.IndexOf(':', StringComparison.Ordinal);
        string type = (colon < 0) ? exception : exception[..colon];

        StringBuilder key = new StringBuilder();
        _ = key.Append(name).Append('\n').Append(exit).Append('\n').Append(type).Append('\n');
        for (int index = 0; (index < frames.Count) && (index < SignatureFrames); ++index)
        {
            _ = key.Append(frames[index]).Append('\n');
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key.ToString()));
        return Convert.ToHexStringLower(hash.AsSpan(0, 8));
    }

    /// A managed stack's frames, the method alone: `at A.B(C)` without the file and line, which
    /// move with any edit above them.
    public static void ManagedFrames(string exception, List<string> outFrames)
    {
        ArgumentNullException.ThrowIfNull(outFrames);

        foreach (string raw in exception.Split('\n'))
        {
            string line = raw.Trim();
            if (!line.StartsWith("at ", StringComparison.Ordinal))
            {
                continue;
            }

            int file = line.IndexOf(" in ", StringComparison.Ordinal);
            outFrames.Add((file < 0) ? line : line[..file]);
        }
    }

    /// The frames of a crashed thread as <see cref="FormatCrashedThread"/> printed them.
    private static void NativeFrames(string thread, List<string> outFrames)
    {
        foreach (string raw in thread.Split('\n'))
        {
            string line = raw.Trim();
            if (!line.StartsWith('#'))
            {
                continue;
            }

            int space = line.IndexOf(' ', StringComparison.Ordinal);
            outFrames.Add((space < 0) ? line : line[(space + 1)..]);
        }
    }

    /// The log's first and last lines, with a mark where lines were left out.
    private static void AppendLog(StringBuilder text, string path, string log)
    {
        if (log.Length == 0)
        {
            return;
        }

        string[] lines = log.TrimEnd('\n').Split('\n');
        _ = text.Append("\nlog (").Append(path).Append("):\n");
        if (lines.Length <= LogHeadLines + LogTailLines)
        {
            foreach (string line in lines)
            {
                _ = text.Append("  ").Append(line).Append('\n');
            }

            return;
        }

        for (int index = 0; index < LogHeadLines; ++index)
        {
            _ = text.Append("  ").Append(lines[index]).Append('\n');
        }

        _ = text.Append("  ... (")
            .Append((lines.Length - LogHeadLines - LogTailLines).ToString(CultureInfo.InvariantCulture))
            .Append(" lines)\n");
        for (int index = lines.Length - LogTailLines; index < lines.Length; ++index)
        {
            _ = text.Append("  ").Append(lines[index]).Append('\n');
        }
    }

    private static string ReadText(string path)
    {
        List<byte> contents = [];
        return FileSystem.ReadFile(path, contents).IsOk
            ? Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(contents))
            : string.Empty;
    }

    private static string FirstLine(string text)
    {
        int end = text.IndexOf('\n', StringComparison.Ordinal);
        return ((end < 0) ? text : text[..end]).TrimEnd('\r');
    }
}
