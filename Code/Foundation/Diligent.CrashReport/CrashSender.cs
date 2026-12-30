using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Http;
using FileMode = Diligent.Core.IO.FileMode;
using FileStream = Diligent.Core.IO.FileStream;
using Path = Diligent.Core.IO.Path;
using MemoryStream = System.IO.MemoryStream;
using Math = System.Math;

namespace Diligent.CrashReport;

/// Sends the crash watcher's reports, with their dumps, to the collector this machine names.
///
/// A program's Main is `CrashSender.Run(args, TheRealMain)`, which is CrashWatch.Run with the
/// sending added in the watcher: after a crash it sends the report it wrote, and as it starts it
/// sends any an earlier run could not (the collector was down, the machine was off the network).
/// A report goes once: a `.sent` file beside it, naming the collector's id for it, says so.
///
/// The upload is a POST of the report and its metadata, which answers with the crash's id, then
/// the dump, gzipped, in parts of <see cref="PartBytes"/>, each a PUT, so neither side holds a
/// whole heap dump in one request.
public static class CrashSender
{
    /// Beside a report that reached a collector: the id it was given there.
    public const string SentSuffix = ".sent";

    /// A dump's part: a request the collector's body limit takes with room.
    public const int PartBytes = 8 * 1024 * 1024;

    /// The most one request may take, connect to answer. A part of a dump on a local network
    /// takes well under a second.
    public const uint TimeoutMilliseconds = 60000;

    /// Sending at start and after a crash can overlap: one at a time, so neither sends a report
    /// the other has.
    private static readonly Lock s_sending = new Lock();

    /// <see cref="CrashWatch.Run"/>, sending reports when this machine names a collector.
    public static int Run(string[] args, Func<string[], int> main)
    {
        CrashWatch.AddCrashFileSuffix(SentSuffix);
        CrashServerAddress? server = CrashServerSettings.Read();
        if ((server != null) && !CrashWatch.IsWatchedChild)
        {
            string folder = CrashWatch.DumpFolder();
            CrashWatch.AfterCrash = _ => SendPending(folder, server, Console.Error);
            Thread earlier = new Thread(() => SendPending(folder, server, Console.Error))
            {
                IsBackground = true,
                Name = "Crash sender",
            };
            earlier.Start();
        }

        return CrashWatch.Run(args, main);
    }

    /// Sends every report in <paramref name="folder"/> that has not been sent, saying what
    /// happened to each on <paramref name="log"/>. Returns how many went.
    public static int SendPending(string folder, CrashServerAddress server, TextWriter log)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(log);

