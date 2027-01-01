using System;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Resource;
using Diligent.Run;
using static Diligent.Core.Math;

namespace Diligent.Engine.Audio;

/// `Audio`: the run's music and one shots, by asset id, and the buses. The subsystem's own
/// (AudioSubsystem makes and offers them): one on the application's services, and one per run, among
/// the run's services, which its own code finds first.
///
/// One per run: a run's own carries the run, so what it plays goes into the run (the run's stop,
/// pause and mute reach it) and its bus volumes are the run's own (a game's options sliders never
/// move the editor's buses or another run's). One with no run plays outside every run, on the
/// engine's buses.
///
/// WHY THIS TYPE STILL EXISTS, now that nothing scripts. The Beef declared it
/// `[ServiceFacade("Audio")]` with every member `[Scriptable]`, and a facade whose only job was to
/// present a scriptable surface would go with the scripting (decision 35). This one BINDS CONTEXT:
/// it carries the run and the resource manager, so a game plays a clip by asset id and the voice
/// lands in its own run's group. Without it every call would read
/// `audio.PlayOneShot(clip, bus, audio.RunGroupFor(myRun))` with the game resolving the id itself.
public sealed class RunAudio
{
    /// BORROWED: the subsystem. The resources come through a getter, read per call, since an
    /// application's manager may be handed over after this is made.
    private readonly AudioSubsystem? m_audio;

    private readonly Func<ResourceManager?>? m_resources;

    /// BORROWED: the run this plays into; null is outside every run.
    private readonly IRun? m_run;

    public RunAudio(AudioSubsystem? audio, Func<ResourceManager?>? resources,
        IRun? run = null)
    {
        m_audio = audio;
        m_resources = resources;
        m_run = run;
    }

    private ResourceManager? Resources => m_resources?.Invoke();

    private AudioEngine? Engine => m_audio?.Engine;

    /// The run's group, made on first use; nought outside a run.
    private ulong RunGroup =>
        ((m_audio != null) && (m_run != null)) ? m_audio.RunGroupFor(m_run) : 0;

    /// A clip once, on a bus; an invalid voice when the clip did not resolve.
    public VoiceHandle PlayOneShot(Guid clip, AudioBus bus = AudioBus.Effects,
        float volume = 1.0f, float pitch = 1.0f)
    {
        Proxy<AudioClip> resolved = Clip(clip);
        return ((resolved.Get != null) && (m_audio != null))
            ? Held(m_audio.PlayOneShot(resolved.Get, bus, volume, pitch, RunGroup),
                resolved.Handle)
            : default;
    }

    public VoiceHandle PlayOneShot3D(Guid clip, Float3 position)
    {
        Proxy<AudioClip> resolved = Clip(clip);
        AudioPlayParams parameters = new AudioPlayParams
        {
            RunGroup = RunGroup,
        };
        return ((resolved.Get != null) && (m_audio != null))
            ? Held(m_audio.PlayOneShot3D(resolved.Get, position, parameters), resolved.Handle)
            : default;
    }

    public VoiceHandle PlayCue(Guid cue, AudioBus bus = AudioBus.Effects)
    {
        Proxy<SoundCue> resolved = Cue(cue);
        return ((resolved.Get != null) && (m_audio != null))
            ? Held(m_audio.PlayCueOneShot(resolved.Get, bus, RunGroup), resolved.Handle)
            : default;
    }

    public VoiceHandle PlayCue3D(Guid cue, Float3 position)
    {
        Proxy<SoundCue> resolved = Cue(cue);
        AudioPlayParams parameters = new AudioPlayParams
        {
            RunGroup = RunGroup,
        };
        return ((resolved.Get != null) && (m_audio != null))
            ? Held(m_audio.PlayCueOneShot3D(resolved.Get, position, parameters), resolved.Handle)
            : default;
    }

    /// The music track, cross faded from the run's last.
    public VoiceHandle PlayMusic(Guid clip, float crossFadeSeconds = 1.0f, float volume = 1.0f)
    {
        Proxy<AudioClip> resolved = Clip(clip);
        return ((resolved.Get != null) && (m_audio != null))
            ? Held(m_audio.PlayMusic(resolved.Get, crossFadeSeconds, volume, RunGroup),
                resolved.Handle)
            : default;
    }

