using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace Diligent.Behavior.Pipeline;

/// One build per project per cook, shared by every class asset that names it.
///
/// A GAME HAS ONE PROJECT AND MANY CLASSES, and each class is its own asset because that is what
/// an entity's slot, the inspector and the export scan address. Cooking twenty classes must not
/// run twenty builds: each takes seconds, and nineteen of them would rebuild what was just built.
///
/// KEYED BY THE STATE OF THE PROJECT'S SOURCES, so the cache is correct rather than merely fast:
/// an author who edits, adds or removes a behaviour between two cooks gets a second build, and one
/// who does not gets the first build's answer.
public static class BehaviorProjectCache
{
    private static readonly Dictionary<string, Entry> Entries = [];
    private static readonly object Gate = new object();

    /// One lock per project, held across its build: a cook's workers describing that project's
    /// classes wait for the first and take its answer, rather than each building after it.
    private static readonly Dictionary<string, object> Building = [];

    private sealed class Entry
    {
        public ulong State { get; init; }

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
        ulong state = SourceState(full);

        object project;
        lock (Gate)
        {
            if (Entries.TryGetValue(full, out Entry? entry) && (entry.State == state))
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
                if (Entries.TryGetValue(full, out Entry? built) && (built.State == state))
                {
                    return built.Description;
                }
            }

            BehaviorAssemblyDescription description = BuildAndDescribe(full);
            lock (Gate)
            {
                Entries[full] = new Entry { State = state, Description = description };
            }

            return description;
        }
    }

    /// A hash of every described project and the state its sources are in NOW, which the builder
    /// folds into its recipe: an out of mount input cannot be a file dependency, so this is how a
    /// changed game source reaches the cook's staleness check. Nought when nothing has been
    /// described, which makes a fresh process cook once.
    ///
    /// The sources as they are, not as they were when last described: the cook reads this to
    /// decide whether to build at all, before any describe, so a hash of the described state
    /// stayed the same after an edit and the class went on being called up to date.
    public static ulong StateHash
    {
        get
        {
            List<string> keys;
            lock (Gate)
            {
                if (Entries.Count == 0)
                {
                    // NOUGHT FOLDS NOTHING, which is IAssetBuilder's own word for an empty
                    // environment: the basis of the hash below is not nothing, and returning it
                    // would make an empty cache look like a described one.
                    return 0;
                }

                keys = new List<string>(Entries.Keys);
            }

            // Each project and its sources' state, ordered, so the same set of states hashes the
            // same whatever order the cook asked in.
            keys.Sort(StringComparer.Ordinal);
            ulong hash = Basis;
            foreach (string key in keys)
            {
                hash = Mix(hash, key);
                hash = Mix(hash, SourceState(key));
            }

            return hash;
        }
    }

    /// FNV-1a's basis and steps.
    private const ulong Basis = 14695981039346656037UL;

    private static ulong Mix(ulong hash, string text)
    {
        foreach (char c in text)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        return hash;
    }

    private static ulong Mix(ulong hash, ulong value)
    {
        for (int i = 0; i < 8; i++)
        {
            hash ^= (byte)(value >> (i * 8));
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
            // The build logged every diagnostic at its source line, so the cook's fault need only
            // say it failed.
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

    /// What tells one build's inputs from another's: the project and every source beside it, each
    /// by its name and when it was written, so an edit, an added file, a deleted one or a rename
    /// all change it. The build's own output is skipped: it changes every build, and counting it
    /// would make every cook dirty.
    private static ulong SourceState(string projectPath)
    {
        ulong hash = Mix(Basis, File.Exists(projectPath)
            ? (ulong)File.GetLastWriteTimeUtc(projectPath).Ticks
            : 0UL);

        string folder = Path.GetDirectoryName(projectPath) ?? ".";
        if (!Directory.Exists(folder))
        {
            return hash;
        }

        List<string> sources = [];
        foreach (string source in Directory.EnumerateFiles(folder, "*.cs",
            SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(folder, source);
            if (!relative.StartsWith("bin" + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase)
                && !relative.StartsWith("obj" + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
            {
                sources.Add(relative);
            }
        }

        // Ordered, since a directory's listing order is the file system's.
        sources.Sort(StringComparer.Ordinal);
        foreach (string relative in sources)
        {
            hash = Mix(hash, relative);
            hash = Mix(hash,
                (ulong)File.GetLastWriteTimeUtc(Path.Combine(folder, relative)).Ticks);
        }

        return hash;
    }
}
