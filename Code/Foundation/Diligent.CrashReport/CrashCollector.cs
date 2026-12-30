using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Http;
using FileMode = Diligent.Core.IO.FileMode;
using FileStream = Diligent.Core.IO.FileStream;
using Path = Diligent.Core.IO.Path;

namespace Diligent.CrashReport;

/// Keeps the crash reports machines on the local network send, and shows them.
///
/// Each crash is a folder under the collector's: `crash.json` (the sender's metadata),
/// `report.txt` and, once every part has come, `dump.dmp.gz`. The pages list them newest first
/// and group them by signature, so a crash that keeps happening reads as one line with a count.
///
/// SENDING needs the token (`Authorization: Bearer &lt;token&gt;`); READING does not, since the reader
/// is a browser on the same network as the machines that sent them. The collector is meant for a
/// local network and nothing wider: it speaks plain HTTP.
///
/// Routes:
/// - `POST /api/crashes`: `{"metadata": {...}, "report": "..."}`, answered `{"id": "..."}`. The
///   same crash sent again gets the same id.
/// - `PUT /api/crashes/&lt;id&gt;/dump?part=&lt;n&gt;&amp;parts=&lt;count&gt;`: a part of the gzipped dump, in order
///   from 0; part 0 starts it over.
/// - `GET /api/crashes`: every crash's metadata, with its id and whether its dump came.
/// - `GET /`: the page. `GET /crash/&lt;id&gt;`: the report. `GET /crash/&lt;id&gt;/dump`: the gzipped dump.
public sealed class CrashCollector
{
    /// The body a request may carry: a dump's part with room for its headers.
    public const int MaxBodyBytes = CrashSender.PartBytes + (1024 * 1024);

    public const string MetadataFile = "crash.json";

    public const string ReportFile = "report.txt";

    public const string DumpFile = "dump.dmp.gz";

    /// A dump while its parts arrive.
    private const string PartialDumpFile = "dump.dmp.gz.part";

    /// The longest id: time, host, program and process id, trimmed to a folder name any system
    /// takes.
    private const int MaxIdLength = 120;

    private readonly string m_folder;

    /// Where each crash that arrives is said, and a kept one that does not read.
    private readonly System.IO.TextWriter? m_log;

    private readonly byte[] m_token;

    private readonly List<Crash> m_crashes = [];

    /// The next part each dump waits for.
    private readonly Dictionary<string, int> m_nextPart = new Dictionary<string, int>(StringComparer.Ordinal);

    public CrashCollector(string folder, string token, System.IO.TextWriter? log = null)
    {
        ArgumentNullException.ThrowIfNull(token);

        m_folder = folder;
        m_log = log;
        m_token = Encoding.UTF8.GetBytes(token);
        _ = FileSystem.CreateDirectory(folder);
        Load();
    }

    public int Count => m_crashes.Count;

    /// Answers one request; the HTTP server's handler.
    public HttpResponse Handle(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        string target = request.Target;
        int question = target.IndexOf('?', StringComparison.Ordinal);
        string path = (question < 0) ? target : target[..question];
        string query = (question < 0) ? string.Empty : target[(question + 1)..];
        string[] segments = path.Trim('/').Split('/');

        if ((request.Method == "POST") && (path == "/api/crashes"))
        {
            return Authorized(request) ? Receive(request) : Refused();
        }

        if ((request.Method == "PUT") && (segments.Length == 4) && (segments[0] == "api")
            && (segments[1] == "crashes") && (segments[3] == "dump"))
        {
            return Authorized(request) ? ReceiveDumpPart(segments[2], query, request) : Refused();
        }

        if (request.Method != "GET")
        {
            return HttpResponse.Text(405, "text/plain", "not a method this collector takes");
        }

        if (path == "/")
        {
            return HttpResponse.Text(200, "text/html; charset=utf-8", Page());
        }

        if (path == "/api/crashes")
        {
            return HttpResponse.Json(200, List());
        }

        if ((segments.Length >= 2) && (segments[0] == "crash") && (Find(segments[1]) is Crash crash))
        {
            if (segments.Length == 2)
            {
                return HttpResponse.Text(200, "text/plain; charset=utf-8",
                    ReadText(Path.Join(Folder(crash.Id), ReportFile)));
            }

            if ((segments.Length == 3) && (segments[2] == "dump") && crash.HasDump)
            {
                List<byte> dump = [];
                if (FileSystem.ReadFile(Path.Join(Folder(crash.Id), DumpFile), dump).IsOk)
                {
                    HttpResponse response = new HttpResponse();
                    response.AddHeader("Content-Type", "application/gzip");
                    response.AddHeader("Content-Disposition",
                        $"attachment; filename=\"{crash.Id}.dmp.gz\"");
                    response.Body = dump;
                    return response;
                }
            }
        }

        return HttpResponse.Text(404, "text/plain", "no such page");
    }

