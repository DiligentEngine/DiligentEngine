using System;
using System.Collections.Generic;

namespace Diligent.Sprites;

/// Which frame a clip shows at a time from its start, and which of its events a stretch of play
/// passes. Pure, so an animator, an editor's preview and a test agree.
public static class SpriteClipClock
{
    /// The frame, from nought, the clip shows `time` seconds in: round and round for a looping
    /// clip, and held on its last for one played once, which has `outEnded` from its duration on.
    /// Minus one for a clip with no frames.
    public static int FrameAt(SpriteClip clip, float time, out bool outEnded)
    {
        ArgumentNullException.ThrowIfNull(clip);

        outEnded = false;
        int count = clip.Frames.Count;
        if (count == 0)
        {
            outEnded = !clip.Loop;
            return -1;
        }

        if (clip.SecondsPerFrame <= 0.0f)
        {
            outEnded = !clip.Loop;
            return clip.Loop ? 0 : count - 1;
        }

        long step = (long)MathF.Floor(Math.Max(time, 0.0f) / clip.SecondsPerFrame);
        if (clip.Loop)
        {
            return (int)(step % count);
        }

        if (step >= count)
        {
            outEnded = true;
            return count - 1;
        }

        return (int)step;
    }

    /// Adds to `outEvents` the clip's events whose frames come on screen in [from, to): a frame's
    /// event at its start, so the first stretch from nought raises the first frame's, and each
    /// pass of a looping clip raises its events again.
    public static void EventsBetween(SpriteClip clip, float from, float to,
        List<SpriteClipEvent> outEvents)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(outEvents);

        float frameTime = clip.SecondsPerFrame;
        int count = clip.Frames.Count;
        if ((clip.Events.Count == 0) || (count == 0) || (frameTime <= 0.0f) || (to <= from))
        {
            return;
        }

        from = Math.Max(from, 0.0f);
        float duration = count * frameTime;
        long firstPass = (long)MathF.Floor(from / duration);
        long lastPass = clip.Loop ? (long)MathF.Floor(to / duration) : 0;
        for (long pass = firstPass; pass <= lastPass; pass++)
        {
            foreach (SpriteClipEvent clipEvent in clip.Events)
            {
                if ((clipEvent.Frame < 0) || (clipEvent.Frame >= count))
                {
                    continue;
                }

                float at = (pass * duration) + (clipEvent.Frame * frameTime);
                if ((at >= from) && (at < to))
                {
                    outEvents.Add(clipEvent);
                }
            }
        }
    }
}
