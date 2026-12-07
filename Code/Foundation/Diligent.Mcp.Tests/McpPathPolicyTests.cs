using Diligent.Core.IO;
using Diligent.Json;
using Xunit;

namespace Diligent.Mcp.Tests;

/// McpPathPolicy: every path argument was taken as given, so an agent could be led to write a
/// screenshot over any file, or import one from anywhere. The policy allows the project and the
/// folders the host names, nothing else.
public class McpPathPolicyTests
{
    [Fact]
    public void ThePolicyAllowsTheProjectAndTheNamedFoldersNothingElse()
    {
        McpPathPolicy policy = new McpPathPolicy();

        // Nothing allowed yet.
        Assert.False(policy.Check("/home/someone/project/a.png", out _, out _));
        policy.SetProject("/home/someone/project");
        policy.AddFolder("/home/someone/Downloads");
        Assert.True(policy.Check("/home/someone/project/Sources/a.png", out string resolved,
            out string refusal), refusal);
        Assert.Equal("/home/someone/project/Sources/a.png", resolved);
        Assert.True(policy.Check("/home/someone/Downloads/rock.glb", out resolved, out refusal),
            refusal);
        Assert.False(policy.Check("/home/someone/project/../.ssh/id_rsa", out resolved,
            out refusal));
        Assert.Empty(resolved);
        Assert.False(policy.Check("/home/someone/project2/a.png", out _, out _));
        Assert.False(policy.Check("", out _, out _));
        Assert.False(policy.Check("/etc/passwd", out _, out refusal));
        Assert.Contains("--allow-path", refusal, System.StringComparison.Ordinal);
        Assert.Contains("/home/someone/project", refusal, System.StringComparison.Ordinal);
        Assert.Contains("/home/someone/Downloads", refusal, System.StringComparison.Ordinal);

        // An optional argument: absent or empty keeps the tool's default; given, it is checked.
        JsonValue arguments = JsonValue.MakeObject();
        Assert.True(policy.CheckArgument(arguments, "path", out resolved, out _));
        Assert.Empty(resolved);
        arguments.Set("path", JsonValue.MakeString(""));
        Assert.True(policy.CheckArgument(arguments, "path", out resolved, out _));
        Assert.Empty(resolved);
        arguments.Set("path", JsonValue.MakeString("/etc/x.png"));
        Assert.False(policy.CheckArgument(arguments, "path", out _, out _));
        arguments.Set("path", JsonValue.MakeString("/home/someone/Downloads/x.png"));
        Assert.True(policy.CheckArgument(arguments, "path", out resolved, out _));
        Assert.Equal("/home/someone/Downloads/x.png", resolved);

        // No project: only the folders.
        policy.SetProject("");
        Assert.False(policy.Check("/home/someone/project/a.png", out _, out _));
    }

    /// A project's folders outside it that the user approved belong to that project: opening
    /// another takes them away.
    [Fact]
    public void AProjectsApprovedFoldersAreAllowedWhileThatProjectIsOpen()
    {
        McpPathPolicy policy = new McpPathPolicy();
        policy.SetProject("/home/someone/game/Project", ["/home/someone/game/Game"]);
        Assert.True(policy.Check("/home/someone/game/Game/generated/Hud.xml", out _,
            out string refusal), refusal);
        Assert.False(policy.Check("/home/someone/game/Tools/x.py", out _, out refusal));
        Assert.Contains("/home/someone/game/Game", refusal, System.StringComparison.Ordinal);
        policy.SetProject("/home/someone/other");
        Assert.False(policy.Check("/home/someone/game/Game/generated/Hud.xml", out _, out _));
    }

    /// A relative path is taken against the working directory, as the file it names would be.
    [Fact]
    public void ARelativePathIsTakenAgainstTheWorkingDirectory()
    {
        McpPathPolicy policy = new McpPathPolicy();
        string cwd = FileSystem.CurrentDirectory;
        policy.AddFolder(cwd);

        // Listed once.
        policy.AddFolder(cwd);
        Assert.Equal(1, policy.FolderCount);
        Assert.True(policy.Check("shots/a.png", out string resolved, out string refusal),
            refusal);
        Assert.Equal(Path.NormalizeLexically(Path.Join(cwd, "shots/a.png")), resolved);
        Assert.False(policy.Check("../outside.png", out _, out _));
    }

    /// A tool that takes a path outside the project says so with openWorldHint, its class kept.
    [Fact]
    public void OpenWorldKeepsTheClassAndSaysItReachesOut()
    {
        McpServer server = new McpServer();
        server.RegisterTool("import", "reads a file from outside", new SchemaBuilder().Build(),
            ToolAnnotations.Creates.OpenWorld,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                return ToolOutcome.Answered;
            });

        Assert.Equal(LineState.Answered, server.HandleLine(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}", out string line));
        JsonValue response = JsonValue.Parse(line);
        JsonValue? hints = response.Get("result")?.Get("tools")?.At(0)?.Get("annotations");
        Assert.NotNull(hints);
        Assert.True(hints.Get("openWorldHint")?.AsBool());
        Assert.False(hints.Get("readOnlyHint")?.AsBool());
        Assert.False(hints.Get("destructiveHint")?.AsBool());
        Assert.False(hints.Get("idempotentHint")?.AsBool());
        Assert.NotNull(server.Paths);
    }
}
