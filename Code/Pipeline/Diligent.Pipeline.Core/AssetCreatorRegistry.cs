using System;
using System.Collections.Generic;

namespace Diligent.Pipeline.Core;

/// Every asset creator a host offers, in registration order: each pipeline domain contributes its
/// own (PipelineRegistration.RegisterAllCreators composes them), and the editor's New menus and the
/// MCP creation tools read the one list.
public sealed class AssetCreatorRegistry
{
    private readonly List<AssetCreator> m_creators = [];

    /// Beside m_creators: each one's key.
    private readonly List<ulong> m_keys = [];

    private ulong m_nextKey = 1;

    public int Count => m_creators.Count;

    public AssetCreator this[int index] => m_creators[index];

    /// Registers the creator; its key for Unregister (0, nothing added, for null).
    public ulong Register(AssetCreator? creator)
    {
        if (creator == null)
        {
            return 0;
        }

        m_creators.Add(creator);
        m_keys.Add(m_nextKey);
        return m_nextKey++;
    }

    /// Removes the creator Register gave `key` for; false when there is none. A plugin's creators
    /// leave with it this way.
    public bool Unregister(ulong key)
    {
        int index = m_keys.IndexOf(key);
        if (index < 0)
        {
            return false;
        }

        m_creators.RemoveAt(index);
        m_keys.RemoveAt(index);
        return true;
    }

    public List<AssetCreator>.Enumerator GetEnumerator() => m_creators.GetEnumerator();

    /// The creator labelled `label` (case-insensitive), or null.
    public AssetCreator? FindByLabel(string label)
    {
        foreach (AssetCreator creator in m_creators)
        {
            if (string.Equals(creator.Label, label, StringComparison.OrdinalIgnoreCase))
            {
                return creator;
            }
        }

        return null;
    }

    /// The ONE creator of `typeName`, or null when there is none or several (materials come as PBR
    /// and Unlit, so the type alone does not say which).
    public AssetCreator? FindByType(string typeName)
    {
        AssetCreator? found = null;
        foreach (AssetCreator creator in m_creators)
        {
            if (creator.TypeName != typeName)
            {
                continue;
            }

            if (found != null)
            {
                return null;
            }

            found = creator;
        }

        return found;
    }
}
