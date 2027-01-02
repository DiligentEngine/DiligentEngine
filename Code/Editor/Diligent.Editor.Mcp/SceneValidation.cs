namespace Diligent.Editor.Mcp;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Project;
using Diligent.Engine.Composition;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

/// What validating a scene stream found: whether it parsed, the reason when not, the warnings the
/// reader raised on the way (a genuinely unknown component type, a duplicate entity id), and the
/// shape of what loaded.
public sealed class SceneParseReport
{
    public bool Valid;

    /// Empty when valid.
    public string Error = string.Empty;

    public string SceneName = string.Empty;

    public int EntityCount;

    public int RootCount;

    public List<string> Warnings { get; } = [];

    /// The prefab each prefab instance names, one per instance in stream order. Its entities are not
    /// in EntityCount: they spawn from the prefab at load.
    public List<Guid> PrefabIds { get; } = [];

    /// Each behaviour class the scene names: where (an entity's behaviour, the Level), the class's
    /// name, and the kind its slot takes.
    public List<BehaviorClassCheck.Named> BehaviorClasses { get; } = [];

    /// A class the game does not register is a warning, as is one of another kind than its slot
    /// takes: such a behaviour would not run. `classes` empty (no game code loaded in this host)
    /// says the classes went unchecked, once, rather than calling each one missing.
    public void CheckBehaviorClasses(BehaviorClassCatalog classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        if (BehaviorClasses.Count == 0)
        {
            return;
        }

        if (classes.Registry.Count == 0)
        {
            Warnings.Add("behaviour classes were not checked: no game code is loaded in this host");
            return;
        }

        foreach (BehaviorClassCheck.Named named in BehaviorClasses)
        {
            string? problem = BehaviorClassCheck.ProblemOf(classes, named.ClassName, named.Kind);
            if (problem != null)
            {
                Warnings.Add($"{named.Where}: {problem}");
            }
        }
    }

    /// {valid, error?, warnings[], sceneName?, entityCount?, rootCount?, prefabInstances?,
    /// componentValidation}.
    public JsonValue ToJson()
    {
        JsonValue json = JsonValue.MakeObject();
        json.Set("valid", JsonValue.MakeBool(Valid));
        if (!Valid)
        {
            json.Set("error", JsonValue.MakeString(Error));
        }

        JsonValue warnings = JsonValue.MakeArray();
        foreach (string warning in Warnings)
        {
            warnings.Add(JsonValue.MakeString(warning));
        }

        json.Set("warnings", warnings);
        if (Valid)
        {
            json.Set("sceneName", JsonValue.MakeString(SceneName));
            json.Set("entityCount", JsonValue.MakeNumber(EntityCount));
            json.Set("rootCount", JsonValue.MakeNumber(RootCount));
            json.Set("prefabInstances", JsonValue.MakeNumber(PrefabIds.Count));
        }

        // The honesty marker: component payloads validate through the FULL engine manager set, so
        // the warnings list every genuinely unknown component type.
        json.Set("componentValidation", JsonValue.MakeString("full"));
        return json;
    }
}

/// Listens to the global log for the span of a scene parse and keeps the warnings and errors: the
/// reader WARNS and skips an unknown component record rather than failing, which is exactly what an
/// agent validating a scene needs to hear.
///
/// Installed as a composite of whatever logger was global plus this one, and the previous logger
/// goes back afterwards; nothing else logs differently meanwhile.
public sealed class SceneLogCapture : ILogger, IDisposable
{
    private ILogger? m_previous;
    private CompositeLogger? m_composite;

    public List<string> Lines { get; } = [];

    public LogLevel MinimumLogLevel { get; set; } = LogLevel.Warning;

    public string Name => "SceneLogCapture";

    public bool IsEnabled(LogLevel logLevel) =>
        (logLevel >= MinimumLogLevel) && (logLevel < LogLevel.None);

    public void Write(LogLevel logLevel, ReadOnlySpan<char> message)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        Lines.Add(new string(message));
    }

    /// Starts listening. Balanced by Stop, which puts the previous logger back.
    ///
    /// THE OWNERSHIP FLAG IS GONE: the Beef's Detach handed back whether it owned the logger, so a
    /// caller could put it back the same way; here the composite holds it and the collector owns
    /// both.
    public void Start()
    {
        m_previous = GlobalLogger.Detach();
        m_composite = new CompositeLogger(LogLevel.Trace, "SceneLogCapture");
        if (m_previous != null)
        {
            m_composite.Add(m_previous);
        }

        m_composite.Add(this);
        GlobalLogger.Init(m_composite);
    }

    /// Stop, so a capture that goes out of scope mid-parse still puts the logger back; CA1001 is
    /// right that a type holding the composite says so.
    public void Dispose() => Stop();

    public void Stop()
    {
        if (m_composite == null)
        {
            return;
        }

        // Detached, not shut down: the previous logger is in the composite and goes back whole.
        _ = GlobalLogger.Detach();
        m_composite = null;
        if (m_previous != null)
        {
            GlobalLogger.Init(m_previous);
        }

        m_previous = null;
    }
}

