using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Render;

/// The scene a profile is previewed on (nil: the built-in scene).
[Serialized(1)]
public sealed partial class ProfilePreviewPref
{
    public Guid Profile = Guid.Empty;
    public Guid Scene = Guid.Empty;
}

/// The profile pages' preview choices, a section of the per project editor store: page local, not
/// the profiles' data.
[Serialized(1)]
public sealed partial class ProfilePreviewSettings
{
    public List<ProfilePreviewPref> Prefs = [];

    /// The scene `profile` is previewed on; nil when it has none (the built-in scene).
    public Guid SceneFor(Guid profile)
    {
        foreach (ProfilePreviewPref pref in Prefs)
        {
            if (pref.Profile == profile)
            {
                return pref.Scene;
            }
        }

        return Guid.Empty;
    }

    /// Remembers `scene` as the one `profile` is previewed on.
    public void Set(Guid profile, Guid scene)
    {
        foreach (ProfilePreviewPref pref in Prefs)
        {
            if (pref.Profile == profile)
            {
                pref.Scene = scene;
                return;
            }
        }

        Prefs.Add(new ProfilePreviewPref
        {
            Profile = profile,
            Scene = scene,
        });
    }
}
