using System.Runtime.CompilerServices;
using Diligent.Core;

using static Diligent.Core.Math;
using static MiniAudio.MiniAudioNative;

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
        if ((slot.Sound is null) || (slot.State == VoiceState.Paused)
            || (m_settings.DyingVoiceCapacity == 0))
        {
            ReleaseSlot(slot);
            return;
        }

        while (m_dyingVoices.Count >= (int)m_settings.DyingVoiceCapacity)
        {
            ReapDyingVoice(0);
        }

        _ = mab_sound_stop_with_fade_ms(slot.Sound, StealFadeMilliseconds);

        DyingVoice dying = new DyingVoice
        {
            Sound = slot.Sound,
            Lowpass = slot.LowpassNode,
            Splitter = slot.SplitterNode,
            Clip = slot.Clip,
        };
        m_dyingVoices.Add(dying);

        // The chain HANDS OVER whole: the slot keeps none of it.
        slot.Sound = null;
        slot.LowpassNode = null;
        slot.SplitterNode = null;
        ClearSlot(slot);
    }

    private void ReapDyingVoice(int index)
    {
        DyingVoice dying = m_dyingVoices[index];
        if (dying.Sound is not null)
        {
            mab_sound_destroy(dying.Sound);
        }

        if (dying.Lowpass is not null)
        {
            mab_lpf_node_destroy(dying.Lowpass);
        }

        if (dying.Splitter is not null)
        {
            mab_splitter_node_destroy(dying.Splitter);
        }

        m_dyingVoices.RemoveAt(index);
    }

    private void ReleaseSlot(VoiceSlot slot)
    {
        if (slot.Sound is not null)
        {
            mab_sound_destroy(slot.Sound);
            slot.Sound = null;
        }

        if (slot.LowpassNode is not null)
        {
            mab_lpf_node_destroy(slot.LowpassNode);
            slot.LowpassNode = null;
        }

        if (slot.SplitterNode is not null)
        {
            mab_splitter_node_destroy(slot.SplitterNode);
            slot.SplitterNode = null;
        }

        ClearSlot(slot);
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
        if (slot.LowpassNode is null)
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

        if (mab_lpf_node_set_cutoff(slot.LowpassNode, m_engine, cutoff, LowpassOrder) == 0)
        {
            slot.LowpassCutoffHz = cutoff;
        }
    }
}
