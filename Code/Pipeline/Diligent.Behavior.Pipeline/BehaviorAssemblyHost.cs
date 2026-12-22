using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using Diligent.Core.Logging;

namespace Diligent.Behavior.Pipeline;

/// A project's built code (its own plugin parts, the game's among them), LOADED AND KEPT, with its
/// behaviour classes registered so the engine can make them.
///
/// THE DIFFERENCE FROM THE DESCRIBER, which is the distinction this type exists to draw: the
/// describer loads an assembly, reads what its classes declare, and UNLOADS, because a cook only
/// needs to know. Running a behaviour needs the type itself to stay, so this keeps the context
/// alive and hands the registry a factory per class. Cooking a class and running one are different
/// things, and only the first works without this: the editor reports "no behavior class 'Turret'
/// is registered in this build" and disables the slot.
///
/// COLLECTIBLE STILL, because the point of the editor side is that a rebuild replaces what the
/// last build registered: Unload takes the classes back out of the registry by source token and
/// drops the context, and the next Load registers the new ones. The registry documents that
/// shape itself, Forget being "the editor unloading a game's assembly".
public sealed class BehaviorAssemblyHost : IDisposable
{
    private BehaviorLoadContext? m_context;
    private ulong m_source;
    private BehaviorRegistry? m_registry;
    private readonly List<string> m_names = [];
    private readonly List<Assembly> m_assemblies = [];

    /// The context the last Unload let go of, to tell whether it went (UnloadCompleted).
    private WeakReference? m_unloaded;

    private BehaviorAssemblyHost()
    {
    }

    /// The classes this host registered, by the name the engine calls them.
    public IReadOnlyList<string> Names => m_names;

    /// What this host loaded into its context: the parts it was given first, then their closures.
    public IReadOnlyList<Assembly> Assemblies => m_assemblies;

    /// Whether `assembly` came with the project's code, which is what has to let go of everything
    /// of its (a plugin part it registered) before the code can unload.
    public bool Holds(Assembly assembly) =>
        (m_context != null) && (AssemblyLoadContext.GetLoadContext(assembly) == m_context);

    /// Loads the project's code, `assemblyPaths` (the built parts a host's role takes, the game's
    /// among them), each with its closure (LoadClosure), into one context, and registers the
    /// behaviour classes the parts declare into `registry`, or answers null with a reason. The
    /// caller keeps the host for as long as the classes must stay makeable.
    [RequiresUnreferencedCode("Loads a project's own code and registers its behaviours.")]
    public static BehaviorAssemblyHost? Load(IReadOnlyList<string> assemblyPaths,
        BehaviorRegistry registry, out string fault)
    {
        ArgumentNullException.ThrowIfNull(assemblyPaths);
        ArgumentNullException.ThrowIfNull(registry);

        fault = string.Empty;
        if (assemblyPaths.Count == 0)
        {
            fault = "no assembly to load";
            return null;
        }

        foreach (string path in assemblyPaths)
        {
            if (!File.Exists(path))
            {
                fault = $"no assembly at '{path}'";
                return null;
            }
        }

        BehaviorAssemblyHost host = new BehaviorAssemblyHost
        {
            m_registry = registry,
        };

        try
        {
            List<Assembly> parts = [];
            foreach (string path in assemblyPaths)
            {
                parts.Add(host.LoadPart(Path.GetFullPath(path)));
            }

            // Every initializer once everything is loaded, so a part's registration finds the
            // types it names in place.
            foreach (Assembly loaded in host.m_assemblies)
            {
                RuntimeHelpers.RunModuleConstructor(loaded.ManifestModule.ModuleHandle);
            }

            // ONE SOURCE FOR THE WHOLE LOAD, so Unload takes exactly these classes out and leaves
            // the host's own (source nought) alone.
            host.m_source = registry.BeginSource();

            foreach (Type type in parts.SelectMany(part => part.GetTypes()))
            {
                if (!IsMakeableBehavior(type))
                {
                    continue;
                }

                Type captured = type;

                // THE FACTORY CLOSES OVER THE TYPE, not over a description: the registry makes
                // the real class, which is the whole point of keeping the assembly loaded.
                string name = BehaviorRegistry.NameOf(captured);
                registry.Register(name, () => Make(captured), host.m_source);
                host.m_names.Add(name);
            }

            string from = string.Join(", ", parts.Select(part => $"'{part.GetName().Name}'"));
            GlobalLogger.Log(LogLevel.Information,
                $"Behavior: registered {host.m_names.Count} class(es) from {from}");
            return host;
        }
        catch (BadImageFormatException e)
        {
            fault = $"not a managed assembly: {e.Message}";
        }
        catch (FileLoadException e)
        {
            fault = $"could not be loaded: {e.Message}";
        }
        catch (ReflectionTypeLoadException e)
        {
            fault = $"its types could not all be loaded: {e.Message}";
        }

        host.Unload();
        return null;
    }

    /// Takes the classes back out and drops the assembly, which is what lets a rebuild replace it.
    public void Unload()
    {
        if ((m_registry != null) && (m_source != 0))
        {
            _ = m_registry.Forget(m_source);
        }

        m_names.Clear();
        m_assemblies.Clear();
        m_source = 0;
        m_registry = null;
        if (m_context != null)
        {
            m_unloaded = new WeakReference(m_context);
            m_context.Unload();
        }

        m_context = null;
    }

