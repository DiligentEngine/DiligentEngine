using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Geometry;

/// One mesh's stored preview material, keyed by the mesh asset's guid; nil is the default.
[Serialized(1)]
public sealed partial class MeshPreviewPref
{
    public Guid Asset = Guid.Empty;
    public Guid Material = Guid.Empty;
}

/// The settings section holding every mesh's preview material choice.
[Serialized(1)]
public sealed partial class MeshPreviewSettings
{
    public List<MeshPreviewPref> Prefs = [];
}

/// Registers the mesh page's serializable types (its preview preferences), so a settings store can
/// rebuild them from a file.
[SerializableRegistry]
public static partial class GeometryEditorSerializables
{
    /// The generated registration. THE BEEF ALSO REGISTERED TWO RENAMES here, for the types that
    /// moved from Editor.Scene with the page; decision 5's clean break means no payload of the
    /// Beef's reads here, so there is nothing for a rename to rescue.
    public static void Register() => RegisterAll();
}

/// Reading and upserting a mesh's preview material in a settings store.
public static class MeshPreviewPrefs
{
    /// The stored material for `asset`, nil when none was saved.
    public static Guid Load(SettingsStore? store, Guid asset)
    {
        if ((store == null) || (asset == Guid.Empty))
        {
            return Guid.Empty;
        }

        MeshPreviewSettings? section = store.Find<MeshPreviewSettings>();
        if (section != null)
        {
            foreach (MeshPreviewPref pref in section.Prefs)
            {
                if (pref.Asset == asset)
                {
                    return pref.Material;
                }
            }
        }

        return Guid.Empty;
    }

    /// Upserts `asset`'s material; false, nothing written, for a null store or a nil asset.
    public static bool Save(SettingsStore? store, Guid asset, Guid material)
    {
        if ((store == null) || (asset == Guid.Empty))
        {
            return false;
        }

        MeshPreviewSettings section = store.Section<MeshPreviewSettings>();
        foreach (MeshPreviewPref pref in section.Prefs)
        {
            if (pref.Asset == asset)
            {
                pref.Material = material;
                store.MarkChanged<MeshPreviewSettings>();
                return true;
            }
        }

        section.Prefs.Add(new MeshPreviewPref
        {
            Asset = asset,
            Material = material,
        });

        store.MarkChanged<MeshPreviewSettings>();
        return true;
    }
}
