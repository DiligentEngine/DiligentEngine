using System;
using Diligent.Core;

namespace Diligent.PropertyAnimation;

/// Deep copies, so the editor can snapshot a whole clip per undo step: the clip is small data.
///
/// The Beef added these as an `extension` on the runtime's own types from the editor's assembly.
/// C# has no such thing, so they are EXTENSION METHODS in the runtime's namespace: every call site
/// reads the same (`clip.CopyTo(other)`), and nothing in the runtime grew a member for the editor.
public static class PropertyAnimationClipCopy
{
    public static void CopyTo(this PropertyAnimationClip clip, PropertyAnimationClip other)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(other);

        other.Duration = clip.Duration;
        other.Tracks.Clear();
        foreach (PropertyTrack track in clip.Tracks)
        {
            PropertyTrack copy = new PropertyTrack();
            track.CopyTo(copy);
            other.Tracks.Add(copy);
        }
    }

    public static PropertyAnimationClip Clone(this PropertyAnimationClip clip)
    {
        PropertyAnimationClip copy = new PropertyAnimationClip();
        clip.CopyTo(copy);
        return copy;
    }

    public static void CopyTo(this PropertyTrack track, PropertyTrack other)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(other);

        other.Source = track.Source;
        other.Target = track.Target;
        other.PropertyPath = track.PropertyPath;
        other.Kind = track.Kind;
        for (int c = 0; c < PropertyTrack.MaxChannels; c++)
        {
            other.Channels[c].Clear();
            foreach (CurveKey key in track.Channels[c].Keys)
            {
                other.Channels[c].AddKey(key);
            }
        }

        other.QuatKeys.Clear();
        other.QuatKeys.AddRange(track.QuatKeys);
    }
}
