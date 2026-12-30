using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Threading;
using Diligent.Core;
using Diligent.Http;
using Xunit;
using Path = Diligent.Core.IO.Path;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.CrashReport.Tests;

/// Which collector a machine names, what the collector keeps and shows, and a crash going from
/// the watcher's folder to a collector over real loopback sockets.
public class CrashReportTests
{
    private const string Scratch = "scratch_crashreport";

    private const string Token = "0123456789abcdef";

    /// The environment wins over the file; "off" or a missing token sends nothing; a host alone
    /// takes the default port; what does not read names no collector.
    [Fact]
    public void TheCollectorIsNamedByTheEnvironmentThenTheFile()
    {
        string folder = Path.Join(Scratch, "settings");
        _ = RemoveDirectoryRecursive(folder);
        Assert.True(CreateDirectory(folder));
        string file = Path.Join(folder, CrashServerSettings.FileName);
        Assert.True(WriteFile(file, Encoding.UTF8.GetBytes(
            "{\"server\": \"box.local\", \"token\": \"from-file\"}")).IsOk);

        CrashServerAddress? fromEnvironment = CrashServerSettings.Read("10.0.0.5:7500", "from-env", file);
        Assert.NotNull(fromEnvironment);
        Assert.Equal("10.0.0.5", fromEnvironment.Host);
        Assert.Equal(7500, fromEnvironment.Port);
        Assert.Equal("from-env", fromEnvironment.Token);

        CrashServerAddress? fromFile = CrashServerSettings.Read(null, null, file);
        Assert.NotNull(fromFile);
        Assert.Equal("box.local", fromFile.Host);
        Assert.Equal(CrashServerSettings.DefaultPort, fromFile.Port);
        Assert.Equal("from-file", fromFile.Token);

        Assert.Null(CrashServerSettings.Read("off", "from-env", file));
        Assert.Null(CrashServerSettings.Read("10.0.0.5:7500", null, file));
        Assert.Null(CrashServerSettings.Read("10.0.0.5:port", "t", file));
        Assert.Null(CrashServerSettings.Read("10.0.0.5:0", "t", file));
        Assert.Null(CrashServerSettings.Read(null, null, Path.Join(folder, "none.json")));

        Assert.True(WriteFile(file, Encoding.UTF8.GetBytes("{\"server\": \"box\"}")).IsOk);
        Assert.Null(CrashServerSettings.Read(null, null, file));
        Assert.True(WriteFile(file, Encoding.UTF8.GetBytes("not json")).IsOk);
        Assert.Null(CrashServerSettings.Read(null, null, file));

        _ = RemoveDirectoryRecursive(folder);
    }

    /// A crash and its dump's parts kept, refused without the token, the same crash sent twice
    /// kept once, a part out of order refused, and all of it listed, shown and read back by a
    /// collector started over the same folder.
    [Fact]
    public void TheCollectorKeepsACrashAndItsDumpAndShowsThem()
    {
        string folder = Path.Join(Scratch, "collector");
        _ = RemoveDirectoryRecursive(folder);
        CrashCollector collector = new CrashCollector(folder, Token);

        HttpRequest crash = Post(Metadata("Diligent.Tools.Editor", "box", "abc123"), "the report");
        HttpRequest unsigned = Post(Metadata("Diligent.Tools.Editor", "box", "abc123"), "the report");
        unsigned.Headers.Clear();
        Assert.Equal(401, collector.Handle(unsigned).Status);
        HttpRequest wrong = Post(Metadata("Diligent.Tools.Editor", "box", "abc123"), "the report");
        wrong.Headers[0] = new HttpHeader("Authorization", "Bearer not-the-token");
        Assert.Equal(401, collector.Handle(wrong).Status);
        Assert.Equal(0, collector.Count);

        HttpResponse answer = collector.Handle(crash);
        Assert.Equal(200, answer.Status);
        string id = IdIn(answer);
        Assert.Equal(id, IdIn(collector.Handle(Post(Metadata("Diligent.Tools.Editor", "box", "abc123"), "the report"))));
        Assert.Equal(1, collector.Count);

        Assert.Equal(409, collector.Handle(Part(id, 1, 2, [3, 4])).Status);
        Assert.Equal(200, collector.Handle(Part(id, 0, 2, [1, 2])).Status);
        Assert.Equal(200, collector.Handle(Part(id, 1, 2, [3, 4])).Status);
        Assert.Equal(404, collector.Handle(Part("no-such-crash", 0, 1, [1])).Status);

        HttpResponse page = collector.Handle(new HttpRequest("GET", "/"));
        Assert.Equal(200, page.Status);
        Assert.Contains("Diligent.Tools.Editor", page.BodyText, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException: the deck is empty", page.BodyText, StringComparison.Ordinal);
        Assert.Contains($"/crash/{id}/dump", page.BodyText, StringComparison.Ordinal);

        Assert.Equal("the report", collector.Handle(new HttpRequest("GET", $"/crash/{id}")).BodyText);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, collector.Handle(new HttpRequest("GET", $"/crash/{id}/dump")).Body.ToArray());

        using (JsonDocument list = JsonDocument.Parse(collector.Handle(new HttpRequest("GET", "/api/crashes")).BodyText))
        {
            JsonElement first = list.RootElement[0];
            Assert.Equal(id, first.GetProperty("id").GetString());
            Assert.True(first.GetProperty("dump").GetBoolean());
            Assert.Equal("abc123", first.GetProperty("signature").GetString());
        }

        // A second crash of the same kind on another machine: one kind, two crashes.
        _ = collector.Handle(Post(Metadata("Diligent.Tools.Editor", "deck", "abc123", processId: 9), "another"));
        Assert.Contains("2 crashes, 1 kinds", collector.Handle(new HttpRequest("GET", "/")).BodyText,
            StringComparison.Ordinal);

        CrashCollector again = new CrashCollector(folder, Token);
        Assert.Equal(2, again.Count);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, again.Handle(new HttpRequest("GET", $"/crash/{id}/dump")).Body.ToArray());