    /// The run's music, faded out.
    public void StopMusic(float fadeSeconds = 1.0f) => m_audio?.StopMusic(fadeSeconds, RunGroup);

    // ---- by content path: the asset as the project names it ("Audio/Jump") ----
    // A path resolves by type: a clip plays, a cue resolves one weighted variant. One that names
    // nothing playable gives an invalid voice; a caller never faults over content.

    public VoiceHandle PlayOneShotPath(string path, AudioBus bus = AudioBus.Effects) =>
        ((m_audio != null) && (Resources != null))
            ? m_audio.PlayOneShotByPath(Resources, path, bus, RunGroup)
            : default;

    public VoiceHandle PlayOneShot3DPath(string path, Float3 position) =>
        ((m_audio != null) && (Resources != null))
            ? m_audio.PlayOneShot3DByPath(Resources, path, position, RunGroup)
            : default;

    public VoiceHandle PlayCuePath(string path, AudioBus bus = AudioBus.Effects) =>
        ((m_audio != null) && (Resources != null))
            ? m_audio.PlayCueByPath(Resources, path, bus, RunGroup)
            : default;

    /// The music track by path, cross faded from the run's last.
    public VoiceHandle PlayMusicPath(string path, float crossFadeSeconds = 1.0f) =>
        ((m_audio != null) && (Resources != null))
            ? m_audio.PlayMusicByPath(Resources, path, Max(crossFadeSeconds, 0.0f), RunGroup)
            : default;

    // ---- a playing voice: what a game changes while it plays (its music's speed) ----

    /// The run's music voice, invalid when none is playing.
    public VoiceHandle MusicVoice() => (Engine != null) ? Engine.MusicVoice(RunGroup) : default;

    public bool IsVoicePlaying(VoiceHandle voice) =>
        (Engine != null) && Engine.IsPlaying(voice);

    /// Stops a voice, fading out over `fadeSeconds` (at least the click free window).
    public void StopVoice(VoiceHandle voice, float fadeSeconds = 0.0f) =>
        Engine?.Stop(voice, fadeSeconds);

    public void SetVoicePaused(VoiceHandle voice, bool paused) =>
        Engine?.SetPaused(voice, paused);

    /// Moves a voice's playhead to `seconds` into its clip (a cutscene keeping its sound on its
    /// timeline, a track resumed where it was left).
    public void SeekVoice(VoiceHandle voice, float seconds) =>
        Engine?.SeekVoice(voice, seconds);

    /// Where a voice's playhead is, in seconds into its clip; 0 for a voice that is gone.
    public float VoicePosition(VoiceHandle voice) =>
        ((Engine != null) && Engine.GetVoiceStatus(voice, out VoiceStatus status))
            ? status.CursorSeconds
            : 0.0f;

    /// A clip's length in seconds; 0 when the id names no clip, or one not loaded yet.
    public float ClipDuration(Guid clip) => Clip(clip).Get?.DurationSeconds ?? 0.0f;

    /// The volume at once, or eased there over `seconds`.
    public void SetVoiceVolume(VoiceHandle voice, float volume, float seconds = 0.0f) =>
        Engine?.SetVoiceVolume(voice, volume, seconds);

    /// The pitch, the playback rate (tempo and pitch together: 1.2 plays twenty percent faster and
    /// higher), at once or eased there over `seconds`.
    public void SetVoicePitch(VoiceHandle voice, float pitch, float seconds = 0.0f) =>
        Engine?.SetVoicePitch(voice, pitch, seconds);

    /// A fixed bus's volume: the run's own in a run, the engine's outside one.
    public void SetBusVolume(AudioBus bus, float volume)
    {
        AudioEngine? engine = Engine;
        if (engine == null)
        {
            return;
        }

        float clamped = Clamp(volume, 0.0f, 4.0f);
        ulong run = RunGroup;
        if (run != 0)
        {
            engine.SetRunBusVolume(run, bus, clamped);
        }
        else
        {
            engine.SetBusVolume(bus, clamped);
        }
    }

