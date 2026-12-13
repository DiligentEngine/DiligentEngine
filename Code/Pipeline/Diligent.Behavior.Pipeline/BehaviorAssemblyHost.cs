using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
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

    private BehaviorAssemblyHost()
    {
    }

    /// The classes this host registered, by the name the engine calls them.
    public IReadOnlyList<string> Names => m_names;

    public string AssemblyPath { get; private set; } = string.Empty;

    /// Loads `assemblyPath` and registers its behaviour classes into `registry`, or answers null
    /// with a reason. The caller keeps the host for as long as the classes must stay makeable.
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

            // FROM BYTES, NOT FROM THE PATH, and this is not a detail: loading by path keeps the
            // file OPEN, so Windows locks it and the author's next `dotnet build` fails with
            // MSB3021, "Unable to copy file ... because it is being used by another process".
            // Observed exactly that way, with the editor holding a game's Game.dll while a rebuild
            // was attempted. The dependency resolver still reads the original path's deps.json, so
            // a game's own package references resolve as before.
            //
            // The symbols come too when they are there, so a stack from a game's behaviour names
            // its file and line rather than an offset.
            byte[] image = File.ReadAllBytes(host.AssemblyPath);
            string symbolsPath = Path.ChangeExtension(host.AssemblyPath, ".pdb");
            Assembly assembly;
            using (MemoryStream imageStream = new MemoryStream(image))
            {
                if (File.Exists(symbolsPath))
                {
                    using MemoryStream symbolStream =
                        new MemoryStream(File.ReadAllBytes(symbolsPath));
                    assembly = host.m_context.LoadFromStream(imageStream, symbolStream);
                }
                else
                {
                    assembly = host.m_context.LoadFromStream(imageStream);
                }
            }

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
        m_source = 0;
        m_registry = null;
        m_context?.Unload();
        m_context = null;
    }

    public void Dispose() => Unload();

    /// SUPPRESSED, as the describer's reflection is: a trimmer cannot see that a game's own type
    /// has a constructor, because a game's assembly is not in the trimmer's view at all. This
    /// assembly is never linked into a player; see the project's own comment.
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