    private HttpResponse Receive(HttpRequest request)
    {
        string metadata;
        string report;
        Crash crash;
        try
        {
            using JsonDocument document = JsonDocument.Parse(request.BodyText);
            JsonElement root = document.RootElement;
            JsonElement fields = root.GetProperty("metadata");
            if (!fields.TryGetProperty("format", out JsonElement format)
                || (format.GetInt32() != CrashWatch.MetadataFormat))
            {
                return HttpResponse.Text(400, "text/plain", "not a crash this collector reads");
            }

            crash = Crash.From(fields);
            metadata = fields.GetRawText();
            report = root.TryGetProperty("report", out JsonElement text)
                ? text.GetString() ?? string.Empty
                : string.Empty;
        }
        catch (Exception exception) when ((exception is JsonException)
            || (exception is KeyNotFoundException) || (exception is InvalidOperationException)
            || (exception is FormatException))
        {
            return HttpResponse.Text(400, "text/plain", "the crash does not read: " + exception.Message);
        }

        crash.Id = IdOf(crash);
        if (Find(crash.Id) is Crash known)
        {
            return Answer(known.Id);
        }

        string folder = Folder(crash.Id);
        if (!FileSystem.CreateDirectory(folder)
            || !FileSystem.WriteFile(Path.Join(folder, MetadataFile), Encoding.UTF8.GetBytes(metadata)).IsOk
            || !FileSystem.WriteFile(Path.Join(folder, ReportFile), Encoding.UTF8.GetBytes(report)).IsOk)
        {
            return HttpResponse.Text(500, "text/plain", "the crash could not be stored");
        }

        m_crashes.Add(crash);
        m_log?.WriteLine($"crash {crash.Id}: {crash.Exit} {crash.Exception}");
        return Answer(crash.Id);
    }

    private HttpResponse ReceiveDumpPart(string id, string query, HttpRequest request)
    {
        if (Find(id) is not Crash crash)
        {
            return HttpResponse.Text(404, "text/plain", "no such crash");
        }

        int part = QueryNumber(query, "part");
        int parts = QueryNumber(query, "parts");
        if ((part < 0) || (parts <= 0) || (part >= parts))
        {
            return HttpResponse.Text(400, "text/plain", "part and parts are wanted, part below parts");
        }

        string partial = Path.Join(Folder(id), PartialDumpFile);
        if (part == 0)
        {
            _ = FileSystem.DeleteFile(partial);
            m_nextPart[id] = 0;
        }

        if (!m_nextPart.TryGetValue(id, out int expected) || (expected != part))
        {
            return HttpResponse.Text(409, "text/plain", string.Create(CultureInfo.InvariantCulture,
                $"part {expected} is wanted next; send from part 0 to start over"));
        }

        using (FileStream file = new FileStream(partial, FileMode.Append))
        {
            if (!file.IsValid || (file.Write(CollectionsMarshal.AsSpan(request.Body)) != request.Body.Count))
            {
                return HttpResponse.Text(500, "text/plain", "the part could not be stored");
            }
        }

        m_nextPart[id] = part + 1;
        if (part == parts - 1)
        {
            string dump = Path.Join(Folder(id), DumpFile);
            _ = FileSystem.DeleteFile(dump);
            if (!FileSystem.MoveFile(partial, dump))
            {
                return HttpResponse.Text(500, "text/plain", "the dump could not be stored");
            }

            _ = m_nextPart.Remove(id);
            crash.HasDump = true;
            m_log?.WriteLine($"crash {id}: dump received");
        }

        return Answer(id);
    }

    private bool Authorized(HttpRequest request)
    {
        const string Bearer = "Bearer ";
        string header = request.Header("Authorization");
        if (!header.StartsWith(Bearer, StringComparison.Ordinal))
        {
            return false;
        }

        byte[] given = Encoding.UTF8.GetBytes(header[Bearer.Length..]);
        return CryptographicOperations.FixedTimeEquals(given, m_token);
    }

