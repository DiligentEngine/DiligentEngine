using System;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Animation;

/// Reading and upserting a clip's preview rig in a settings store.
public static class ClipPreviewPrefs
{
    /// True, with the stored rig, when `asset` has one; false leaves the outs as they were.
    public static bool Load(SettingsStore? store, Guid asset, ref Guid skeleton, ref Guid mesh)
    {
        if ((store == null) || (asset == Guid.Empty))
        {
            return false;
        }

        ClipPreviewSettings? section = store.Find<ClipPreviewSettings>();
        if (section != null)
        {
            foreach (ClipPreviewPref pref in section.Prefs)
            {
                if (pref.Asset == asset)
                {
                    skeleton = pref.Skeleton;
                    mesh = pref.Mesh;
                    return true;
                }
            }
        }

        return false;
    }

    /// Upserts `asset`'s rig; false, nothing written, for a null store or a nil asset.
    public static bool Save(SettingsStore? store, Guid asset, Guid skeleton, Guid mesh)
    {
        if ((store == null) || (asset == Guid.Empty))
        {
            return false;
        }

        ClipPreviewSettings section = store.Section<ClipPreviewSettings>();
        foreach (ClipPreviewPref pref in section.Prefs)
        {
            if (pref.Asset == asset)
            {
                pref.Skeleton = skeleton;
                pref.Mesh = mesh;
                store.MarkChanged<ClipPreviewSettings>();
                return true;
            }
        }

        section.Prefs.Add(new ClipPreviewPref
        {
            Asset = asset,
            Skeleton = skeleton,
            Mesh = mesh,
        });

        store.MarkChanged<ClipPreviewSettings>();
        return true;
    }
}

/// Reading and upserting a graph's preview rig in a settings store.
public static class GraphPreviewPrefs
{
    /// True, with the stored rig, when `asset` has one; false leaves the outs as they were.
    public static bool Load(SettingsStore? store, Guid asset, ref Guid skeleton, ref Guid mesh)
    {
        if ((store == null) || (asset == Guid.Empty))
        {
            return false;
        }

        GraphPreviewSettings? section = store.Find<GraphPreviewSettings>();
        if (section != null)
        {
            foreach (GraphPreviewPref pref in section.Prefs)
            {
                if (pref.Asset == asset)
                {
                    skeleton = pref.Skeleton;
                    mesh = pref.Mesh;
                    return true;
                }
            }
        }

        return false;
    }

    /// Upserts `asset`'s rig; false, nothing written, for a null store or a nil asset.
    public static bool Save(SettingsStore? store, Guid asset, Guid skeleton, Guid mesh)
    {
        if ((store == null) || (asset == Guid.Empty))
        {
            return false;
        }

        GraphPreviewSettings section = store.Section<GraphPreviewSettings>();
        foreach (GraphPreviewPref pref in section.Prefs)
        {
            if (pref.Asset == asset)
            {
                pref.Skeleton = skeleton;
                pref.Mesh = mesh;
                store.MarkChanged<GraphPreviewSettings>();
                return true;
            }
        }

        section.Prefs.Add(new GraphPreviewPref
        {
            Asset = asset,
            Skeleton = skeleton,
            Mesh = mesh,
        });

        store.MarkChanged<GraphPreviewSettings>();
        return true;
    }
}
