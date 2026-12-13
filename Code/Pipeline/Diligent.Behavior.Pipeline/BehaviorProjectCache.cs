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

        lock (Gate)
        {
            if (Entries.TryGetValue(full, out Entry? entry) && (entry.Newest == newest))
            {
                return entry.Description;
            }
        }

        // OUTSIDE THE LOCK, because a build takes seconds and holding a lock across it would
        // serialise a cook that has nothing else to wait for. Two cooks of one project may then
        // build twice, which costs time and breaks nothing.
        BehaviorAssemblyDescription description = BuildAndDescribe(full);

        lock (Gate)
        {
            Entries[full] = new Entry { Newest = newest, Description = description };
        }

        return description;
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
        // Into the project's obj tree rather than its bin: a cook is not a developer's build and
        // must not replace what one left there.
        string output = Path.Combine(Path.GetDirectoryName(projectPath) ?? ".", "obj", "cook");
        BehaviorBuildResult build = BehaviorProjectBuilder.Build(projectPath, "Debug", output);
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