    private static HttpResponse Refused() =>
        HttpResponse.Text(401, "text/plain", "this collector wants its token");

    private static HttpResponse Answer(string id)
    {
        using System.IO.MemoryStream json = new System.IO.MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(json))
        {
            writer.WriteStartObject();
            writer.WriteString("id", id);
            writer.WriteEndObject();
        }

        return HttpResponse.Json(200, Encoding.UTF8.GetString(json.ToArray()));
    }

    private string List()
    {
        using System.IO.MemoryStream json = new System.IO.MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(json))
        {
            writer.WriteStartArray();
            foreach (Crash crash in Newest())
            {
                writer.WriteStartObject();
                writer.WriteString("id", crash.Id);
                writer.WriteString("program", crash.Program);
                writer.WriteString("host", crash.Host);
                writer.WriteString("time", crash.Time);
                writer.WriteString("exit", crash.Exit);
                writer.WriteString("exception", crash.Exception);
                writer.WriteString("signature", crash.Signature);
                writer.WriteBoolean("dump", crash.HasDump);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(json.ToArray());
    }

    /// The page: crashes grouped by signature, most recent group first, then every crash.
    private string Page()
    {
        List<Crash> newest = Newest();
        List<string> order = [];
        Dictionary<string, List<Crash>> groups = new Dictionary<string, List<Crash>>(StringComparer.Ordinal);
        foreach (Crash crash in newest)
        {
            if (!groups.TryGetValue(crash.Signature, out List<Crash>? group))
            {
                group = [];
                groups.Add(crash.Signature, group);
                order.Add(crash.Signature);
            }

            group.Add(crash);
        }

        StringBuilder page = new StringBuilder();
        _ = page.Append("<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"><title>Crashes</title>")
            .Append("<style>body{font-family:sans-serif;margin:2em}table{border-collapse:collapse}")
            .Append("td,th{padding:4px 10px;border-bottom:1px solid #ccc;text-align:left;vertical-align:top}")
            .Append("code{font-size:90%}</style></head><body>\n");
        _ = page.Append("<h1>Crashes</h1>\n<p>").Append(newest.Count.ToString(CultureInfo.InvariantCulture))
            .Append(" crashes, ").Append(order.Count.ToString(CultureInfo.InvariantCulture))
            .Append(" kinds.</p>\n");

        _ = page.Append("<h2>By kind</h2>\n<table><tr><th>Count</th><th>Last</th><th>Program</th>")
            .Append("<th>How it ended</th><th>Exception</th><th>Hosts</th></tr>\n");
        foreach (string signature in order)
        {
            List<Crash> group = groups[signature];
            Crash last = group[0];
            List<string> hosts = [];
            foreach (Crash crash in group)
            {
                if (!hosts.Contains(crash.Host))
                {
                    hosts.Add(crash.Host);
                }
            }

            _ = page.Append("<tr><td>").Append(group.Count.ToString(CultureInfo.InvariantCulture))
                .Append("</td><td><a href=\"/crash/").Append(Html(last.Id)).Append("\">")
                .Append(Html(last.Time)).Append("</a></td><td>").Append(Html(last.Program))
                .Append("</td><td>").Append(Html(last.Exit)).Append("</td><td><code>")
                .Append(Html(last.Exception)).Append("</code></td><td>")
                .Append(Html(string.Join(", ", hosts))).Append("</td></tr>\n");
        }

        _ = page.Append("</table>\n<h2>Every crash</h2>\n<table><tr><th>Time</th><th>Host</th>")
            .Append("<th>Program</th><th>How it ended</th><th>Exception</th><th>Dump</th></tr>\n");
        foreach (Crash crash in newest)
        {
            _ = page.Append("<tr><td><a href=\"/crash/").Append(Html(crash.Id)).Append("\">")
                .Append(Html(crash.Time)).Append("</a></td><td>").Append(Html(crash.Host))
                .Append("</td><td>").Append(Html(crash.Program)).Append("</td><td>")
                .Append(Html(crash.Exit)).Append("</td><td><code>").Append(Html(crash.Exception))
                .Append("</code></td><td>");
            if (crash.HasDump)
            {
                _ = page.Append("<a href=\"/crash/").Append(Html(crash.Id)).Append("/dump\">dump</a>");
            }

            _ = page.Append("</td></tr>\n");
        }

        _ = page.Append("</table>\n</body></html>\n");
        return page.ToString();
    }

    private List<Crash> Newest()
    {
        List<Crash> newest = [.. m_crashes];
        newest.Sort((a, b) =>
        {
            int order = string.CompareOrdinal(b.Time, a.Time);
            return (order != 0) ? order : string.CompareOrdinal(b.Id, a.Id);
        });
        return newest;
    }

    /// The crashes already kept, read as the collector starts.
    private void Load()
    {
        List<string> ids = [];
        _ = FileSystem.ListDirectory(m_folder, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                ids.Add(name.ToString());
            }
        });

        foreach (string id in ids)
        {
            string metadata = ReadText(Path.Join(Folder(id), MetadataFile));
            if (metadata.Length == 0)
            {
                continue;
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(metadata);
                Crash crash = Crash.From(document.RootElement);
                crash.Id = id;
                crash.HasDump = FileSystem.FileExists(Path.Join(Folder(id), DumpFile));
                m_crashes.Add(crash);
            }
            catch (Exception exception) when ((exception is JsonException)
                || (exception is KeyNotFoundException) || (exception is InvalidOperationException)
                || (exception is FormatException))
            {
                m_log?.WriteLine($"crash {id} does not read, left out: {exception.Message}");
            }
        }
    }

    private Crash? Find(string id)
    {
        foreach (Crash crash in m_crashes)
        {
            if (crash.Id == id)
            {
                return crash;
            }
        }

        return null;
    }

    private string Folder(string id) => Path.Join(m_folder, id);

    /// `&lt;time&gt;-&lt;host&gt;-&lt;program&gt;-&lt;pid&gt;`, which names one crash on one machine: the same crash sent
    /// twice gets the same, and nothing a sender writes can climb out of the collector's folder.
    private static string IdOf(Crash crash)
    {
        string raw = string.Create(CultureInfo.InvariantCulture,
            $"{crash.Time}-{crash.Host}-{crash.Program}-{crash.ProcessId}");
        StringBuilder id = new StringBuilder();
        foreach (char c in raw)
        {
            if (char.IsAsciiLetterOrDigit(c) || (c == '-') || (c == '_') || (c == '.'))
            {
                _ = id.Append(c);
            }
            else if ((c == ':') || (c == ' '))
            {
                continue;
            }
            else
            {
                _ = id.Append('_');
            }

            if (id.Length == MaxIdLength)
            {
                break;
            }
        }

        // Never a dot alone or a leading dot: a folder name and nothing else.
        return id.ToString().TrimStart('.');
    }

    private static int QueryNumber(string query, string name)
    {
        foreach (string pair in query.Split('&'))
        {
            int equals = pair.IndexOf('=', StringComparison.Ordinal);
            if ((equals > 0) && (pair[..equals] == name)
                && int.TryParse(pair.AsSpan(equals + 1), NumberStyles.None, CultureInfo.InvariantCulture,
                    out int value))
            {
                return value;
            }
        }

        return -1;
    }

    private static string Html(string text) => WebUtility.HtmlEncode(text);

    private static string ReadText(string path)
    {
        List<byte> contents = [];
        return FileSystem.ReadFile(path, contents).IsOk
            ? Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(contents))
            : string.Empty;
    }

    /// One crash as the collector lists it.
    private sealed class Crash
    {
        public string Id { get; set; } = string.Empty;

        public string Program { get; private init; } = string.Empty;

        public string Host { get; private init; } = string.Empty;

        public string Time { get; private init; } = string.Empty;

        public int ProcessId { get; private init; }

        public string Exit { get; private init; } = string.Empty;

        public string Exception { get; private init; } = string.Empty;

        public string Signature { get; private init; } = string.Empty;

        public bool HasDump { get; set; }

        public static Crash From(JsonElement metadata) => new Crash
        {
            Program = metadata.GetProperty("program").GetString() ?? string.Empty,
            Host = metadata.GetProperty("host").GetString() ?? string.Empty,
            Time = metadata.GetProperty("time").GetString() ?? string.Empty,
            ProcessId = metadata.GetProperty("processId").GetInt32(),
            Exit = metadata.GetProperty("exit").GetString() ?? string.Empty,
            Exception = metadata.TryGetProperty("exception", out JsonElement exception)
                ? exception.GetString() ?? string.Empty
                : string.Empty,
            Signature = metadata.GetProperty("signature").GetString() ?? string.Empty,
        };
    }
}
