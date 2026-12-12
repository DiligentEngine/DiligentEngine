using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Http;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Xunit;
using EngineVersion = Diligent.Engine.Project.EngineVersion;

namespace Diligent.Editor.App.Tests;

/// The MCP host over REAL loopback against a scratch project: the token file, host_info's editor
/// state, project_info on the live project, the surface (the shared engine tools plus host_info
/// and nothing of the stdio host's), the bearer refusal, and the finished call report.
public class EditorMcpHostTests
{
    [Fact]
    public void ServesTheEngineSurfaceOverTheLiveProjectAndReportsItsFinishedCalls()
    {
        _ = FileSystem.RemoveDirectoryRecursive("mcp_host_project");
        _ = FileSystem.RemoveDirectoryRecursive("mcp_host_userdata");
        try
        {
            Assert.True(EditorProject.Create("mcp_host_project", "Hosted").IsOk);
            EditorProject? project = EditorProject.Open("mcp_host_project");
            Assert.NotNull(project);

            EditorLogBuffer logBuffer = new EditorLogBuffer();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();

            ProjectSession session = new ProjectSession { Project = project };
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);
            EditorContext context = new EditorContext();

            // A domain's contribution (registered at boot) reaches the served surface.
            context.RegisterMcpToolContribution(server =>
                server.RegisterTool("contributed_tool", "from a domain",
                    new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
                    (JsonValue arguments, JsonValue outResult, out string outError) =>
                    {
                        outError = string.Empty;
                        return ToolOutcome.Answered;
                    }));

            using EditorMcpHost host = new EditorMcpHost(context, session, logBuffer, builders,
                importers, new EngineToolPaths(), operations, "test-stamp");

            List<string> finished = [];
            host.OnCall = report => finished.Add(string.Create(CultureInfo.InvariantCulture,
                $"{report.Tool}:{(report.IsError ? "err" : "ok")}"));
            Assert.False(host.IsRunning);

            // The host wires a tool's write over a source asset to the open pages editing it,
            // the way any change made outside a page reaches them.
            Guid edited = Guid.NewGuid();
            WatchingPage page = new WatchingPage(edited);
            _ = context.AdoptPage(page);
            Assert.NotNull(session.OnAssetWritten);
            session.OnAssetWritten(edited);
            Assert.Equal(1, page.Told);
            session.OnAssetWritten(Guid.NewGuid());
            Assert.Equal(1, page.Told);
            context.ClosePage(page);

            EditorMcpHostConfig config = new EditorMcpHostConfig
            {
                Port = 0,
                Token = "sekrit",
                TokenFileDirectory = "mcp_host_userdata",
            };

            Assert.True(host.Start(config));
            Assert.True(host.IsRunning);

            ushort port = host.BoundPort;
            Assert.NotEqual(0, port);

            List<byte> token = [];
            Assert.True(FileSystem.ReadFile("mcp_host_userdata/mcp-token", token).IsOk);
            Assert.Equal("sekrit", Encoding.UTF8.GetString([.. token]));

            JsonValue? info = null;
            JsonValue? projectInfo = null;
            JsonValue? tools = null;
            bool wrongTokenRefused = false;
            bool done = false;

            Thread client = new Thread(() =>
            {
                info = Call(port, "sekrit",
                    "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"host_info\",\"arguments\":{}}}");
                projectInfo = Call(port, "sekrit",
                    "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"project_info\",\"arguments\":{}}}");
                tools = Call(port, "sekrit", "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/list\"}");

                HttpRequest refused = Post("wrong", "{}");
                if (HttpClient.Fetch("127.0.0.1", port, refused, out HttpResponse? response,
                    out _) && (response != null))
                {
                    wrongTokenRefused = response.Status == 401;
                }

                done = true;
            });

            client.Start();
            for (int i = 0; (i < 5000) && !Volatile.Read(ref done); i++)
            {
                host.Pump();
                Thread.Sleep(1);
            }

            client.Join();

            // host_info: this host's identity and the live project.
            Assert.NotNull(info);
            JsonValue infoPayload = Payload(info);
            Assert.Equal("engine-editor-mcp", infoPayload.Get("serverName")!.AsString());

            // The version with its label.
            Assert.Equal(EngineVersion.Display, infoPayload.Get("serverVersion")!.AsString());
            Assert.Equal("test-stamp", infoPayload.Get("buildStamp")!.AsString());
            Assert.Equal("editor", infoPayload.Get("host")!.Get("kind")!.AsString());
            Assert.True(infoPayload.Get("host")!.Get("projectOpen")!.AsBool());

            // With a project and no screen said, the editor's.
            Assert.Equal("editor", infoPayload.Get("host")!.Get("screen")!.AsString());
            Assert.Equal("Hosted", infoPayload.Get("host")!.Get("projectName")!.AsString());

            // project_info answers for the SAME project object the editor holds.
            Assert.NotNull(projectInfo);
            Assert.Equal("Hosted", Payload(projectInfo).Get("name")!.AsString());

            // The surface: the shared engine tools, host_info, and the domain's contribution;
            // never the stdio host's project_open.
            Assert.NotNull(tools);
            JsonValue listed = tools.Get("result")!.Get("tools")!;
            Assert.Equal(EngineTools.EngineToolCount + 2, listed.Count);

            bool hasHostInfo = false;
            bool hasProjectOpen = false;
            bool hasContributed = false;
            for (int i = 0; i < listed.Count; i++)
            {
                string name = listed.At(i)!.Get("name")!.AsString();
                hasHostInfo |= name == "host_info";
                hasProjectOpen |= name == "project_open";
                hasContributed |= name == "contributed_tool";
            }

            Assert.True(hasHostInfo);
            Assert.True(hasContributed);
            Assert.False(hasProjectOpen);
            Assert.True(wrongTokenRefused);

            // Every finished call was reported, in order.
            Assert.Equal(2, finished.Count);
            Assert.Equal("host_info:ok", finished[0]);
            Assert.Equal("project_info:ok", finished[1]);

            host.Stop();
            Assert.False(host.IsRunning);
            project.Dispose();
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive("mcp_host_project");
            _ = FileSystem.RemoveDirectoryRecursive("mcp_host_userdata");
        }
    }

    [Fact]
    public void AnEmptyTokenNeverServes()
    {
        _ = FileSystem.RemoveDirectoryRecursive("mcp_host_project2");
        try
        {
            Assert.True(EditorProject.Create("mcp_host_project2", "Hosted").IsOk);
            EditorProject? project = EditorProject.Open("mcp_host_project2");
            Assert.NotNull(project);

            ProjectSession session = new ProjectSession { Project = project };
            BuilderRegistry builders = new BuilderRegistry();
            using EditorMcpHost host = new EditorMcpHost(new EditorContext(), session,
                new EditorLogBuffer(), builders, new ImporterRegistry(), new EngineToolPaths(),
                new InlineProjectOperations(session, builders, string.Empty, string.Empty),
                "test-stamp");

            // No token.
            Assert.False(host.Start(new EditorMcpHostConfig()));
            Assert.False(host.IsRunning);
            project.Dispose();
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive("mcp_host_project2");
        }
    }

    private static HttpRequest Post(string token, string body)
    {
        HttpRequest request = new HttpRequest("POST", "/mcp");
        if (token.Length != 0)
        {
            request.AddHeader("Authorization",
                string.Create(CultureInfo.InvariantCulture, $"Bearer {token}"));
        }

        request.AddHeader("Content-Type", "application/json");
        request.SetBodyText(body);
        return request;
    }

    /// One JSON-RPC call from the client thread: the parsed response, or null on a transport
    /// failure, so the assertions read as no answer.
    private static JsonValue? Call(ushort port, string token, string body)
    {
        HttpRequest request = Post(token, body);
        if (HttpClient.Fetch("127.0.0.1", port, request, out HttpResponse? response, out _)
            && (response != null) && (response.Status == 200))
        {
            return JsonValue.Parse(response.BodyText);
        }

        return null;
    }

    /// A finished tool's JSON payload out of the tools/call envelope.
    private static JsonValue Payload(JsonValue response) =>
        JsonValue.Parse(
            response.Get("result")!.Get("content")!.At(0)!.Get("text")!.AsString());

    /// A page that counts how often its asset changed under it.
    private sealed class WatchingPage : EditorPage
    {
        internal WatchingPage(Guid asset) => InstanceId = asset;

        internal int Told { get; private set; }

        public override string Title => "watching";

        public override Result Save() => Result.Ok;

        public override void OnAssetExternallyModified() => Told++;
    }
}
