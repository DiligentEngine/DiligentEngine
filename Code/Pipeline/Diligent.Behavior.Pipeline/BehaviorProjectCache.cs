using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Diligent.Core.Logging;

namespace Diligent.Behavior.Pipeline;

/// One build per project per cook, shared by every class asset that names it.
///
/// A GAME HAS ONE PROJECT AND MANY CLASSES, and each class is its own asset because that is what
/// an entity's slot, the inspector and the export scan address. Cooking twenty classes must not
/// run twenty builds: each takes seconds, and nineteen of them would rebuild what was just built.
///
/// KEYED BY THE PROJECT'S NEWEST SOURCE, so the cache is correct rather than merely fast: an
/// author who edits a behaviour between two cooks gets a second build, and one who does not gets
/// the first build's answer.
public static class BehaviorProjectCache
{
    private static readonly Dictionary<string, Entry> Entries = [];
    private static readonly object Gate = new object();

    /// One lock per project, held across its build: a cook's workers describing that project's
    /// classes wait for the first and take its answer, rather than each building after it.
    private static readonly Dictionary<string, object> Building = [];

    private sealed class Entry
    {
        public DateTime Newest { get; init; }

        public BehaviorAssemblyDescription Description { get; init; } =
            new BehaviorAssemblyDescription();
    }

    /// Describes `projectPath`, building it unless a build of the same sources was described
    /// already.
    [RequiresUnreferencedCode("Describes a game's own assembly to cook its behaviour classes.")]
    public static BehaviorAssemblyDescription Describe(string projectPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectPath);

        string full = Path.GetFullPath(projectPath);
        DateTime newest = NewestSource(full);

        object project;
        lock (Gate)
        {
            if (Entries.TryGetValue(full, out Entry? entry) && (entry.Newest == newest))
            {
                return entry.Description;
            }

            if (!Building.TryGetValue(full, out object? found))
            {
                found = new object();
                Building[full] = found;
            }

            project = found;
        }

        // THE BUILD HOLDS THE PROJECT'S LOCK, not the cache's, so other projects describe
        // meanwhile. Whoever waited for it finds its answer here and does not build again.
        lock (project)
        {
            lock (Gate)
            {
                if (Entries.TryGetValue(full, out Entry? built) && (built.Newest == newest))
                {
                    return built.Description;
                }
            }

            BehaviorAssemblyDescription description = BuildAndDescribe(full);
            lock (Gate)
            {
                Entries[full] = new Entry { Newest = newest, Description = description };
            }

            return description;
        }
    }

    /// A hash of every described project and the state it was described at, which the builder
    /// folds into its recipe: an out of mount input cannot be a file dependency, so this is how a
    /// changed game source reaches the cook's staleness check. Nought when nothing has been
    /// described, which makes a fresh process cook once.
    public static ulong StateHash
    {
        get
        {
            lock (Gate)
            {
                if (Entries.Count == 0)
                {
                    // NOUGHT FOLDS NOTHING, which is IAssetBuilder's own word for an empty
                    // environment: the basis of the hash below is not nothing, and returning it
                    // would make an empty cache look like a described one.
                    return 0;
                }

                // FNV-1a over each project and its newest source, ordered, so the same set of
                // states hashes the same whatever order the cook asked in.
                ulong hash = 14695981039346656037UL;
                List<string> keys = new List<string>(Entries.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string key in keys)
                {
                    hash = Mix(hash, key);
                    hash = Mix(hash, Entries[key].Newest.Ticks.ToString(
                        System.Globalization.CultureInfo.InvariantCulture));
                }

                return hash;
            }
        }
    }

    private static ulong Mix(ulong hash, string text)
    {
        foreach (char c in text)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        return hash;
    }

    /// Forgets what was built, so the next cook builds again: what an author's rebuild asks for.
    public static void Forget()
    {
        lock (Gate)
        {
            Entries.Clear();
        }
    }

    [RequiresUnreferencedCode("Describes a game's own assembly to cook its behaviour classes.")]
    private static BehaviorAssemblyDescription BuildAndDescribe(string projectPath)
    {
        // The project's own output, the one the editor's load of the code builds: the same build,
        // so a cook after an open finds it up to date rather than building it again elsewhere.
        BehaviorBuildResult build = BehaviorProjectBuilder.Build(projectPath, "Debug");
        if (!build.Succeeded)
        {
            // EVERY DIAGNOSTIC, AT ITS SOURCE LINE: this is the half of decision 34 an author
            // sees, and a cook saying only "the build failed" would leave them to find out why
            // somewhere else.
            foreach (BehaviorBuildDiagnostic diagnostic in build.Diagnostics)
            {
                GlobalLogger.Log(
                    (diagnostic.Severity == BehaviorBuildSeverity.Error)
                        ? LogLevel.Error
                        : LogLevel.Warning,
                    $"Behavior: {diagnostic}");
            }

            return new BehaviorAssemblyDescription
            {
                Fault = $"the build failed with {build.Diagnostics.Count} diagnostic(s)",
            };
        }

        if (build.AssemblyPath.Length == 0)
        {
            return new BehaviorAssemblyDescription
            {
                Fault = "the build succeeded but produced no assembly this cook could find",
            };
        }

        return BehaviorAssemblyDescriber.Describe(build.AssemblyPath);
    }

    /// The newest write among the project and its sources, which is what tells one build's inputs
    /// from another's. The build's own output is skipped: it changes every build, and counting it
    /// would make every cook dirty.
    private static DateTime NewestSource(string projectPath)
    {
        DateTime newest = File.Exists(projectPath)
            ? File.GetLastWriteTimeUtc(projectPath)
            : DateTime.MinValue;

        string folder = Path.GetDirectoryName(projectPath) ?? ".";
        if (!Directory.Exists(folder))
        {
            return newest;
        }

        foreach (string source in Directory.EnumerateFiles(folder, "*.cs",
            SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(folder, source);
            if (relative.StartsWith("bin" + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase)
                || relative.StartsWith("obj" + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            DateTime written = File.GetLastWriteTimeUtc(source);
            if (written > newest)
            {
                newest = written;
            }
        }

        return newest;
    }
}
