using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Mcp;

/// The diagnostics tools: log_read / log_write / known_issues. The host adds ONE EditorLogBuffer to
/// the global logger first thing in main, so every line the engine logs (cook warnings, scene load
/// errors, subsystem output) is captured with a sequence; log_read polls it incrementally, log_write
/// drops an agent marker INTO the same stream to correlate the agent's actions with the engine's
/// output, and known_issues returns the curated register so an agent checks whether a symptom is
/// known before re-diagnosing it.
public static class LogTools
{
    private static readonly string[] Levels = ["trace", "debug", "info", "warning", "error"];

    public static LogLevel ParseLevel(string name, LogLevel fallback)
    {
        return name switch
        {
            "trace" => LogLevel.Trace,
            "debug" => LogLevel.Debug,
            "info" => LogLevel.Information,
            "warning" => LogLevel.Warning,
            "error" => LogLevel.Error,
            _ => fallback,
        };
    }

    public static string LevelName(LogLevel level)
    {
        return level switch
        {
            LogLevel.Trace => "trace",
            LogLevel.Debug => "debug",
            LogLevel.Information => "info",
            LogLevel.Warning => "warning",
            LogLevel.Error => "error",
            LogLevel.Critical => "critical",
            _ => "none",
        };
    }

    /// `session` gives log_read the project whose files and assets a line's references name (null:
    /// only those the log calls attached).
    public static void Register(McpServer server, EditorLogBuffer buffer, string knownIssuesPath,
        ProjectSession? session = null)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(buffer);

