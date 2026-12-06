using System;
using System.Collections.Generic;
using Diligent.Core.IO;

namespace Diligent.VFS;

/// A scheme mount table.
///
/// A path is scheme://locator: the scheme picks a mounted backend and the locator, which carries
/// no scheme of its own, is handed to it. Schemeless paths are rejected rather than guessed at,
/// so a missing mount is an error at the call that made it.
///
/// It is a router, so it advertises no capabilities of its own. Ask a specific mount:
/// GetMount("project") as IWritableFileSystem.
///
/// Mounts are NOT owned. A backend must outlive the table it is mounted in.
public sealed class VirtualFileSystem : IFileSystem
{
    private const string SchemeSeparator = "://";

    private readonly List<MountPoint> m_mounts = [];

    /// Mounts a backend under a scheme, so Mount("project", fs) routes "project://...". Mounting
    /// a scheme twice replaces the first, which is how a host swaps a mount.
    public void Mount(string scheme, IFileSystem backend)
    {
        for (int i = 0; i < m_mounts.Count; i++)
        {
            if (m_mounts[i].Scheme == scheme)
            {
                m_mounts[i] = new MountPoint(scheme, backend);
                return;
            }
        }

        m_mounts.Add(new MountPoint(scheme, backend));
    }

    /// Removes a mount. The backend itself is untouched, since it was never owned.
    public bool Unmount(string scheme)
    {
        for (int i = 0; i < m_mounts.Count; i++)
        {
            if (m_mounts[i].Scheme == scheme)
            {
                m_mounts.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    public int MountCount => m_mounts.Count;

    /// The backend registered for a scheme, or null.
    public IFileSystem? GetMount(string scheme)
    {
        foreach (MountPoint mount in m_mounts)
        {
            if (mount.Scheme == scheme)
            {
                return mount.Backend;
            }
        }

        return null;
    }

    public IStream? Open(string path, FileMode mode)
    {
        if (!SplitScheme(path, out string scheme, out string locator))
        {
            return null;
        }

        return GetMount(scheme)?.Open(locator, mode);
    }

    public bool Exists(string path)
    {
        if (!SplitScheme(path, out string scheme, out string locator))
        {
            return false;
        }

        IFileSystem? backend = GetMount(scheme);
        return backend is not null && backend.Exists(locator);
    }

    /// Splits "scheme://locator". False when there is no separator, since a path without a scheme
    /// names no mount and guessing one would route it somewhere arbitrary.
    public static bool SplitScheme(string path, out string scheme, out string locator)
    {
        ArgumentNullException.ThrowIfNull(path);

        scheme = string.Empty;
        locator = string.Empty;

        int at = path.IndexOf(SchemeSeparator, StringComparison.Ordinal);
        if (at < 0)
        {
            return false;
        }

        scheme = path[..at];
        locator = path[(at + SchemeSeparator.Length)..];
        return true;
    }

    /// The Beef's mount point OWNED its scheme string and was IDisposable; a C# string is
    /// collected, so this is a plain readonly struct.
    private readonly struct MountPoint
    {
        public MountPoint(string scheme, IFileSystem backend)
        {
            Scheme = scheme;
            Backend = backend;
        }

        public string Scheme { get; }

        public IFileSystem Backend { get; }
    }
}
