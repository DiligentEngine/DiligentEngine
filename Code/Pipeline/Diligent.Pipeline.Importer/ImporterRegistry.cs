using System;
using System.Collections.Generic;

namespace Diligent.Pipeline.Importer;

/// Extension to importer routing.
///
/// OWNERSHIP, where the Beef deleted an unregistered importer, is the runtime's: dropping the
/// reference is all that is needed, and an importer holding anything disposable disposes it itself.
public sealed class ImporterRegistry
{
    private readonly List<IFileImporter> m_importers = [];

    /// Beside m_importers: each one's key.
    private readonly List<ulong> m_keys = [];

    private ulong m_nextKey = 1;

    public int Count => m_importers.Count;

    /// Registers the importer; its key for Unregister (0, nothing added, for null).
    public ulong Register(IFileImporter? importer)
    {
        if (importer == null)
        {
            return 0;
        }

        m_importers.Add(importer);
        m_keys.Add(m_nextKey);
        return m_nextKey++;
    }

    /// Removes the importer Register gave `key` for; false when there is none. A plugin's importers
    /// leave with it this way.
    public bool Unregister(ulong key)
    {
        int index = m_keys.IndexOf(key);
        if (index < 0)
        {
            return false;
        }

        (m_importers[index] as IDisposable)?.Dispose();
        m_importers.RemoveAt(index);
        m_keys.RemoveAt(index);
        return true;
    }

    /// The FIRST importer claiming the extension, or null.
    public IFileImporter? FindFor(string extension)
    {
        foreach (IFileImporter importer in m_importers)
        {
            if (importer.Accepts(extension))
            {
                return importer;
            }
        }

        return null;
    }

    /// EVERY importer claiming the extension, in registration order, appended to the list. More
    /// than one match is what makes a chooser worth offering, an image and a texture importer over
    /// the same extension being the usual case.
    public void FindAllFor(string extension, List<IFileImporter> outMatches)
    {
        ArgumentNullException.ThrowIfNull(outMatches);

        foreach (IFileImporter importer in m_importers)
        {
            if (importer.Accepts(extension))
            {
                outMatches.Add(importer);
            }
        }
    }
}