        SchemaBuilder readSchema = new SchemaBuilder();
        _ = readSchema.Number("sinceSequence",
            "only entries with sequence > this (default 0 = everything buffered)");
        _ = readSchema.Integer("limit", "maximum entries to return, newest kept (default 200)");
        _ = readSchema.Enum("minLevel", Levels,
            "only entries at or above this level (default trace = all)");
        _ = readSchema.Str("category",
            "only entries with exactly this category (e.g. Cook, Scene)");
        server.RegisterTool("log_read",
            "Read the host's captured engine log (cook warnings, scene-load errors, subsystem output, agent markers). Poll incrementally: pass the lastSequence from the previous call as sinceSequence to get only what is new. Returns the newest `limit` matching entries; `dropped` > 0 means the ring overflowed and old entries were lost. An entry that names a file of the project (with its line and column), an asset, or another place has `references`: each a kind (source: file on disk, line, column; asset: guid), its fields, and the part of the message it stands for (start and length in characters; length 0: the whole line).",
            readSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                return ToolOutcomes.From(Read(buffer, session, arguments, outResult));
            });

        SchemaBuilder writeSchema = new SchemaBuilder();
        _ = writeSchema.Str("message", "the marker text", true);
        _ = writeSchema.Enum("level", Levels, "log level (default info)");
        server.RegisterTool("log_write",
            "Write a marker line into the host's engine log (category 'Agent'). Use it to correlate your actions with engine output: drop a marker before a risky operation, then log_read from the returned sequence to see exactly what the engine said afterwards.",
            writeSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Write(buffer, arguments, outResult, out outError)));

        server.RegisterTool("known_issues",
            "The engine's curated known-issues register (read-only): user-visible limitations with impact and workaround. Check it when you hit an error or odd behavior BEFORE re-diagnosing: if the symptom matches a recorded issue, report the match and apply its workaround instead of proposing a fix for something already known or deliberately deferred.",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(KnownIssues(knownIssuesPath, outResult, out outError)));
    }

    private static bool Read(EditorLogBuffer buffer, ProjectSession? session, JsonValue arguments,
        JsonValue outResult)
    {
        ulong since = (ulong)McpTools.ArgNumber(arguments, "sinceSequence", 0);
        double limitRaw = McpTools.ArgNumber(arguments, "limit", 0);
        int limit = (limitRaw > 0) ? (int)limitRaw : 200;
        LogLevel minLevel = ParseLevel(McpTools.ArgString(arguments, "minLevel"), LogLevel.Trace);
        string category = McpTools.ArgString(arguments, "category");

        List<EditorLogEntry> collected = [];
        ulong lastSequence = buffer.CollectSince(since, collected);

        List<EditorLogEntry> matching = [];
        foreach (EditorLogEntry entry in collected)
        {
            if (entry.Level < minLevel)
            {
                continue;
            }

            if ((category.Length > 0) && (entry.Category != category))
            {
                continue;
            }

            matching.Add(entry);
        }

        // The recognizers: the host's, else the project's files and assets.
        LogReferenceRecognizers? recognizers = session?.LogRecognizers;
        if ((recognizers == null) && (session?.Project != null))
        {
            EditorProject project = session.Project;
            string directory = CorePath.IsAbsolute(project.Directory)
                ? project.Directory
                : CorePath.Join(FileSystem.CurrentDirectory, project.Directory);
            LogReferenceRecognizers own = new LogReferenceRecognizers();
            _ = own.Add(LogReferenceRecognizers.SourcePath(directory));
            _ = own.Add(LogReferenceRecognizers.AssetId(
                id => project.SourceDb.GetInstance(id) != null));
            recognizers = own;
        }

        int start = (matching.Count > limit) ? (matching.Count - limit) : 0;
        JsonValue entries = JsonValue.MakeArray();
        for (int i = start; i < matching.Count; i++)
        {
            EditorLogEntry entry = matching[i];
            JsonValue json = JsonValue.MakeObject();
            json.Set("sequence", JsonValue.MakeNumber(entry.Sequence));
            json.Set("level", JsonValue.MakeString(LevelName(entry.Level)));
            json.Set("category", JsonValue.MakeString(entry.Category));
            json.Set("message", JsonValue.MakeString(entry.Message));
            List<LogReference> references = [];
            if (recognizers != null)
            {
                recognizers.Of(entry.Message,
                    System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                        (List<LogReference>)entry.References), references);
            }
            else
            {
                references.AddRange(entry.References);
            }

            if (references.Count > 0)
            {
                JsonValue list = JsonValue.MakeArray();
                foreach (LogReference reference in references)
                {
                    JsonValue item = JsonValue.MakeObject();
                    item.Set("kind", JsonValue.MakeString(reference.Kind));
                    JsonValue fields = JsonValue.MakeArray();
                    for (int f = 0; f < reference.Fields.Count; f++)
                    {
                        // A game's code file may be its source path (Code/Player.cs): given on
                        // disk.
                        string field = reference.Fields[f];
                        if ((f == 0) && (reference.Kind == LogReference.Source)
                            && (session?.Project != null) && !CorePath.IsAbsolute(field))
                        {
                            fields.Add(JsonValue.MakeString(session.Project.SourceFile(field)));
                        }
                        else
                        {
                            fields.Add(JsonValue.MakeString(field));
                        }
                    }

                    item.Set("fields", fields);
                    item.Set("start", JsonValue.MakeNumber(reference.Start));
                    item.Set("length", JsonValue.MakeNumber(reference.Length));
                    list.Add(item);
                }

                json.Set("references", list);
            }

            entries.Add(json);
        }

        outResult.Set("entries", entries);
        outResult.Set("lastSequence", JsonValue.MakeNumber(lastSequence));
        outResult.Set("dropped", JsonValue.MakeNumber(buffer.DroppedCount));
        return true;
    }

    private static bool Write(EditorLogBuffer buffer, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        string message = McpTools.ArgString(arguments, "message");
        if (message.Length == 0)
        {
            outError = "message must not be empty";
            return false;
        }

        LogLevel level = ParseLevel(McpTools.ArgString(arguments, "level"), LogLevel.Information);

        // Through the global logger, so the marker lands in every sink the host has, the stderr
        // mirror included, and not only in the buffer.
        GlobalLogger.Log(level, $"Agent: {message}");
        outResult.Set("written", JsonValue.MakeBool(true));
        outResult.Set("sequence", JsonValue.MakeNumber(buffer.LatestSequence));
        return true;
    }

    private static bool KnownIssues(string knownIssuesPath, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (knownIssuesPath.Length == 0)
        {
            outError =
                "KnownIssues.md was not found beside the host executable or in the engine checkout's Documentation/Shipping; run the MCP host from a distribution or from inside the checkout";
            return false;
        }

        List<byte> bytes = [];
        if (FileSystem.ReadFile(knownIssuesPath, bytes).IsError)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"could not read '{knownIssuesPath}'");
            return false;
        }

        outResult.Set("path", JsonValue.MakeString(knownIssuesPath));
        outResult.Set("text", JsonValue.MakeString(Encoding.UTF8.GetString(bytes.ToArray())));
        return true;
    }
}
