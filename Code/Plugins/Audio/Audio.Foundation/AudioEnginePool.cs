using System.Runtime.CompilerServices;
using Diligent.Core;

using static Diligent.Core.Math;

namespace Diligent.Audio;

/// The fixed voice pool: resolving a handle, stealing, reaping and the distance filter.
public sealed unsafe partial class AudioEngine
{
    /// The stolen tails still fading. They are unaddressable and bounded.
    public int DyingVoiceCount => m_dyingVoices.Count;

    /// The ADDRESSABLE voices: the slots a live generation owns. A stolen voice leaves this count
    /// the instant it is stolen, its handle dying then, even though its tail is still mixing for a
    /// few milliseconds.
    public int ActiveVoiceCount
    {
        get
        {
            int count = 0;
            foreach (VoiceSlot slot in m_voices)
            {
                if (slot.State != VoiceState.Free)
                {
                    count++;
                }
            }

            return count;
        }
    }

    private ulong FadeMilliseconds =>
        (ulong)(((m_settings.StopFadeSeconds > 0.0f) ? m_settings.StopFadeSeconds : 0.0f)
            * 1000.0f + 0.5f);

    private ulong StealFadeMilliseconds =>
        (ulong)(((m_settings.StealFadeSeconds > 0.0f) ? m_settings.StealFadeSeconds : 0.0f)
            * 1000.0f + 0.5f);

    /// Whether `clip` played now would find a free voice (in its pool: the streamed one for a
    /// streamed clip), taking no other voice's.
    public bool HasFreeVoiceFor(AudioClip? clip) => (clip is not null) && HasFreeSlot(clip.Stream);

    /// Whether the in-memory pool (or the streamed one) has a free voice.
    public bool HasFreeVoice(bool streamPool = false) => HasFreeSlot(streamPool);

    /// Through the pool, which is what tells a playing voice from one stopped or stolen since, or
    /// another engine's.
    private VoiceSlot? Resolve(VoiceHandle handle)
    {
        ref uint index = ref m_handles.Get(new Handle<VoiceTag>(handle.Index, handle.Generation));
        if (Unsafe.IsNullRef(ref index))
        {
            return null;
        }

        VoiceSlot slot = m_voices[(int)index];
        return (slot.State != VoiceState.Free) ? slot : null;
    }

    /// The squared distance to the listener, which is all an ordering needs.
    private float DistanceToListener(VoiceSlot slot)
    {
        if (!slot.Spatial)
        {
            return 0.0f;
        }

        Float3 delta = slot.Position - m_listenerPosition;
        return Dot(delta, delta);
    }

    /// Whether `candidate` goes before `held` among voices of one priority: the farther from the
    /// listener, else the older (2D voices are all at distance 0: the oldest goes, not the first
    /// slot, which is the voice just started there).
    private bool StealsBefore(VoiceSlot candidate, VoiceSlot held)
    {
        float a = DistanceToListener(candidate);
        float b = DistanceToListener(held);
        return (a != b) ? (a > b) : (candidate.Started < held.Started);
    }

    /// Whether a pool has a free slot: a voice played now would take no other's.
    private bool HasFreeSlot(bool streamPool)
    {
        int first = streamPool ? (int)m_voiceCount : 0;
        int last = streamPool ? (int)(m_voiceCount + m_streamVoiceCount) : (int)m_voiceCount;
        for (int i = first; (i < last) && (i < m_voices.Count); i++)
        {
            if (m_voices[i].State == VoiceState.Free)
            {
                return true;
            }
        }

        return false;
    }

    /// A free slot, else the lowest priority strictly below the newcomer, else the FARTHEST (then
    /// oldest) voice of equal priority. Negative when nothing may be taken.
    ///
    /// Distance breaks a tie because the farthest of several equally important sounds is the one
    /// whose loss is least audible.
    private int AcquireSlot(bool streamPool, byte priority)
    {
        int first = streamPool ? (int)m_voiceCount : 0;
        int last = streamPool ? (int)(m_voiceCount + m_streamVoiceCount) : (int)m_voiceCount;

        for (int i = first; i < last; i++)
        {
            if (m_voices[i].State == VoiceState.Free)
            {
                return i;
            }
        }

        int victim = -1;
        byte victimPriority = priority;
        for (int i = first; i < last; i++)
        {
            if ((m_voices[i].Priority < victimPriority)
                || ((victim >= 0) && (m_voices[i].Priority == victimPriority)
                    && StealsBefore(m_voices[i], m_voices[victim])))
            {
                victim = i;
                victimPriority = m_voices[i].Priority;
            }
        }

        if (victim < 0)
        {
            // Nothing below it, so the farthest of EQUAL priority.
            for (int i = first; i < last; i++)
            {
                if (m_voices[i].Priority != priority)
                {
                    continue;
                }

                if ((victim < 0) || StealsBefore(m_voices[i], m_voices[victim]))
                {
                    victim = i;
                }
            }
        }

        if (victim >= 0)
        {
            StealSlot(m_voices[victim]);
            return victim;
        }

        return -1;
    }

