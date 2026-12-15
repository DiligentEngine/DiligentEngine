using System;
using System.Collections.Generic;
using System.Runtime.Loader;
using System.Text;

namespace Diligent.Runtime;

/// The plugin parts compiled into this binary. Each part registers an instance of itself here as
/// the assembly loads, so a binary's registry is exactly the parts it links: a host takes its
/// role's parts by project dependency, and nothing lists them by hand.
///
/// Beef registered from each part's static constructor, which its [AlwaysInclude] guaranteed
/// would run. A C# static constructor runs only when its type is first touched, which for a part
/// nothing names is never, so a C# part registers from a `[ModuleInitializer]` method instead:
/// that runs when the assembly loads, which is what the Beef's did.
///
/// Registration order is still nothing to depend on. The list is made by the first registration,
/// and the plugin host sorts what registered before it enables anything.
public static class PluginRegistry
{
    private static List<PluginPart>? s_parts;

    /// Called as a part's assembly loads.
    ///
    /// A PART FROM A COLLECTIBLE CONTEXT LEAVES WITH IT. A project's own parts load into one (the
    /// editor's load of the project's code, the cook's describe of a game's classes, which runs
    /// the part's initializer as it makes each class), and a part kept here would keep that
    /// context alive for good. So the registry forgets a context's parts as it unloads, which is
    /// the one moment every holder agrees they are done.
    public static void Register(PluginPart part)
    {
        if (part is null)
        {
            return;
        }

        s_parts ??= [];
        AssemblyLoadContext? context = AssemblyLoadContext.GetLoadContext(part.GetType().Assembly);
        if ((context is { IsCollectible: true }) && !s_parts.Exists(p => From(p, context)))
        {
            // Once per context: by its own event, so nothing here holds the context itself.
            context.Unloading += ForgetContext;
        }

        s_parts.Add(part);
    }

    /// The parts registered, in no meaningful order.
    public static ReadOnlySpan<PluginPart> Parts =>
        s_parts is not null ? s_parts.ToArray() : ReadOnlySpan<PluginPart>.Empty;

    /// The parts `matches` picks taken back out, answering how many.
    public static int Forget(Predicate<PluginPart> matches)
    {
        ArgumentNullException.ThrowIfNull(matches);
        return (s_parts is not null) ? s_parts.RemoveAll(matches) : 0;
    }

    private static void ForgetContext(AssemblyLoadContext context)
    {
        _ = Forget(part => From(part, context));
    }

    private static bool From(PluginPart part, AssemblyLoadContext context) =>
        AssemblyLoadContext.GetLoadContext(part.GetType().Assembly) == context;

    /// Everything registered dropped, which only a test that stands up its own set wants.
    ///
    /// Beef deleted the list with the program and nothing else could clear it, since a Beef part
    /// registered once from its static constructor and could not do so again. A C# test can hold
    /// its own parts and needs to put the registry back as it found it.
    public static void Clear() => s_parts = null;

    /// The plugins this binary links, one `id|version` line each (the version its carried
    /// manifest names, empty for one that does not read), sorted by id: what a player's --plugins
    /// prints and an export template records.
    public static string Linked()
    {
        List<string> ids = [];
        foreach (PluginPart part in Parts)
        {
            if (!ids.Contains(part.PluginId))
            {
                ids.Add(part.PluginId);
            }
        }

        ids.Sort(StringComparer.Ordinal);

        StringBuilder lines = new StringBuilder();
        foreach (string id in ids)
        {
            string version = string.Empty;
            foreach (PluginPart part in Parts)
            {
                if (part.PluginId != id)
                {
                    continue;
                }

                PluginManifest manifest = new PluginManifest();
                if (PluginManifest.Read(part.ManifestXml, manifest).IsOk)
                {
                    version = manifest.Version;
                }

                break;
            }

            _ = lines.Append($"{id}|{version}\n");
        }

        return lines.ToString();
    }
}
