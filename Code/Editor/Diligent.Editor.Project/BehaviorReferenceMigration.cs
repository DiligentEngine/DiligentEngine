using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Engine.Behavior;
using Diligent.Core.IO;

namespace Diligent.Editor.Project;

/// What a migration did: the scenes and prefabs it rewrote, the class assets it named and removed,
/// and what it could not name.
public sealed class BehaviorMigrationReport
{
    public int SourcesRewritten { get; set; }

    public int ClassAssetsRemoved { get; set; }

    public bool RunBehaviorNamed { get; set; }

    /// A class asset whose class the game does not register, or names two classes: "Lamp.xasset:
    /// 'Lamp' is both Village.Lamp and Manor.Lamp". Such an asset stays, and so do the references
    /// to it.
    public List<string> Unnamed { get; } = [];

    public bool Changed => (SourcesRewritten != 0) || (ClassAssetsRemoved != 0) || RunBehaviorNamed;
}

/// Rewrites a project made when a behaviour class was an asset: each reference to a class asset
/// (an entity's behaviour, a scene's Level, the project's run behaviour) names the class by its
/// full type name instead, and the class assets go.
///
/// THE GAME'S CODE NAMES THE CLASS. A class asset recorded the name its author typed, often the
/// short one ("Turret"); the registry holds the classes the loaded game declares by their full
/// names, and the one whose name is that one, or ends in it, is the class. A short name two classes
/// share is reported and left for the author to choose, rather than guessed.
///
/// THE TEXT IS REWRITTEN IN PLACE. A scene or prefab stores each behaviour payload with its data
/// version, and versions 1 and 2 differ only in what the "class" value holds (an asset id, a type
/// name), so the payloads at version 1 are stamped 2 and the ids they name replaced: what the next
/// read of version 2 expects, with nothing else in the file touched.
public static class BehaviorReferenceMigration
{
    /// The asset type a class was before it was named by its type. The type is gone from the
    /// engine, so its envelopes are read as text (ClassNameOf), not as objects.
    public const string ClassAssetType = "Diligent.Behavior.Pipeline.BehaviorClassAsset";

    // The class a class asset's envelope named, as its text stored it.
    private static readonly Regex ClassNameEntry = new Regex(
        "<string name=\"className\">([^<]*)</string>", RegexOptions.CultureInvariant);

    // A behaviour payload's version entry at version 1 (the component's or the Level settings'),
    // its type id captured.
    private static readonly Regex VersionOne = new Regex(
        "(<u64 name=\"type\">(\\d+)</u64>\\s*<u32 name=\"version\">)1(</u32>)",
        RegexOptions.CultureInvariant);

    private static readonly Regex ClassValue = new Regex(
        "(<string name=\"class\">)([0-9a-fA-F-]{36})(</string>)", RegexOptions.CultureInvariant);

    /// Migrates `project` against the classes `registered` (the loaded game's, by full name).
    /// Nothing changes for a project with no class assets.
    public static BehaviorMigrationReport Run(EditorProject project, IReadOnlyList<string> registered)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(registered);

        BehaviorMigrationReport report = new BehaviorMigrationReport();
        List<Instance> classAssets = [];
        Collect(project.SourceDb.RootGroup, ClassAssetType, classAssets);
        if (classAssets.Count == 0)
        {
            return report;
        }

        Dictionary<Guid, string> names = [];
        foreach (Instance asset in classAssets)
        {
            string className = ClassNameOf(asset);
            string? named = Resolve(className, registered, out string problem);
            if (named != null)
            {
                names[asset.Id] = named;
            }
            else
            {
                report.Unnamed.Add($"{asset.GetPath()}: {problem}");
            }
        }

        List<Instance> sources = [];
        ExportStaging.CollectScenes(project.SourceDb.RootGroup, sources);
        foreach (Instance source in sources)
        {
            if (RewriteSource(source, names))
            {
                report.SourcesRewritten++;
            }
        }

        Guid runBehavior = project.Settings.RunBehaviorIdBeforeClassNames;
        if ((runBehavior != Guid.Empty) && (project.Settings.RunBehaviorClass.Length == 0)
            && names.TryGetValue(runBehavior, out string? runClass))
        {
            project.Settings.RunBehaviorClass = runClass;
            project.Settings.RunBehaviorIdBeforeClassNames = Guid.Empty;
            report.RunBehaviorNamed = project.SaveSettings().IsOk;
        }

        foreach (Instance asset in classAssets)
        {
            if (names.ContainsKey(asset.Id) && project.SourceDb.DeleteInstance(asset.Id).IsOk)
            {
                report.ClassAssetsRemoved++;
            }
        }

