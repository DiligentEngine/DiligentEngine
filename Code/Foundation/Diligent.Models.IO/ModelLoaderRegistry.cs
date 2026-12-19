using System;
using System.Collections.Generic;

namespace Diligent.Models.IO;

/// The set of registered loaders, and dispatch by file extension.
///
/// Loaders are NOT owned: a format library owns its own loader and registers it, which is
/// what lets the format be a separate module that Models.IO never names.
///
/// Registration and dispatch may come from any thread, so the list is locked. A registered
/// loader is shared: loads on two threads reach the same loader at once, so only a loader
/// that keeps no state between calls belongs here. A caller that needs a loader of its own
/// makes one and calls it directly.
public static class ModelLoaderRegistry
{
    private static readonly List<IModelLoader> Loaders = [];
    private static readonly object Guard = new object();

    public static bool HasLoaders
    {
        get
        {
            lock (Guard)
            {
                return Loaders.Count != 0;
            }
        }
    }

    public static int LoaderCount
    {
        get
        {
            lock (Guard)
            {
                return Loaders.Count;
            }
        }
    }

    /// Registers a loader, ignoring one that is already registered so a module brought up
    /// twice does not get consulted twice.
    public static void Register(IModelLoader? loader)
    {
        if (loader == null)
        {
            return;
        }

        lock (Guard)
        {
            foreach (IModelLoader existing in Loaders)
            {
                if (ReferenceEquals(existing, loader))
                {
                    return;
                }
            }

            Loaders.Add(loader);
        }
    }

    /// Removes a loader.
    ///
    /// A loader lives in the library that registered it, so a host closing that library
    /// MUST take it back out first: left behind, the next load would call into code whose
    /// assembly is no longer meant to be reachable.
    public static bool Unregister(IModelLoader loader)
    {
        lock (Guard)
        {
            for (int i = 0; i < Loaders.Count; i++)
            {
                if (ReferenceEquals(Loaders[i], loader))
                {
                    Loaders.RemoveAt(i);
                    return true;
                }
            }
        }

        return false;
    }

    /// Forgets every loader. For tests, and for a host tearing everything down.
    public static void Clear()
    {
        lock (Guard)
        {
            Loaders.Clear();
        }
    }

    /// Loads a model, picking the loader by the path's extension.
    ///
    /// The FIRST loader that claims the extension wins, so a later registration can be
    /// consulted only when no earlier one handles the format.
    public static ModelLoadResult Load(string path, Model model)
    {
        ArgumentNullException.ThrowIfNull(path);

        ReadOnlySpan<char> extension = GetExtension(path);

        // The loader is picked under the lock and called outside it, so a long load does not
        // hold up registration or another thread's load.
        IModelLoader? chosen = null;
        lock (Guard)
        {
            foreach (IModelLoader loader in Loaders)
            {
                if (loader.SupportsExtension(extension))
                {
                    chosen = loader;
                    break;
                }
            }
        }

        return chosen?.Load(path, model) ?? ModelLoadResult.UnsupportedFormat;
    }

    /// The extension WITH its dot, or empty when there is none.
    ///
    /// The scan stops at a separator, so a dot in a directory name is not mistaken for an
    /// extension on a file that has none.
    ///
    /// ANSWERS a slice of the path, where the Beef appended to a string the caller owned:
    /// the answer is always a run of the path, so there is nothing to allocate.
    public static ReadOnlySpan<char> GetExtension(ReadOnlySpan<char> path)
    {
        for (int i = path.Length; i > 0; i--)
        {
            char c = path[i - 1];
            if (c == '.')
            {
                return path[(i - 1)..];
            }

            if ((c == '/') || (c == '\\'))
            {
                break;
            }
        }

        return default;
    }
}
