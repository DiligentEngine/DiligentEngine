using System;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Materials;

/// Reading and upserting a material's preview choice in a settings store.
public static class MaterialPreviewPrefs
{
    /// True, with the stored choice, when `asset` has one; false leaves the outs as they were.
    public static bool Load(SettingsStore? store, Guid asset, ref uint shape, ref Guid mesh)
    {
        if ((store == null) || (asset == Guid.Empty))
        {
            return false;
        }

        MaterialPreviewSettings? section = store.Find<MaterialPreviewSettings>();
        if (section != null)
        {
            foreach (MaterialPreviewPref pref in section.Prefs)
            {
                if (pref.Asset == asset)
                {
                    shape = pref.Shape;
                    mesh = pref.Mesh;
                    return true;
                }
            }
        }

        return false;
    }

    /// Upserts `asset`'s choice; false, nothing written, for a null store or a nil asset.
    public static bool Save(SettingsStore? store, Guid asset, uint shape, Guid mesh)
    {
        if ((store == null) || (asset == Guid.Empty))
        {
            return false;
        }

        MaterialPreviewSettings section = store.Section<MaterialPreviewSettings>();
        foreach (MaterialPreviewPref pref in section.Prefs)
        {
            if (pref.Asset == asset)
            {
                pref.Shape = shape;
                pref.Mesh = mesh;
                store.MarkChanged<MaterialPreviewSettings>();
                return true;
            }
        }

        section.Prefs.Add(new MaterialPreviewPref
        {
            Asset = asset,
            Shape = shape,
            Mesh = mesh,
        });

        store.MarkChanged<MaterialPreviewSettings>();
        return true;
    }
}