        _ = RemoveDirectoryRecursive(folder);
    }

    /// Nothing a sender writes reaches past the collector's folder, and the page shows it as
    /// text, never as markup.
    [Fact]
    public void WhatASenderWritesStaysInTheCollectorsFolderAndIsShownAsText()
    {
        string folder = Path.Join(Scratch, "hostile");
        _ = RemoveDirectoryRecursive(folder);
        CrashCollector collector = new CrashCollector(folder, Token);

        HttpResponse answer = collector.Handle(Post(Metadata("../../escape", "<b>host</b>", "s"), "r"));
        Assert.Equal(200, answer.Status);
        string id = IdIn(answer);
        Assert.DoesNotContain("/", id, StringComparison.Ordinal);
        Assert.DoesNotContain("\\", id, StringComparison.Ordinal);
        Assert.False(id.StartsWith('.'));
        Assert.True(DirectoryExists(Path.Join(folder, id)));

        string page = collector.Handle(new HttpRequest("GET", "/")).BodyText;
        Assert.DoesNotContain("<b>host</b>", page, StringComparison.Ordinal);
        Assert.Contains("&lt;b&gt;host&lt;/b&gt;", page, StringComparison.Ordinal);

        HttpRequest notACrash = new HttpRequest("POST", "/api/crashes");
        notACrash.AddHeader("Authorization", "Bearer " + Token);
        notACrash.SetBodyText("{\"metadata\": {\"format\": 99}}");
        Assert.Equal(400, collector.Handle(notACrash).Status);

        _ = RemoveDirectoryRecursive(folder);
    }

    /// END TO END: the watcher's report and a dump of several parts go to a collector over a
    /// loopback socket, arrive whole, and are sent once; a wrong token sends nothing and is tried
    /// again later.
    [Fact]
    public void ACrashIsSentToTheCollectorOnce()
    {
        string root = Path.Join(Scratch, "send");
        string crashes = Path.Join(root, "Crashes");
        _ = RemoveDirectoryRecursive(root);
        Assert.True(CreateDirectory(crashes));

        // Random bytes do not pack, so the dump takes three parts.
        byte[] dump = new byte[(2 * CrashSender.PartBytes) + 1000];
        new System.Random(7).NextBytes(dump);
        Assert.True(WriteFile(CrashWatch.DumpPath(crashes, "Tool", 41), dump).IsOk);
        Assert.True(WriteFile(CrashWatch.CrashStem(crashes, "Tool", 41) + CrashWatch.ExceptionSuffix,
            Encoding.UTF8.GetBytes("System.InvalidOperationException: sent\n   at A.B()\n")).IsOk);
        string? report = CrashWatch.WriteCrashReport(crashes, "Tool", 41, 134, windows: false, null,
            DateTime.UtcNow);
        Assert.NotNull(report);

        CrashCollector collector = new CrashCollector(Path.Join(root, "Collector"), Token);
        HttpServerConfig config = HttpServerConfig.Create();
        config.MaxBodyBytes = CrashCollector.MaxBodyBytes;
        using HttpServer server = new HttpServer();
        server.SetHandler(collector.Handle);
        Assert.True(server.Start(config));

        StringWriter log = new StringWriter();
        int refused = Exchange(server, () => CrashSender.SendPending(crashes,
            new CrashServerAddress("127.0.0.1", server.BoundPort, "wrong"), log));
        Assert.Equal(0, refused);
        Assert.Contains("answered 401", log.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, collector.Count);

        CrashServerAddress address = new CrashServerAddress("127.0.0.1", server.BoundPort, Token);
        Assert.Equal(1, Exchange(server, () => CrashSender.SendPending(crashes, address, log)));
        string stem = CrashWatch.CrashStem(crashes, "Tool", 41);
        Assert.True(FileExists(stem + CrashSender.SentSuffix));
        Assert.Equal(0, Exchange(server, () => CrashSender.SendPending(crashes, address, log)));
        Assert.Equal(1, collector.Count);

        using JsonDocument list = JsonDocument.Parse(collector.Handle(new HttpRequest("GET", "/api/crashes")).BodyText);
        JsonElement sent = list.RootElement[0];
        Assert.Equal("System.InvalidOperationException: sent", sent.GetProperty("exception").GetString());
        Assert.True(sent.GetProperty("dump").GetBoolean());
        string id = sent.GetProperty("id").GetString()!;
        Assert.StartsWith("Tool crashed: SIGABRT (exit 134)",
            collector.Handle(new HttpRequest("GET", $"/crash/{id}")).BodyText, StringComparison.Ordinal);

        byte[] packed = [.. collector.Handle(new HttpRequest("GET", $"/crash/{id}/dump")).Body];
        using GZipStream zip = new GZipStream(new MemoryStream(packed), CompressionMode.Decompress);
        MemoryStream unpacked = new MemoryStream();
        zip.CopyTo(unpacked);
        Assert.Equal(dump, unpacked.ToArray());

        server.Stop();
        _ = RemoveDirectoryRecursive(root);
    }

    /// Runs <paramref name="send"/> on a thread of its own while this one pumps the server, which
    /// is single threaded, and returns what it returned.
    private static int Exchange(HttpServer server, Func<int> send)
    {
        int result = -1;
        bool done = false;
        Thread sender = new Thread(() =>
        {
            result = send();
            Volatile.Write(ref done, true);
        });
        sender.Start();
        DateTime limit = DateTime.UtcNow.AddMinutes(2);
        while (!Volatile.Read(ref done) && (DateTime.UtcNow < limit))
        {
            if (server.Pump() == 0)
            {
                Thread.Sleep(1);
            }
        }

        sender.Join();
        return result;
    }

    /// Metadata as the watcher writes it.
    private static string Metadata(string program, string host, string signature, int processId = 77)
    {
        using MemoryStream json = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(json))
        {
            writer.WriteStartObject();
            writer.WriteNumber("format", CrashWatch.MetadataFormat);
            writer.WriteString("program", program);
            writer.WriteString("host", host);
            writer.WriteString("system", "Test OS");
            writer.WriteString("runtime", ".NET");
            writer.WriteString("time", "2026-12-30T04:49:12Z");
            writer.WriteNumber("processId", processId);
            writer.WriteNumber("exitCode", 1);
            writer.WriteString("exit", "unhandled .NET exception (0xE0434352)");
            writer.WriteString("exception", "System.InvalidOperationException: the deck is empty");
            writer.WriteString("signature", signature);
            writer.WriteString("dump", "Tool-77.dmp");
            writer.WriteNumber("dumpBytes", 4);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(json.ToArray());
    }

    private static HttpRequest Post(string metadata, string report)
    {
        HttpRequest request = new HttpRequest("POST", "/api/crashes");
        request.AddHeader("Authorization", "Bearer " + Token);
        using MemoryStream json = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(json))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("metadata");
            writer.WriteRawValue(metadata);
            writer.WriteString("report", report);
            writer.WriteEndObject();
        }

        request.Body.AddRange(json.ToArray());
        return request;
    }

    private static HttpRequest Part(string id, int part, int parts, byte[] bytes)
    {
        HttpRequest request = new HttpRequest("PUT", $"/api/crashes/{id}/dump?part={part}&parts={parts}");
        request.AddHeader("Authorization", "Bearer " + Token);
        request.Body.AddRange(bytes);
        return request;
    }

    private static string IdIn(HttpResponse response)
    {
        using JsonDocument document = JsonDocument.Parse(response.BodyText);
        return document.RootElement.GetProperty("id").GetString()!;
    }
}
