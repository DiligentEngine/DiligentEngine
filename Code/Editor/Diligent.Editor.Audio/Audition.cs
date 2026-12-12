using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Audio.Pipeline;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Audio;
using Diligent.GUI;

namespace Diligent.Editor.Audio;

// What the audio pages audition with: a clip read from its asset's source file, as the cook reads
// it, and one voice played through the RUNTIME context's AudioSubsystem (the game's engine, buses
// and voice pool, so what is heard is what the game plays). A clip page plays its clip; a cue page
// plays the variant the runtime's resolver picks. Either way one voice at a time: playing again
// stops the last.

public static class Audition
{
    /// The clip `asset` names, read from its source file under `project` (its options applied:
    /// gain, loop); null when the file is missing or does not decode. `outMetadata` gets what the
    /// probe read.
    public static AudioClip? ReadClip(EditorProject? project, AudioClipAsset? asset,
        out AudioClipMetadata outMetadata)
    {
        outMetadata = default;
        if ((project == null) || (asset == null) || asset.FileName.IsEmpty)
        {
            return null;
        }

        string path = project.SourceFile(asset.FileName.Value);
        List<byte> bytes = [];
        if (FileSystem.ReadFile(path, bytes).IsError)
        {
            return null;
        }

        if (!AudioCodec.Probe([.. bytes], out outMetadata))
        {
            return null;
        }

        AudioClip clip = new AudioClip
        {
            Channels = outMetadata.Channels,
            SampleRate = outMetadata.SampleRate,
            FrameCount = outMetadata.FrameCount,
            DurationSeconds = outMetadata.DurationSeconds,
            Gain = asset.Gain,
            Loop = asset.Loop,
            LoopStartFrame = asset.LoopStartFrame,
            LoopEndFrame = asset.LoopEndFrame,
        };

        clip.EncodedData.AddRange(bytes);
        return clip;
    }

    /// A transport's state beside it (`label`, the kit's transport-state): its class (stopped,
    /// playing, paused, faulted) the only one of them it has, and `text`.
    public static void ShowTransportState(Label? label, string state, string text)
    {
        if (label == null)
        {
            return;
        }

        foreach (string name in (string[])["stopped", "playing", "paused", "faulted"])
        {
            label.RemoveClass(name);
        }

        label.AddClass(state);
        label.Text = text;
    }
}

/// One audition voice through the runtime's audio engine (none without an engine: a test, a
/// headless host).
public sealed class AuditionVoice
{
    /// The runtime context's; null without one.
    private readonly AudioSubsystem? m_audio;

    /// An engine of its own (a test's); null: the subsystem's.
    private readonly AudioEngine? m_engine;

    private VoiceHandle m_voice;
    private bool m_paused;
    private float m_volume = 1.0f;

    /// Through the runtime context's audio (null: none).
    public AuditionVoice(AudioSubsystem? audio) => m_audio = audio;

    /// Through `engine`, borrowed (a test's headless one).
    public AuditionVoice(AudioEngine engine) => m_engine = engine;

    /// Whether there is an engine to play through.
    public bool HasEngine => Engine != null;

    public bool IsActive => m_voice.IsValid;

    public bool IsPaused => m_voice.IsValid && m_paused;

    public bool IsPlaying => m_voice.IsValid && !m_paused;

    /// The voice's volume, 0 to 1, this voice only.
    public float Volume => m_volume;

    private AudioEngine? Engine => m_engine ?? m_audio?.Engine;

    /// Plays `clip` (borrowed: it outlives the voice) from its start, the last voice stopped
    /// first; false when no voice started.
    public bool Start(AudioClip? clip, AudioPlayParams parameters)
    {
        Stop();

        AudioEngine? engine = Engine;
        if ((engine == null) || (clip == null))
        {
            return false;
        }

        AudioPlayParams played = parameters;

        // A quick play again starts again, never merges.
        played.AllowDedupe = false;
        m_voice = engine.Play(clip, played);
        if (m_voice.IsValid)
        {
            engine.SetVoiceVolume(m_voice, m_volume);
        }

        m_paused = false;
        return m_voice.IsValid;
    }

    public void SetPaused(bool paused)
    {
        AudioEngine? engine = Engine;
        if (!m_voice.IsValid || (paused == m_paused) || (engine == null))
        {
            return;
        }

        m_paused = paused;
        engine.SetPaused(m_voice, paused);
    }

    public void Stop()
    {
        AudioEngine? engine = Engine;
        if (m_voice.IsValid && (engine != null))
        {
            engine.Stop(m_voice);
        }

        m_voice = default;
        m_paused = false;
    }

    /// The voice's volume, 0 to 1, this voice only; heard at once while it plays.
    public void SetVolume(float volume)
    {
        m_volume = System.Math.Clamp(volume, 0.0f, 1.0f);

        AudioEngine? engine = Engine;
        if (m_voice.IsValid && (engine != null))
        {
            engine.SetVoiceVolume(m_voice, m_volume);
        }
    }

    /// Once a frame: where the voice is in its clip (seconds, the voice's own cursor: pitch and
    /// loop wraps honoured); false when it finished or was taken (it is let go). A paused voice is
    /// still the audition: the engine keeps it, and Play resumes it.
    public bool Poll(out float outCursorSeconds)
    {
        outCursorSeconds = 0.0f;

        AudioEngine? engine = Engine;
        if (!m_voice.IsValid || (engine == null))
        {
            return false;
        }

        if (!engine.GetVoiceStatus(m_voice, out VoiceStatus status)
            || (!status.Paused && !status.Playing))
        {
            m_voice = default;
            m_paused = false;
            return false;
        }

        outCursorSeconds = status.CursorSeconds;
        return true;
    }
}