        return report;
    }

    /// The registered class `className` names: the one by that full name, or else the one whose
    /// name ends in ".className". Null, with why, when none does or more than one does.
    public static string? Resolve(string className, IReadOnlyList<string> registered,
        out string problem)
    {
        ArgumentNullException.ThrowIfNull(className);
        ArgumentNullException.ThrowIfNull(registered);
        problem = string.Empty;
        if (className.Length == 0)
        {
            problem = "it names no class";
            return null;
        }

        List<string> matches = [];
        foreach (string name in registered)
        {
            if (string.Equals(name, className, StringComparison.Ordinal))
            {
                return name;
            }

            if (name.EndsWith("." + className, StringComparison.Ordinal))
            {
                matches.Add(name);
            }
        }

        if (matches.Count == 1)
        {
            return matches[0];
        }

        problem = (matches.Count == 0)
            ? $"no class '{className}' is registered by the game's code"
            : $"'{className}' is each of {string.Join(", ", matches)}";
        return null;
    }

    /// `text` with its behaviour payloads of version 1 stamped 2, the class ids `names` holds
    /// replaced by the names and the nil id by no name; the same text when it has none.
    public static string RewriteText(string text, IReadOnlyDictionary<Guid, string> names)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(names);

        string component = TypeId.Of(BehaviorClassNames.ComponentTypeId)
            .ToString(CultureInfo.InvariantCulture);
        string settings = TypeId.Of(BehaviorClassNames.SettingsTypeId)
            .ToString(CultureInfo.InvariantCulture);
        string stamped = VersionOne.Replace(text, match =>
        {
            string type = match.Groups[2].Value;
            return ((type == component) || (type == settings))
                ? $"{match.Groups[1].Value}{BehaviorClassNames.NamedVersion}{match.Groups[3].Value}"
                : match.Value;
        });

        // The nil id named no class, which a name says by being empty (written as the scene writer
        // writes an empty string), as the reader of version 1 does: left as it was, it reads as a
        // class asset's id the migration never reached.
        return ClassValue.Replace(stamped, match =>
        {
            if (!Guid.TryParse(match.Groups[2].Value, out Guid id))
            {
                return match.Value;
            }

            if (id == Guid.Empty)
            {
                return "<string name=\"class\"/>";
            }

            return names.TryGetValue(id, out string? name)
                ? $"{match.Groups[1].Value}{name}{match.Groups[3].Value}"
                : match.Value;
        });
    }

    /// The class a class asset's envelope names; empty when it names none or is not text.
    public static string ClassNameOf(Instance classAsset)
    {
        ArgumentNullException.ThrowIfNull(classAsset);
        IStream? stream = classAsset.OpenEnvelope();
        if (stream == null)
        {
            return string.Empty;
        }

        string text = ReadText(stream) ?? string.Empty;
        Match match = ClassNameEntry.Match(text);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    // The whole of `stream` as UTF-8 text, closed after; null when it cannot be read or is not
    // text.
    private static string? ReadText(IStream stream)
    {
        byte[] bytes = new byte[(int)stream.Size()];
        bool read = (bytes.Length == 0) || (stream.Read(bytes) == bytes.Length);
        (stream as IDisposable)?.Dispose();
        return (read && (bytes.Length != 0) && (bytes[0] == (byte)'<'))
            ? Encoding.UTF8.GetString(bytes)
            : null;
    }

    private static bool RewriteSource(Instance source, IReadOnlyDictionary<Guid, string> names)
    {
        IStream? stream = source.ReadData(ExportStaging.SceneStream);
        if (stream == null)
        {
            return false;
        }

        // A text source alone: a binary one is a cook's, which recooks.
        string? text = ReadText(stream);
        if (text == null)
        {
            return false;
        }

        string rewritten = RewriteText(text, names);
        if (string.Equals(text, rewritten, StringComparison.Ordinal))
        {
            return false;
        }

        if (source.WriteData(ExportStaging.SceneStream, Encoding.UTF8.GetBytes(rewritten),
                StreamEncoding.Text).IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Project: '{source.GetPath()}' could not be rewritten to name its behaviour classes");
            return false;
        }

        return true;
    }

    private static void Collect(Diligent.Content.Group group, string typeName,
        List<Instance> outInstances)
    {
        foreach (Instance instance in group.Instances)
        {
            if (instance.TypeName == typeName)
            {
                outInstances.Add(instance);
            }
        }

        foreach (Diligent.Content.Group child in group.Groups)
        {
            Collect(child, typeName, outInstances);
        }
    }
}
