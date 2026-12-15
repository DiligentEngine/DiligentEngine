using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using Diligent.Core.Logging;

namespace Diligent.Behavior.Pipeline;

/// A game's built assembly, LOADED AND KEPT, with its behaviour classes registered so the engine
/// can make them.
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

    private BehaviorAssemblyHost()
    {
    }

    /// The classes this host registered, by the name the engine calls them.
    public IReadOnlyList<string> Names => m_names;

    /// What this host loaded into its context: the game's assembly first, then its closure.
    public IReadOnlyList<Assembly> Assemblies => m_assemblies;

    /// Whether `assembly` came with the game's code, which is what has to let go of everything
    /// of its (a plugin part it registered) before the code can unload.
    public bool Holds(Assembly assembly) =>
        (m_context != null) && (AssemblyLoadContext.GetLoadContext(assembly) == m_context);

    public string AssemblyPath { get; private set; } = string.Empty;

    /// Loads `assemblyPath` with its closure (LoadClosure) and registers its behaviour classes into
    /// `registry`, or answers null with a reason. The caller keeps the host for as long as the
    /// classes must stay makeable.
    [RequiresUnreferencedCode("Loads a game's own assembly and registers its behaviours.")]
    public static BehaviorAssemblyHost? Load(string assemblyPath, BehaviorRegistry registry,
        out string fault)
    {
        ArgumentException.ThrowIfNullOrEmpty(assemblyPath);
        ArgumentNullException.ThrowIfNull(registry);

        fault = string.Empty;
        if (!File.Exists(assemblyPath))
        {
            fault = $"no assembly at '{assemblyPath}'";
            return null;
        }

        BehaviorAssemblyHost host = new BehaviorAssemblyHost
        {
            AssemblyPath = Path.GetFullPath(assemblyPath),
            m_registry = registry,
        };

        try
        {
            host.m_context = new BehaviorLoadContext(host.AssemblyPath);

            // From bytes, so the file stays free for the author's next build (LoadImage).
            Assembly assembly = host.m_context.LoadImage(host.AssemblyPath);
            host.m_assemblies.Add(assembly);
            host.LoadClosure();

            // ONE SOURCE FOR THE WHOLE ASSEMBLY, so Unload takes exactly these classes out and
            // leaves the host's own (source nought) alone.
            host.m_source = registry.BeginSource();

            foreach (Type type in assembly.GetTypes())
            {
                if (!IsMakeableBehavior(type))
                {
                    continue;
                }

                Type captured = type;

                // THE FACTORY CLOSES OVER THE TYPE, not over a description: the registry makes
                // the real class, which is the whole point of keeping the assembly loaded.
                registry.Register(captured.Name, () => Make(captured), host.m_source);
                host.m_names.Add(captured.Name);
            }

            GlobalLogger.Log(LogLevel.Information,
                $"Behavior: registered {host.m_names.Count} class(es) from "
                + $"'{Path.GetFileName(host.AssemblyPath)}'");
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
        m_context?.Unload();
        m_context = null;
    }

    public void Dispose() => Unload();

    /// SUPPRESSED, as the describer's reflection is: a trimmer cannot see that a game's own type
    /// has a constructor, because a game's assembly is not in the trimmer's view at all. This
    /// assembly is never linked into a player; see the project's own comment.
    /// THE GAME'S CLOSURE, AS ITS BUILD DESCRIBES IT, loaded beside the game and each module's
    /// initializer run. A project's own plugin part registers from its module initializer, which
    /// runs only when something loads the assembly and touches it, and the game names a part it
    /// uses no type of in no metadata of its own (the compiler drops the reference), so the
    /// game's .deps.json is the list. What the editor's own application carries (the engine, the
    /// official plugins) is shared rather than loaded here, so its initializers have run already.
    [RequiresUnreferencedCode("Loads the libraries a game's own assembly brings.")]
    private void LoadClosure()
    {
        HashSet<string> shared = ApplicationAssemblyNames();
        string game = Path.GetFileNameWithoutExtension(AssemblyPath);
        foreach (string name in ClosureOf(AssemblyPath))
        {
            if ((name == game) || shared.Contains(name))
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

        foreach (Assembly assembly in m_assemblies)
        {
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
        }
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