    /// The victim's handle dies NOW and its slot is reused at once, but its sound fades on the
    /// dying list rather than clicking off. A silent victim releases immediately: there is nothing
    /// audible to protect.
    private void StealSlot(VoiceSlot slot)
    {
        if (!slot.Voice.IsValid || (slot.State == VoiceState.Paused)
            || (m_settings.DyingVoiceCapacity == 0))
        {
            ReleaseSlot(slot);
            return;
        }

        while (m_dyingVoices.Count >= (int)m_settings.DyingVoiceCapacity)
        {
            ReapDyingVoice(0);
        }

        m_output!.StopNode(slot.Voice, StealFadeMilliseconds);

        DyingVoice dying = new DyingVoice
        {
            Voice = slot.Voice,
            Lowpass = slot.LowpassNode,
            Splitter = slot.SplitterNode,
            Stream = slot.Stream,
            Clip = slot.Clip,
        };
        m_dyingVoices.Add(dying);

        // The chain HANDS OVER whole: the slot keeps none of it.
        slot.Voice = new AudioNodeId();
        slot.LowpassNode = new AudioNodeId();
        slot.SplitterNode = new AudioNodeId();
        slot.Stream = null;
        ClearSlot(slot);
    }

    private void ReapDyingVoice(int index)
    {
        DyingVoice dying = m_dyingVoices[index];

        // The voice first: once it is gone nothing reads its stream or feeds its filters.
        FreeNode(dying.Voice);
        FreeNode(dying.Lowpass);
        FreeNode(dying.Splitter);
        RetireStream(dying.Stream);
        dying.Voice = new AudioNodeId();
        dying.Lowpass = new AudioNodeId();
        dying.Splitter = new AudioNodeId();
        dying.Stream = null;

        m_dyingVoices.RemoveAt(index);
    }

    private void ReleaseSlot(VoiceSlot slot)
    {
        // The voice first: once it is gone nothing reads its stream or feeds its filters.
        FreeNode(slot.Voice);
        FreeNode(slot.LowpassNode);
        FreeNode(slot.SplitterNode);
        RetireStream(slot.Stream);
        slot.Voice = new AudioNodeId();
        slot.LowpassNode = new AudioNodeId();
        slot.SplitterNode = new AudioNodeId();
        slot.Stream = null;
        ClearSlot(slot);
    }

    // ==================== streams: decoded ahead of the voice ====================

    /// Decodes ahead for <paramref name="stream"/> if it wants it and no fill runs on it: as a job
    /// where the global job system has workers, else here.
    private static void ScheduleFill(EngineStream stream)
    {
        if (stream.Filling || !stream.Stream.WantsFill)
        {
            return;
        }

        JobSystem? jobs = GlobalJobSystem.Current;
        if ((jobs is not null) && (jobs.WorkerCount > 0))
        {
            FinishFill(stream);
            stream.Fill = new Counter(1);
            jobs.Submit(stream.FillWork, stream.Fill);
            return;
        }

        stream.Stream.Fill();
    }

    /// Waits for the stream's fill job, if any, to be done and lets go of its counter.
    private static void FinishFill(EngineStream stream)
    {
        if (stream.Fill is null)
        {
            return;
        }

        // A counter at nought is done; the wait runs the job here while it has not started.
        GlobalJobSystem.Current?.Wait(stream.Fill);
        stream.Fill = null;
    }

    /// After its voice is gone (nothing reads it any more): disposed now, or once its fill is
    /// done. The caller forgets it.
    private void RetireStream(EngineStream? stream)
    {
        if (stream is null)
        {
            return;
        }

        if (stream.Filling)
        {
            m_retiredStreams.Add(stream);
        }
        else
        {
            FinishFill(stream);
            stream.Dispose();
        }
    }

    /// Frees the slot and its handle, which is what makes every copy of the handle to what was
    /// there answer no from now on.
    private void ClearSlot(VoiceSlot slot)
    {
        slot.LowpassFloorHz = 0.0f;
        slot.LowpassCutoffHz = 0.0f;
        slot.ReverbSend = 0.0f;
        slot.State = VoiceState.Free;
        slot.Clip = null;
        slot.SceneGroup = 0;
        slot.RunGroup = 0;
        slot.CustomBusName = string.Empty;
        _ = m_handles.Free(new Handle<VoiceTag>(slot.Handle.Index, slot.Handle.Generation),
            out _);
        slot.Handle = new VoiceHandle();
    }

    /// Glides the cutoff: fully open within the near distance, falling to the voice's floor by the
    /// far one.
    ///
    /// It is only reconfigured on an AUDIBLE change, since reconfiguring a filter is not free and a
    /// voice moving a millimetre does not need one.
    private void UpdateVoiceLowpass(VoiceSlot slot)
    {
        if (!slot.LowpassNode.IsValid)
        {
            return;
        }

        Float3 delta = slot.Position - m_listenerPosition;
        float distance = Sqrt(Dot(delta, delta));
        float range = Max(slot.LowpassMaxDistance - slot.LowpassMinDistance, 0.001f);
        float t = Clamp((distance - slot.LowpassMinDistance) / range, 0.0f, 1.0f);
        float open = OpenCutoffHz;
        float cutoff = open + ((slot.LowpassFloorHz - open) * t);

        if ((slot.LowpassCutoffHz > 0.0f)
            && (Abs(cutoff - slot.LowpassCutoffHz) < (slot.LowpassCutoffHz * 0.01f)))
        {
            return;
        }

        m_output!.SetFilterCutoff(slot.LowpassNode, cutoff);
        slot.LowpassCutoffHz = cutoff;
    }
}
