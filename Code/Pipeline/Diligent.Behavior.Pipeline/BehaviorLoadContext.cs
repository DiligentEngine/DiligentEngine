using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;

namespace Diligent.Behavior.Pipeline;

/// A collectible context for a game's own code: its assembly and what its build brings beside it
/// (the project's own plugin parts, the third-party libraries they use).
///
/// COLLECTIBLE BECAUSE A REBUILD REPLACES IT, which is the third thing decision 34 owed: an author
/// edits a behaviour, the editor builds it again, and the previous assembly has to go for the new
/// one to be the one that runs. A default-context load never unloads, so the second build would
/// be ignored and the editor would show stale classes until it restarted.
///
/// EDITOR SIDE BY NECESSITY, not by preference: the hot reload spike measured that
/// LoadFromAssemblyPath is [RequiresUnreferencedCode] and throws PlatformNotSupportedException
/// under NativeAOT, so it cannot sit in an assembly the player links.
///
/// THE ENGINE'S ASSEMBLIES ARE SHARED, NOT RELOADED, and this is the part that is easy to get
/// wrong. A game references Diligent.Behavior for its bases; if this context loaded its own copy,
/// the `RunBehavior` a game derives from would be a DIFFERENT TYPE from the one the editor knows,
/// every `is` check would answer false, and the describer would report an assembly with no
/// behaviours in it. So Load answers null for anything the default context already has, which
/// hands resolution back to the default context and keeps one identity per type.
internal sealed class BehaviorLoadContext : AssemblyLoadContext
{
    private readonly List<AssemblyDependencyResolver> m_resolvers = [];

    public BehaviorLoadContext(string assemblyPath)
        : base(name: "Diligent.Behavior.Game", isCollectible: true)
    {
        AddRoot(assemblyPath);
    }

    /// Another assembly whose dependencies resolve here (a plugin part loaded with the game):
    /// its .deps.json, which is how its own package references resolve without the editor knowing
    /// what they are.
    public void AddRoot(string assemblyPath) =>
        m_resolvers.Add(new AssemblyDependencyResolver(assemblyPath));

    /// SUPPRESSED, NOT SOLVED, and the reason is the module's whole shape. LoadFromAssemblyPath
    /// is [RequiresUnreferencedCode] because a trimmer cannot see what an assembly loaded at run
    /// time needs; this assembly is the EDITOR'S and is never linked into a player, which is why
    /// decision 34 put the loading here rather than in Foundation. An override cannot declare the
    /// requirement its base does not, so the suppression carries the justification instead.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches BehaviorLoadContext.LoadImage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (assemblyName.Name == null)
        {
            return null;
        }

        // SHARED IF THE EDITOR ALREADY HAS IT. Checked by name against what is loaded rather than
        // by a list of engine assemblies, so a game that references any part of the engine gets
        // the editor's copy of it and the types match.
        foreach (Assembly loaded in Default.Assemblies)
        {
            if (string.Equals(loaded.GetName().Name, assemblyName.Name, StringComparison.Ordinal))
            {
                return null;
            }
        }

        foreach (AssemblyDependencyResolver resolver in m_resolvers)
        {
            string? path = resolver.ResolveAssemblyToPath(assemblyName);
            if (path != null)
            {
                return LoadImage(path);
            }
        }

        return null;
    }

    /// The assembly at `path` loaded FROM BYTES, NOT FROM THE PATH: loading by path keeps the file
    /// open, so Windows locks it and the author's next `dotnet build` fails with MSB3021, "Unable
    /// to copy file ... because it is being used by another process". Observed exactly that way,
    /// with the editor holding a game's Game.dll while a rebuild was attempted; a project's own
    /// plugin parts sit beside the game and are rebuilt with it. The symbols come too when they
    /// are there, so a stack names its file and line rather than an offset.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches AssemblyLoadContext.LoadFromStream, which reflects; see open question 6.")]
    public Assembly LoadImage(string path)
    {
        using MemoryStream image = new MemoryStream(File.ReadAllBytes(path));
        string symbolsPath = Path.ChangeExtension(path, ".pdb");
        if (!File.Exists(symbolsPath))
        {
            return LoadFromStream(image);
        }

        using MemoryStream symbols = new MemoryStream(File.ReadAllBytes(symbolsPath));
        return LoadFromStream(image, symbols);
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        foreach (AssemblyDependencyResolver resolver in m_resolvers)
        {
            string? path = resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            if (path != null)
            {
                return LoadUnmanagedDllFromPath(path);
            }
        }

        return IntPtr.Zero;
    }
}
