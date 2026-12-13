using System;
using Diligent.Core.Logging;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// The log tools as the correlation loop: a marker, the engine's lines after it, the filters, a
/// quiet high water read, and the known issues register.
///
/// A COLLECTION of its own: the global logger is one per process, so a class that installs its
/// own must not run beside another doing the same.
[Collection("GlobalLogger")]
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class LogToolsTests
{
    [Fact]
    public void MarkersIncrementalReadsFiltersAndKnownIssues()
    {
        // The host shape: ONE buffer on the global composite, for the case's scope.
        EditorLogBuffer buffer = new EditorLogBuffer();
        CompositeLogger composite = new CompositeLogger(LogLevel.Trace, "Mcp");
        composite.Add(buffer);

        // A stand in known issues register on disk.
        string issuesPath = Diligent.Core.IO.Path.Join(CurrentDirectory,
            "mcp_known_issues.md");
        string text = "# Known Issues\n- I99: the teapot renders upside down\n";
        Assert.True(WriteFile(issuesPath, System.Text.Encoding.UTF8.GetBytes(text)).IsOk);

        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(composite);
        try
        {
            McpServer server = new McpServer();
            LogTools.Register(server, buffer, issuesPath);

            // log_write drops an Agent marker and reports its sequence.
            JsonValue marker = CallOk(server, "log_write",
                With(Obj(), "message", "before-risky-op"));
            Assert.True(marker.Get("written")!.AsBool());
            double markerSeq = marker.Get("sequence")!.AsNumber();
            Assert.True(markerSeq > 0);

            // The engine speaks after the marker.
            GlobalLogger.Log(LogLevel.Warning, $"Cook: teapot failed to cook");
            GlobalLogger.Log(LogLevel.Information, $"Scene: loaded arena");

            // Everything: the marker is there, category Agent.
            JsonValue all = CallOk(server, "log_read", Obj());
            Assert.True(AnyEntryContains(all.Get("entries")!, "before-risky-op"));
            Assert.NotNull(Named(all.Get("entries")!, "category", "Agent"));
            Assert.True(all.Get("lastSequence")!.AsNumber() >= (markerSeq + 2));

            // From the marker: only what came after it.
            JsonValue after = CallOk(server, "log_read",
                With(Obj(), "sinceSequence", markerSeq));
            Assert.Equal(2, after.Get("entries")!.Count);
            Assert.True(AnyEntryContains(after.Get("entries")!, "teapot failed to cook"));
            Assert.False(AnyEntryContains(after.Get("entries")!, "before-risky-op"));

            // Filters: minLevel drops the info line; category keeps only the scene line.
            JsonValue warnings = CallOk(server, "log_read",
                With(With(Obj(), "sinceSequence", markerSeq), "minLevel", "warning"));
            Assert.True((warnings.Get("entries")!.Count == 1)
                && AnyEntryContains(warnings.Get("entries")!, "teapot failed to cook"));
            JsonValue sceneOnly = CallOk(server, "log_read",
                With(With(Obj(), "sinceSequence", markerSeq), "category", "Scene"));
            Assert.True((sceneOnly.Get("entries")!.Count == 1)
                && AnyEntryContains(sceneOnly.Get("entries")!, "loaded arena"));

            // A read from the high water is quiet.
            JsonValue quiet = CallOk(server, "log_read",
                With(Obj(), "sinceSequence", all.Get("lastSequence")!.AsNumber()));
            Assert.Equal(0, quiet.Get("entries")!.Count);
            Assert.Equal(0, quiet.Get("dropped")!.AsInt());

            // An empty marker is refused.
            Assert.Contains("empty",
                CallErr(server, "log_write", With(Obj(), "message", string.Empty)));

            // The register, verbatim, with its path.
            JsonValue issues = CallOk(server, "known_issues", Obj());
            Assert.Contains("teapot renders upside down", issues.Get("text")!.AsString());
            Assert.Equal(issuesPath, issues.Get("path")!.AsString());

            // A host with no register still has the tool, erring with guidance.
            McpServer bare = new McpServer();
            LogTools.Register(bare, buffer, string.Empty);
            string guidance = CallErr(bare, "known_issues", Obj());
            Assert.Contains("checkout", guidance);

            // It names the file the hosts look for, and both places they look.
            Assert.Contains("KnownIssues.md", guidance);
            Assert.Contains("Documentation/Shipping", guidance);
        }
        finally
        {
            _ = GlobalLogger.Detach();
            composite.Dispose();
            if (previous is not null)
            {
                GlobalLogger.Init(previous);
            }

            _ = DeleteFile(issuesPath);
        }
    }

    /// log_read gives each line's references: those its log call attached, and the project's
    /// files and assets found in its text.
    ///
    /// THE SOURCE FILE IS A C# ONE where the Beef wrote a script: the recognizer matches a path
    /// under the project's Code folder whatever its extension, and the port's game code is C#.
    [Fact]
    public void LogReadGivesEachLinesReferences()
    {
        string dir = "scratch_mcp_log_references";
        _ = RemoveDirectoryRecursive(dir);
        EditorLogBuffer buffer = new EditorLogBuffer();
        CompositeLogger composite = new CompositeLogger(LogLevel.Trace, "Mcp");
        composite.Add(buffer);
        ILogger? previous = GlobalLogger.Detach();
        try
        {
            Assert.True(EditorProject.Create(dir, "Refs").IsOk);
            using EditorProject project = EditorProject.Open(dir)!;
            Assert.NotNull(project);
            ProjectSession session = new ProjectSession
            {
                Project = project,
            };

            GlobalLogger.Init(composite);
            McpServer server = new McpServer();
            LogTools.Register(server, buffer, string.Empty, session);

            string root = Diligent.Core.IO.Path.Join(CurrentDirectory, dir);
            string file = Diligent.Core.IO.Path.Join(root, "Code/Player.cs");
            GlobalLogger.Log(LogLevel.Warning, $"Script: {file}:12:3: unknown global 'speed'");
            LogReference asset = LogReference.ForAsset(
                Guid.Parse("0e9b3a52-1c1f-4c2e-9d3b-5a7f1e2d3c4b"));
            GlobalLogger.LogAt(LogLevel.Warning, asset, $"Cook: Crate did not cook");
            GlobalLogger.Log(LogLevel.Information, $"Scene: nothing to follow");

            JsonValue read = CallOk(server, "log_read", Obj());
            JsonValue entries = read.Get("entries")!;
            Assert.Equal(3, entries.Count);
            JsonValue source = entries.At(0)!.Get("references")!;
            Assert.Equal(1, source.Count);
            Assert.Equal("source", source.At(0)!.Get("kind")!.AsString());

            // The file as the recognizer gives it, with forward slashes on every platform.
            string forward = file.Replace('\\', '/');
            Assert.Equal(forward, source.At(0)!.Get("fields")!.At(0)!.AsString());
            Assert.Equal("12", source.At(0)!.Get("fields")!.At(1)!.AsString());
            Assert.Equal("3", source.At(0)!.Get("fields")!.At(2)!.AsString());
            Assert.Equal(0.0, source.At(0)!.Get("start")!.AsNumber());
            Assert.Equal(file.Length + 5, source.At(0)!.Get("length")!.AsNumber());
            JsonValue attached = entries.At(1)!.Get("references")!;
            Assert.Equal(1, attached.Count);
            Assert.Equal("asset", attached.At(0)!.Get("kind")!.AsString());
            Assert.Equal(0.0, attached.At(0)!.Get("length")!.AsNumber());
            Assert.False(entries.At(2)!.Has("references"));

            // A source reference naming a project source path is given on disk.
            LogReference sourcePath = LogReference.ForSource("Code/Scripts/Player.cs", 4);
            GlobalLogger.LogAt(LogLevel.Error, sourcePath, $"Script: a fault");
            JsonValue again = CallOk(server, "log_read",
                With(Obj(), "sinceSequence", read.Get("lastSequence")!.AsNumber()));
            string onDisk = again.Get("entries")!.At(0)!.Get("references")!.At(0)!
                .Get("fields")!.At(0)!.AsString();
            Assert.Equal(project.SourceFile("Code/Scripts/Player.cs"), onDisk);
        }
        finally
        {
            _ = GlobalLogger.Detach();
            composite.Dispose();
            if (previous is not null)
            {
                GlobalLogger.Init(previous);
            }

            _ = RemoveDirectoryRecursive(dir);
        }
    }

    private static bool AnyEntryContains(JsonValue entries, string needle)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries.At(i)!.Get("message")!.AsString().Contains(needle,
                StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