    public float BusVolume(AudioBus bus)
    {
        AudioEngine? engine = Engine;
        if (engine == null)
        {
            return 1.0f;
        }

        ulong run = RunGroup;
        return (run != 0) ? engine.RunBusVolume(run, bus) : engine.BusVolume(bus);
    }

    public void SetBusMuted(AudioBus bus, bool muted)
    {
        AudioEngine? engine = Engine;
        if (engine == null)
        {
            return;
        }

        ulong run = RunGroup;
        if (run != 0)
        {
            engine.SetRunBusMuted(run, bus, muted);
        }
        else
        {
            engine.SetBusMuted(bus, muted);
        }
    }

    public bool BusMuted(AudioBus bus)
    {
        AudioEngine? engine = Engine;
        if (engine == null)
        {
            return false;
        }

        ulong run = RunGroup;
        return (run != 0) ? engine.RunBusMuted(run, bus) : engine.BusMuted(bus);
    }

    /// A bus's volume by name: the four fixed names (master, effects, music, ui, any case) first,
    /// then the applied layout's named buses; the run's own in a run, the bus's outside one. An
    /// unknown name changes nothing.
    public void SetNamedBusVolume(string name, float volume)
    {
        AudioEngine? engine = Engine;
        if (engine == null)
        {
            return;
        }

        float clamped = Clamp(volume, 0.0f, 4.0f);
        if (AudioBusNames.TryParse(name, out AudioBus fixedBus))
        {
            SetBusVolume(fixedBus, clamped);
            return;
        }

        ulong run = RunGroup;
        if (run != 0)
        {
            engine.SetRunNamedBusVolume(run, name, clamped);
        }
        else
        {
            engine.SetNamedBusVolume(name, clamped);
        }
    }

    public float NamedBusVolume(string name)
    {
        AudioEngine? engine = Engine;
        if (engine == null)
        {
            return 1.0f;
        }

        if (AudioBusNames.TryParse(name, out AudioBus fixedBus))
        {
            return BusVolume(fixedBus);
        }

        ulong run = RunGroup;
        if (run != 0)
        {
            return engine.RunNamedBusVolume(run, name);
        }

        // An unknown bus reads as untouched, full volume, not silent.
        return engine.HasNamedBus(name) ? engine.NamedBusVolume(name) : 1.0f;
    }

    public void SetNamedBusMuted(string name, bool muted)
    {
        AudioEngine? engine = Engine;
        if (engine == null)
        {
            return;
        }

        if (AudioBusNames.TryParse(name, out AudioBus fixedBus))
        {
            SetBusMuted(fixedBus, muted);
            return;
        }

        ulong run = RunGroup;
        if (run != 0)
        {
            engine.SetRunNamedBusMuted(run, name, muted);
        }
        else
        {
            engine.SetNamedBusMuted(name, muted);
        }
    }

    public bool NamedBusMuted(string name)
    {
        AudioEngine? engine = Engine;
        if (engine == null)
        {
            return false;
        }

        if (AudioBusNames.TryParse(name, out AudioBus fixedBus))
        {
            return BusMuted(fixedBus);
        }

        ulong run = RunGroup;
        return (run != 0) ? engine.RunNamedBusMuted(run, name) : engine.NamedBusMuted(name);
    }

    private Proxy<AudioClip> Clip(Guid id)
    {
        ResourceManager? resources = Resources;
        return ((resources != null) && (id != Guid.Empty))
            ? resources.Bind<AudioClip>(id)
            : default;
    }

    private Proxy<SoundCue> Cue(Guid id)
    {
        ResourceManager? resources = Resources;
        return ((resources != null) && (id != Guid.Empty))
            ? resources.Bind<SoundCue>(id)
            : default;
    }

    /// A voice played by id: what it plays stays loaded while it does (nothing else holds it).
    private VoiceHandle Held(VoiceHandle voice, ResourceHandle? handle)
    {
        m_audio?.HoldWhilePlaying(voice, handle);
        return voice;
    }
}