    /// Whether the context the last Unload let go of is GONE, collecting up to `passes` times to
    /// find out: an unload only marks it, and it goes when nothing holds a type of it. A context
    /// that stays means something still holds the project's code (a live object of one of its
    /// types, a cache keyed by one), and a rebuild's assemblies would load beside the old ones.
    /// True when nothing was unloaded.
    public bool UnloadCompleted(int passes = 10)
    {
        for (int pass = 0; (pass < passes) && (m_unloaded?.IsAlive == true); ++pass)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        return m_unloaded?.IsAlive != true;
    }

    public void Dispose() => Unload();

    /// SUPPRESSED, as the describer's reflection is: a trimmer cannot see that a game's own type
    /// has a constructor, because a game's assembly is not in the trimmer's view at all. This
    /// assembly is never linked into a player; see the project's own comment.
    /// THE CLOSURE OF `rootPath` (the game, a part), AS ITS BUILD DESCRIBES IT, loaded into the
    /// context; Load runs every module's initializer after. A project's own plugin part registers
    /// from its module initializer, which runs only when something loads the assembly and touches
    /// it, and the game names a part it uses no type of in no metadata of its own (the compiler
    /// drops the reference), so the build's .deps.json is the list. What the editor's own
    /// application carries (the engine, the official plugins) is shared rather than loaded here,
    /// so its initializers have run already.
    [RequiresUnreferencedCode("Loads the libraries a game's own assembly brings.")]
    private void LoadClosure(string rootPath)
    {
        HashSet<string> shared = ApplicationAssemblyNames();
        foreach (string name in ClosureOf(rootPath))
        {
            if (shared.Contains(name) || IsLoaded(name))
            {
                continue;
            }

            Assembly loaded;
            try
            {
                loaded = m_context!.LoadFromAssemblyName(new AssemblyName(name));
            }
            catch (FileNotFoundException)
            {
                // Listed but not beside the game (a reference-only asset): nothing to load.
                continue;
            }

            if (Holds(loaded) && !m_assemblies.Contains(loaded))
            {
                m_assemblies.Add(loaded);
            }
        }
    }

    /// One part, from bytes so the file stays free for the author's next build (LoadImage), with
    /// its closure; its dependencies resolve through its own .deps.json. A part another part's
    /// build already brought is not loaded twice.
    [RequiresUnreferencedCode("Loads a project's own plugin part.")]
    private Assembly LoadPart(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        if (m_context == null)
        {
            m_context = new BehaviorLoadContext(path);
        }
        else
        {
            m_context.AddRoot(path);
        }

        Assembly? part = m_assemblies.Find(
            loaded => string.Equals(loaded.GetName().Name, name, StringComparison.Ordinal));
        if (part == null)
        {
            part = m_context.LoadImage(path);
            m_assemblies.Add(part);
        }

        LoadClosure(path);
        return part;
    }

    /// Whether an assembly of this name is in the context already.
    private bool IsLoaded(string name)
    {
        foreach (Assembly assembly in m_assemblies)
        {
            if (string.Equals(assembly.GetName().Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// Every runtime assembly a build's .deps.json lists, by name, the game's own among them.
    private static List<string> ClosureOf(string assemblyPath)
    {
        List<string> names = [];
        string deps = Path.ChangeExtension(assemblyPath, ".deps.json");
        if (!File.Exists(deps))
        {
            return names;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(deps));
        if (!document.RootElement.TryGetProperty("targets", out JsonElement targets))
        {
            return names;
        }

        foreach (JsonProperty target in targets.EnumerateObject())
        {
            foreach (JsonProperty library in target.Value.EnumerateObject())
            {
                if (!library.Value.TryGetProperty("runtime", out JsonElement runtime))
                {
                    continue;
                }

                foreach (JsonProperty asset in runtime.EnumerateObject())
                {
                    string name = Path.GetFileNameWithoutExtension(asset.Name);
                    if (!names.Contains(name))
                    {
                        names.Add(name);
                    }
                }
            }
        }

        return names;
    }

    /// The assemblies the running application carries, by name: its trusted platform list.
    private static HashSet<string> ApplicationAssemblyNames()
    {
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string list)
        {
            foreach (string path in list.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                _ = names.Add(Path.GetFileNameWithoutExtension(path));
            }
        }

        return names;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Pipeline only: a game's assembly is loaded at run time by design, and "
            + "this assembly is never linked into a trimmed or NativeAOT player.")]
    private static bool IsMakeableBehavior(Type type)
    {
        if (type.IsAbstract || !type.IsClass || type.IsGenericTypeDefinition)
        {
            return false;
        }

        if (type.GetConstructor(Type.EmptyTypes) == null)
        {
            return false;
        }

        return typeof(EntityBehavior).IsAssignableFrom(type)
            || typeof(SceneBehavior).IsAssignableFrom(type)
            || typeof(RunBehavior).IsAssignableFrom(type);
    }

    [RequiresUnreferencedCode("Creates a game's behaviour by its type.")]
    private static Behavior Make(Type type)
    {
        // The registry's contract is a Behavior, so a class that cannot be made is a fault here
        // rather than a null the engine would have to check for everywhere.
        return (Behavior?)Activator.CreateInstance(type)
            ?? throw new InvalidOperationException($"'{type.FullName}' could not be created");
    }
}