        lock (s_sending)
        {
            List<string> stems = [];
            _ = FileSystem.ListDirectory(folder, (name, isDirectory) =>
            {
                if (!isDirectory && name.EndsWith(CrashWatch.MetadataSuffix, StringComparison.Ordinal))
                {
                    stems.Add(Path.Join(folder, name[..^CrashWatch.MetadataSuffix.Length]));
                }
            });

            stems.Sort(StringComparer.Ordinal);
            int sent = 0;
            foreach (string stem in stems)
            {
                if (FileSystem.FileExists(stem + SentSuffix))
                {
                    continue;
                }

                if (Send(stem, server, out string id, out string error))
                {
                    _ = FileSystem.WriteFile(stem + SentSuffix,
                        Encoding.UTF8.GetBytes($"{id} {server}\n"));
                    log.WriteLine($"crash report {Path.Filename(stem).ToString()} sent to {server} as {id}");
                    sent++;
                }
                else
                {
                    // Tried again on the next start.
                    log.WriteLine($"crash report {Path.Filename(stem).ToString()} not sent to {server}: {error}");
                }
            }

            log.Flush();
            return sent;
        }
    }

    /// Sends the crash whose files start with <paramref name="stem"/>.
    public static bool Send(string stem, CrashServerAddress server, out string id, out string error)
    {
        ArgumentNullException.ThrowIfNull(server);

        id = string.Empty;
        string metadata = ReadText(stem + CrashWatch.MetadataSuffix);
        if (metadata.Length == 0)
        {
            error = "no metadata";
            return false;
        }

        string dumpName;
        MemoryStream body = new MemoryStream();
        try
        {
            using JsonDocument document = JsonDocument.Parse(metadata);
            dumpName = document.RootElement.TryGetProperty("dump", out JsonElement dump)
                ? dump.GetString() ?? string.Empty
                : string.Empty;
            using Utf8JsonWriter writer = new Utf8JsonWriter(body);
            writer.WriteStartObject();
            writer.WritePropertyName("metadata");
            document.RootElement.WriteTo(writer);
            writer.WriteString("report", ReadText(stem + CrashWatch.ReportSuffix));
            writer.WriteEndObject();
        }
        catch (JsonException exception)
        {
            error = "the metadata does not read: " + exception.Message;
            return false;
        }

        HttpRequest post = Request(server, "POST", "/api/crashes");
        post.AddHeader("Content-Type", "application/json");
        post.Body.AddRange(body.ToArray());
        if (!Exchange(server, post, out HttpResponse? answer, out error))
        {
            return false;
        }

        try
        {
            using JsonDocument reply = JsonDocument.Parse(answer!.BodyText);
            id = reply.RootElement.GetProperty("id").GetString() ?? string.Empty;
        }
        catch (Exception exception) when ((exception is JsonException)
            || (exception is KeyNotFoundException) || (exception is InvalidOperationException))
        {
            error = "the collector's answer does not read: " + exception.Message;
            return false;
        }

        if (id.Length == 0)
        {
            error = "the collector gave no id";
            return false;
        }

        if (dumpName.Length == 0)
        {
            return true;
        }

        string dumpPath = Path.Join(Path.Parent(stem), dumpName);
        if (!FileSystem.FileExists(dumpPath))
        {
            return true;
        }

        byte[]? packed = Pack(dumpPath);
        if (packed == null)
        {
            error = "the dump does not read";
            return false;
        }

        int parts = Math.Max(1, (packed.Length + PartBytes - 1) / PartBytes);
        for (int part = 0; part < parts; ++part)
        {
            int start = part * PartBytes;
            int length = Math.Min(PartBytes, packed.Length - start);
            HttpRequest put = Request(server, "PUT", string.Create(CultureInfo.InvariantCulture,
                $"/api/crashes/{id}/dump?part={part}&parts={parts}"));
            put.AddHeader("Content-Type", "application/gzip");
            put.Body.AddRange(packed.AsSpan(start, length));
            if (!Exchange(server, put, out _, out error))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"the dump's part {part + 1} of {parts}: {error}");
                return false;
            }
        }

        return true;
    }

    /// The dump, gzipped, read through a buffer rather than whole: a heap dump is hundreds of
    /// megabytes, and its packed form a quarter of that or less.
    public static byte[]? Pack(string path)
    {
        using FileStream file = new FileStream(path, FileMode.Read);
        if (!file.IsValid)
        {
            return null;
        }

        MemoryStream packed = new MemoryStream();
        using (GZipStream zip = new GZipStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            byte[] buffer = new byte[1024 * 1024];
            while (true)
            {
                int read = file.Read(buffer);
                if (read <= 0)
                {
                    break;
                }

                zip.Write(buffer, 0, read);
            }
        }

        return packed.ToArray();
    }

    private static HttpRequest Request(CrashServerAddress server, string method, string target)
    {
        HttpRequest request = new HttpRequest(method, target);
        request.AddHeader("Authorization", "Bearer " + server.Token);
        return request;
    }

    private static bool Exchange(CrashServerAddress server, HttpRequest request,
        out HttpResponse? response, out string error)
    {
        if (!HttpClient.Fetch(server.Host, server.Port, request, out response, out error,
                TimeoutMilliseconds))
        {
            return false;
        }

        if (response!.Status != 200)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"the collector answered {response.Status}: {response.BodyText}");
            return false;
        }

        return true;
    }

    private static string ReadText(string path)
    {
        List<byte> contents = [];
        return FileSystem.ReadFile(path, contents).IsOk
            ? Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(contents))
            : string.Empty;
    }
}
