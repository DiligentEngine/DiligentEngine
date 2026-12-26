using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

namespace Diligent.Sprites;

/// A name a clip raises as it shows one of its frames.
[Serialized]
[Reflect]
public sealed partial class SpriteClipEvent
{
    /// The clip's frame, from nought, as it comes on screen.
    public int Frame;

    public string Name = string.Empty;

    public SpriteClipEvent()
    {
    }

    public SpriteClipEvent(int frame, string name)
    {
        Frame = frame;
        Name = name;
    }
}

/// A named run of a sheet's frames, each held for the same time, played once or round and round,
/// with events at some of its frames.
[Serialized]
[Reflect]
public sealed partial class SpriteClip
{
    public string Name = string.Empty;

    /// The sheet's frame names, in the order they play.
    public List<string> Frames = [];

    [DisplayName("Seconds per Frame")]
    public float SecondsPerFrame = 0.1f;

    public bool Loop = true;

    public List<SpriteClipEvent> Events = [];

    /// One pass through every frame.
    public float Duration => Frames.Count * System.Math.Max(SecondsPerFrame, 0.0f);

    /// The names in `frameNames` that start with `prefix` and end, before any extension, in a
    /// number, ordered by that number: walk_0, walk_1 ... walk_10 rather than as text sorts them.
    /// A name with no number after the prefix sorts first, by its text.
    public static void FramesWithPrefix(IEnumerable<string> frameNames, string prefix,
        List<string> outFrames)
    {
        ArgumentNullException.ThrowIfNull(frameNames);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(outFrames);

        List<(long Number, string Name)> found = [];
        foreach (string name in frameNames)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                found.Add((TrailingNumber(name.AsSpan(prefix.Length)), name));
            }
        }

        found.Sort((a, b) => (a.Number != b.Number)
            ? a.Number.CompareTo(b.Number)
            : string.CompareOrdinal(a.Name, b.Name));
        foreach ((long _, string name) in found)
        {
            outFrames.Add(name);
        }
    }

    /// The digits that end `rest` before its extension, minus one when there are none.
    private static long TrailingNumber(ReadOnlySpan<char> rest)
    {
        int dot = rest.LastIndexOf('.');
        ReadOnlySpan<char> stem = (dot >= 0) ? rest[..dot] : rest;
        int start = stem.Length;
        while ((start > 0) && char.IsAsciiDigit(stem[start - 1]))
        {
            start--;
        }

        return ((start < stem.Length) && long.TryParse(stem[start..], NumberStyles.None,
            CultureInfo.InvariantCulture, out long number)) ? number : -1;
    }
}
