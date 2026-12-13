using System.Collections.Generic;
using Diligent.Editor.Mcp;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Runtime;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// The greeter's Tooling part: one tool of its own, and one whose name the engine holds.
internal sealed class GreeterPart : PluginPart
{
    private readonly string m_manifest;

    public GreeterPart(string manifest) => m_manifest = manifest;

    public static bool TakenRefused { get; set; }

    public override string PluginId => "greeter";

    public override PluginPartKind Kind => PluginPartKind.Tooling;

    public override string ManifestXml => m_manifest;

    public override void Load(PluginContext context)
    {
        McpPluginServices? services = context.Find<McpPluginServices>();
        Assert.NotNull(services);
        Assert.True(services!.AddTools(tools =>
        {
            ProjectSession session = tools.Session;
            Assert.True(tools.RegisterTool("greeter_hello", "Greets the open project",
                new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
                (JsonValue arguments, JsonValue outResult, out string outError) =>
                {
                    outError = string.Empty;
                    outResult.Set("hello", JsonValue.MakeString(
                        (session.Project != null) ? session.Project.Name : string.Empty));
                    return ToolOutcome.Answered;
                }));
            TakenRefused = !tools.RegisterTool("project_info", "an impostor",
                new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
                (JsonValue arguments, JsonValue outResult, out string outError) =>
                {
                    outError = string.Empty;
                    return ToolOutcome.Answered;
                });
        }));
    }
}

/// A plugin's Tooling part adds MCP tools, which every server the host serves offers: the stdio
/// host's, there before the project opened, and a server started after the plugin loaded (the
/// editor starts its own once the project is open). They leave every server with their plugin,
/// and none may take a name a server already holds.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class PluginMcpToolsTests
{
    [Fact]
    public void APluginsToolIsServedByEveryServerAndLeavesWithIt()
    {
        string dir = Scratch("mcp_plugin_tooling");
        string plain = Scratch("mcp_plugin_tooling_plain");
        try
        {
            McpPluginServices pluginTools = new McpPluginServices();
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            List<PluginPart> parts = [new GreeterPart(GreeterManifest())];
            owner.PluginParts = parts;
            owner.PluginTools = pluginTools;
            ProjectOpenTools.Register(server, session, owner);
            ProjectInfoTool.Register(server, session);
            PluginTools.Register(server, session);
            pluginTools.AttachServer(server, session);
            int engineTools = server.ToolCount;

            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Greeted"));
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", plain), "name", "Plain"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            _ = CallOk(server, "plugin_enable", With(Obj(), "id", "greeter"));
            GreeterPart.TakenRefused = false;

            // Opened again: its plugins load with it.
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            // The stdio host's server, there before the plugin loaded, serves its tool.
            Assert.Equal(engineTools + 1, server.ToolCount);
            Assert.True(GreeterPart.TakenRefused,
                "the engine's project_info keeps its name");
            {
                JsonValue hello = CallOk(server, "greeter_hello", Obj());
                Assert.Equal("Greeted", hello.Get("hello")!.AsString());
                JsonValue info = CallOk(server, "project_info", Obj());
                Assert.NotNull(info.Get("settings"));
            }

            // Opened again while its plugin is loaded, from a tool call as an agent's reload is:
            // the old tool leaves and the new one takes its name, though the table's changes wait
            // for the call.
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            Assert.Equal(engineTools + 1, server.ToolCount);
            _ = CallOk(server, "greeter_hello", Obj());

            // A server started after the plugin loaded serves it too, and leaves it as it stops.
            {
                McpServer later = new McpServer();
                later.RegisterTool("project_info", "the server's own",
                    new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
                    (JsonValue arguments, JsonValue outResult, out string outError) =>
                    {
                        outError = string.Empty;
                        return ToolOutcome.Answered;
                    });
                pluginTools.AttachServer(later, session);
                Assert.True(later.HasTool("greeter_hello"));
                List<string> served = [];
                pluginTools.ToolsServedBy(later, served);
                Assert.Single(served);
                pluginTools.DetachServer(later);
                Assert.False(later.HasTool("greeter_hello"));
            }

            // A project that does not enable it: the tool leaves the server with its plugin.
            _ = CallOk(server, "project_open", With(Obj(), "directory", plain));
            Assert.False(server.HasTool("greeter_hello"));
            Assert.Equal(engineTools, server.ToolCount);

            owner.Close(session);
            pluginTools.DetachServer(server);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(plain);
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    private static string GreeterManifest()
    {
        PluginManifest manifest = new PluginManifest
        {
            Id = "greeter",
            Version = "1.0",
            EngineVersion = EngineVersion.Version,
        };

        manifest.Parts.Add(new PluginManifestPart { Kind = "Tooling" });
        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
        Assert.True(manifest.Write().TryGetValue(out string? xml));
        return xml!;
    }
}
