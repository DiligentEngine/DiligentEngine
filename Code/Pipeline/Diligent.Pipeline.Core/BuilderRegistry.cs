using System;
using System.Collections.Generic;

namespace Diligent.Pipeline.Core;

/// Asset type to builder routing for the cook driver.
///
/// A module registers its builders here and the executable assembles the set, which is the same
/// shape the resource factories and the editor's page creators use.
///
/// OWNERSHIP, where the Beef deleted an unregistered builder, is the runtime's: dropping the
/// reference is all that is needed, and a builder holding anything disposable disposes it itself.
public sealed class BuilderRegistry
{
    private readonly List<IAssetBuilder> m_builders = [];

    /// Beside m_builders: each one's key.
    private readonly List<ulong> m_keys = [];

    private ulong m_nextKey = 1;

    public int Count => m_builders.Count;

    /// Registers the builder; its key for Unregister (0, nothing added, for null).
    public ulong Register(IAssetBuilder? builder)
    {
        if (builder == null)
        {
            return 0;
        }

        m_builders.Add(builder);
        m_keys.Add(m_nextKey);
        return m_nextKey++;
    }

    /// Removes the builder Register gave `key` for; false when there is none (removed already). A
    /// plugin's builders leave with it this way.
    public bool Unregister(ulong key)
    {
        int index = m_keys.IndexOf(key);
        if (index < 0)
        {
            return false;
        }

        (m_builders[index] as IDisposable)?.Dispose();
        m_builders.RemoveAt(index);
        m_keys.RemoveAt(index);
        return true;
    }

    public IAssetBuilder? Find(Type assetType)
    {
        foreach (IAssetBuilder builder in m_builders)
        {
            if (builder.AssetType == assetType)
            {
                return builder;
            }
        }

        return null;
    }

    /// By type NAME, which is what a cooked envelope stores rather than a type pointer.
    public IAssetBuilder? FindByTypeName(string typeName)
    {
        foreach (IAssetBuilder builder in m_builders)
        {
            Type? type = builder.AssetType;
            if ((type != null) && (type.FullName == typeName))
            {
                return builder;
            }
        }

        return null;
    }

    /// Every registered builder, in registration order. The registration tripwires audit the whole
    /// set through this, asking things like whether every product type is a registered
    /// serializable.
    public void ForEach(Action<IAssetBuilder> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        foreach (IAssetBuilder builder in m_builders)
        {
            action(builder);
        }
    }
}