/// Parses scene XML into a scratch scene carrying the FULL engine manager set, so component payloads
/// validate through their real managers exactly as the editor and the cooked scene reader would
/// parse them. Only a genuinely unknown component type is skipped, as a warning the capture keeps.
public static class SceneValidation
{
    /// Fills `outReport` from `xml`. The transcode is the same pass the export runs. With
    /// `wantSourceText`, a valid scene also comes back as the source text the editor would save for
    /// it (a scene with its settings, a prefab without): what a write stores.
    public static void Parse(string xml, SceneParseReport outReport, out string sourceText,
        bool wantSourceText = false, bool includeSettings = true)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(outReport);
        sourceText = string.Empty;
        SceneLogCapture capture = new SceneLogCapture();
        capture.Start();

        MemoryStream stream = new MemoryStream();
        _ = stream.Write(Encoding.UTF8.GetBytes(xml));
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene scratch = new Scene("validate");
        EngineSceneComposition.AddAllSceneManagers(scratch);
        List<byte> bytes = [];
        Result transcoded = SceneTranscode.ToBinary(stream, scratch, bytes, true);
        capture.Stop();

        foreach (string line in capture.Lines)
        {
            // The transcode's binary half cannot carry a record of a type this host has no code for,
            // so it says it drops them; the source a write stores keeps them as they are. The report
            // says both, so an agent is not told its data went.
            if (line.Contains("unresolved component record(s) captured in the other encoding",
                StringComparison.Ordinal))
            {
                outReport.Warnings.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{scratch.UnresolvedComponents.Length} component record(s) of types this host has no code for: a write keeps them in the source as they are, but a cook by this host leaves them out of the cooked scene (the project's own editor has their code)"));
                continue;
            }

            if (line.Contains("unresolved settings record(s) captured in the other encoding",
                StringComparison.Ordinal))
            {
                outReport.Warnings.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{scratch.UnresolvedSettingsRecords.Length} settings record(s) of systems this host has no code for: a write keeps them in the source as they are, but a cook by this host leaves them out of the cooked scene (the project's own editor has their code)"));
                continue;
            }

            outReport.Warnings.Add(line);
        }

        if (transcoded.IsError)
        {
            outReport.Valid = false;
            outReport.Error = string.Create(CultureInfo.InvariantCulture,
                $"the scene stream did not parse ({transcoded.Error}) - fix the XML and validate again");
            return;
        }

        if (wantSourceText)
        {
            // A prefab instance written without its root's id gets one, stored with it: the root
            // and its members take ids from it at every load, so what names them holds.
            scratch.ForEachPendingPrefabInstance(pending =>
            {
                if ((pending.RootLiveId == Guid.Empty) && (pending.OwnerRootEntityId == Guid.Empty))
                {
                    pending.RootLiveId = scratch.NewEntityId();
                }
            });

            Result<string> text = SceneStorage.SourceText(scratch, includeSettings);
            if (!text.TryGetValue(out string? stored))
            {
                outReport.Valid = false;
                outReport.Error = string.Create(CultureInfo.InvariantCulture,
                    $"the scene parsed but did not serialize ({text.Error})");
                return;
            }

            sourceText = stored;
        }

        outReport.Valid = true;
        outReport.SceneName = scratch.Name;
        outReport.EntityCount = (int)scratch.EntityCount;

        BehaviorClassCheck.Collect(scratch, outReport.BehaviorClasses);

        // The instances park unresolved: the parse has no database to spawn them from.
        scratch.ForEachPendingPrefabInstance(pending => outReport.PrefabIds.Add(pending.PrefabId));
        EntityHandle root = scratch.FirstRoot;
        while (root.IsAssigned)
        {
            outReport.RootCount++;
            root = scratch.GetNextSibling(root);
        }
    }
}

/// The curated, distribution facing documents as read only resources. Internal design, spec and
/// process documents never feed an agent through here: the MCP is a product surface.
public static class ShippingDocResources
{
    /// Every *.md in the docs directory as a read only docs://&lt;FileName&gt; resource. Readers re-read
    /// the file per request, so an edit is live without restarting the host.
    public static void Register(McpServer server, string docsDir)
    {
        ArgumentNullException.ThrowIfNull(server);
        List<string> names = [];
        _ = FileSystem.ListDirectory(docsDir, (name, isDirectory) =>
        {
            string entry = new string(name);
            if (!isDirectory && entry.EndsWith(".md", StringComparison.Ordinal))
            {
                names.Add(entry);
            }
        });
        names.Sort(StringComparer.Ordinal);
        foreach (string name in names)
        {
            string path = Path.Join(docsDir, name);
            server.RegisterResource($"docs://{name}", name, "text/markdown",
                $"engine documentation: {name} (curated, distribution-facing)",
                (out string outText, out string outError) =>
                {
                    outText = string.Empty;
                    outError = string.Empty;
                    List<byte> bytes = [];
                    if (FileSystem.ReadFile(path, bytes).IsError)
                    {
                        outError = string.Create(CultureInfo.InvariantCulture,
                            $"could not read '{path}'");
                        return false;
                    }

                    outText = Encoding.UTF8.GetString(bytes.ToArray());
                    return true;
                });
        }
    }
}
