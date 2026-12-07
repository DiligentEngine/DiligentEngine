using System;
using Diligent.Json;

namespace Diligent.Mcp;

/// The ops hygiene tool every host registers.
public static class McpHostInfo
{
    /// Registers host_info.
    ///
    /// It answers the two questions that otherwise cost a whole session: WHICH PROCESS is this, so
    /// a hung host can be killed by pid, and WHICH BUILD is it, so a stale binary after a rebuild
    /// is obvious rather than mysterious.
    ///
    /// The Beef held the build stamp and the reporter in a State class the tool owned, because a
    /// Beef closure cannot delete what it captured. The handler here simply closes over both.
    public static void Register(McpServer server, string buildStamp,
        StateReporter? hostState = null)
    {
        ArgumentNullException.ThrowIfNull(server);

        const string Description =
            "The host process's identity: pid (kill a hung host by pid), buildStamp (detect a "
            + "stale binary after a rebuild), server and protocol versions, and host state (for "
            + "example the open project). Read this first in a new session.";

        server.RegisterTool("host_info", Description, new SchemaBuilder().Build(),
            ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                outResult.Set("pid", JsonValue.MakeNumber(Environment.ProcessId));
                outResult.Set("buildStamp", JsonValue.MakeString(buildStamp));
                outResult.Set("serverName", JsonValue.MakeString(server.ServerName));
                outResult.Set("serverVersion", JsonValue.MakeString(server.ServerVersion));
                outResult.Set("protocolVersion",
                    JsonValue.MakeString(McpServer.ProtocolVersion));

                if (hostState != null)
                {
                    JsonValue hostSection = JsonValue.MakeObject();
                    hostState(hostSection);
                    outResult.Set("host", hostSection);
                }

                return ToolOutcome.Answered;
            });
    }

    /// What the host reports about itself, appended to outState. Null when it has nothing to add.
    public delegate void StateReporter(JsonValue outState);
}
