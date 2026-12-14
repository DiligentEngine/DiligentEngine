using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Audio;
using Diligent.Audio.Pipeline;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Engine.Audio;
using Diligent.GUI;
using Diligent.Pipeline.Importer;
using Label = Diligent.GUI.Label;
using Panel = Diligent.GUI.Panel;

namespace Diligent.Editor.Audio;

// The import window's preview of a sound file: its waveform, with Play and Stop over it and a
// playhead while it plays, and the facts the decoder gives: its length, its channels and rate, and
// its peak. The file's settings show on the waveform as the cook will apply them (the trimmed tail
// shaded, the bars normalized), and with "As imported" on, Play plays it so (louder or softer by
// Normalize, stopping where the trim cuts). The file is read, probed and reduced to its peaks as a
// task on the editor's pool; it plays through the runtime context's audio, as the clip page
// auditions (nothing plays without an engine, as in a test). The audio domain registers it for audio
// clips.

[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Reliability", "CA1001",
    Justification = "The waveform is a GUI node the tree owns, and the clip is let go with the "
        + "preview once StopReading has stopped the voice that played it.")]
public sealed class SoundFilePreview : IImportPreview
{
    /// The waveform's buckets: the pane is a few hundred pixels wide.
    private const uint PreviewPeakBuckets = 400;

    private readonly Node m_root;
    private readonly WaveformView m_waveform;

    // The tree's.
    private readonly Label m_state;
    private readonly Label m_message;
    private readonly ToolButton m_asImportedButton;

    private readonly List<string> m_facts = [];

    /// The file's settings: the window's, kept alive while this lives; null: none.
    private readonly ImportOptions? m_options;

    private readonly AuditionVoice m_voice;

    private bool m_asImported;

    /// Where the trim cuts, a fraction of its length, and the gain Normalize gives it.
    private float m_audibleFraction = 1.0f;
    private float m_normalizeGain = 1.0f;

    /// The sound, once read: what Play plays (the voice borrows it).
    private AudioClip? m_clip;

    /// Following the voice on the GUI's clock while it plays.
    private TickAction? m_follow;

    /// The read it started, cancelled as it goes.
    private TaskHandle? m_read;

    private System.Action? m_onChanged;

    /// Shows that it is reading `path` and submits the read to `tasks` (borrowed: it outlives this);
    /// `options` are the file's settings (borrowed; null: none); `audio` is what Play plays through
    /// (null: nothing plays).
    public SoundFilePreview(string path, ImportOptions? options, TaskPool tasks,
        AudioSubsystem? audio)
    {
        ArgumentNullException.ThrowIfNull(tasks);

        m_options = options;
        m_voice = new AuditionVoice(audio);

        Panel root = new Panel();
        root.AddClass("import-sound");

        Panel bar = new Panel();
        bar.AddClasses("panel-toolbar audio-bar");

        ToolButton play = Tool("Editor/Icons/play.svg", "Play it from the start");
        play.SetOnClick(() => _ = Play());

        ToolButton stop = Tool("Editor/Icons/stop.svg", "Stop");
        stop.SetOnClick(Stop);

        ToolButton asImported = Tool("Editor/Icons/speaker.svg",
            "As imported: play it as its settings will make it (normalized, trimmed)");
        asImported.IsToggle = true;
        asImported.Text = "As imported";
        asImported.ShowsText = true;
        asImported.SetOnToggled(SetAsImported);
        m_asImportedButton = asImported;

        Label state = new Label();
        state.AddClass("transport-state");
        m_state = state;

        _ = bar.AddChild(play);
        _ = bar.AddChild(stop);
        _ = bar.AddChild(asImported);
        _ = bar.AddChild(state);

        Panel stage = new Panel();
        stage.AddClass("audio-stage");
        m_waveform = new WaveformView();
        _ = stage.AddChild(m_waveform);

        Label message = new Label();
        message.AddClasses("state-text import-sound-message");
        m_message = message;

        _ = root.AddChild(bar);
        _ = root.AddChild(stage);
        _ = root.AddChild(message);
        m_root = root;

        Audition.ShowTransportState(m_state, "stopped", "Stopped");
        m_message.Text = string.Create(CultureInfo.InvariantCulture,
            $"Reading {ImportPaths.FileNameOf(path)}...");

        // What the worker reads, for the main thread to show: nothing else touches it until it is
        // back. A plain object shared between the two halves of one task, where the Beef counted
        // its references because each half owned one.
        Decoded decoded = new Decoded();
        m_read = tasks.Submit(string.Create(CultureInfo.InvariantCulture,
                $"Reading {ImportPaths.FileNameOf(path)}"),

            // On the worker: only the file and `decoded`.
            context =>
            {
                Decode(path, decoded);

                // Show says when it did not decode.
                return Result.Ok;
            },

            // On the main thread, and only while this preview lives (it cancels its task as it
            // goes).
            status => Show(decoded));
    }

    public Node View => m_root;

    public IReadOnlyList<string> Facts => m_facts;

    public bool AsImported => m_asImported;

    // For tests.
    public WaveformView Waveform => m_waveform;

    public bool HasSound => m_clip != null;

    public string State => (m_state != null) ? m_state.Text : string.Empty;

    /// A sound's peak (0 to 1) as the facts say it: "Peak -3.1 dB"; "Silent" for none.
    public static string PeakText(float peak) => (peak <= 0.0f)
        ? "Silent"
        : string.Create(CultureInfo.InvariantCulture,
            $"Peak {20.0f * System.MathF.Log10(peak):F1} dB");

    public void SetOnChanged(System.Action? onChanged) => m_onChanged = onChanged;

    public void OnSettingsChanged() => ShowSettings();

    /// What the Beef's destructor did: the read no longer shows into a preview that has gone, and
    /// the voice stops before the clip it plays is let go.
    public void StopReading()
    {
        m_read?.Cancel();
        m_read = null;
        StopFollowing();
        m_voice.Stop();
    }

    /// Plays the sound from its start, the playhead following it; false when nothing plays.
    public bool Play()
    {
        Stop();
        if (m_clip == null)
        {
            return false;
        }

        // Normalize, heard.
        m_clip.Gain = m_asImported ? ImportedGain() : 1.0f;
        if (!m_voice.Start(m_clip, new AudioPlayParams()))
        {
            Audition.ShowTransportState(m_state, "faulted", m_voice.HasEngine
                ? "No voice: the audio engine did not start one"
                : "No audio engine");
            return false;
        }

        Audition.ShowTransportState(m_state, "playing", "Playing");
        m_follow = new TickAction(elapsed => Follow());
        m_root.RunAction(m_follow);
        return true;
    }

    public void Stop()
    {
        StopFollowing();
        m_voice.Stop();
        m_waveform.SetPlayhead(-1.0f);
        Audition.ShowTransportState(m_state, "stopped", "Stopped");
    }

    /// Whether Play plays the sound as the settings will make it.
    public void SetAsImported(bool asImported)
    {
        m_asImported = asImported;
        if ((m_asImportedButton != null) && (m_asImportedButton.Checked != asImported))
        {
            m_asImportedButton.Checked = asImported;
        }
    }

    /// "Mono, 44100 Hz".
    private static string ChannelsText(AudioClipMetadata metadata)
    {
        string channels = metadata.Channels switch
        {
            1 => "Mono",
            2 => "Stereo",
            _ => string.Create(CultureInfo.InvariantCulture,
                $"{metadata.Channels} channels"),
        };

        return string.Create(CultureInfo.InvariantCulture,
            $"{channels}, {metadata.SampleRate} Hz");
    }

    /// On the worker: the file at `file` read, probed and reduced to its peaks, into `decoded`.
    private static void Decode(string file, Decoded decoded)
    {
        if (FileSystem.ReadFile(file, decoded.Bytes).IsError)
        {
            return;
        }

        byte[] bytes = [.. decoded.Bytes];
        if (!AudioCodec.Probe(bytes, out AudioClipMetadata metadata))
        {
            return;
        }

        decoded.Metadata = metadata;
        _ = AudioCodec.BuildWaveformPeaks(bytes, PreviewPeakBuckets, decoded.Peaks);

        // Where the trim cuts and how loud its peak is, as the cook counts them.
        List<short> samples = [];
        if (AudioCodec.DecodeToPcm16(bytes, 0, samples, out AudioClipMetadata pcm))
        {
            short[] decodedSamples = [.. samples];
            decoded.AudibleFrames = AudioEdits.AudibleFrames(decodedSamples, pcm.Channels,
                pcm.SampleRate);
            decoded.Peak = AudioEdits.Peak(decodedSamples);
        }

        decoded.Ok = true;
    }

    /// A tool button of `icon`, said by `tooltip`.
    private static ToolButton Tool(string icon, string tooltip)
    {
        ToolButton button = new ToolButton
        {
            Icon = icon,
            Tooltip = tooltip,
        };

        return button;
    }

    /// On the main thread: the read's result shown, or why there is none; the window told.
    private void Show(Decoded decoded)
    {
        if (!decoded.Ok)
        {
            m_message.Text = "This file did not decode as a sound.";
        }
        else
        {
            AudioClipMetadata metadata = decoded.Metadata;
            float peak = 0.0f;
            foreach (float bucket in decoded.Peaks)
            {
                peak = System.Math.Max(peak, bucket);
            }

            m_facts.Add(string.Create(CultureInfo.InvariantCulture,
                $"{metadata.DurationSeconds:F2} s"));
            m_facts.Add(ChannelsText(metadata));
            if (decoded.Peaks.Count != 0)
            {
                m_facts.Add(PeakText(peak));
            }

            m_waveform.SetPeaks([.. decoded.Peaks]);

            m_clip = new AudioClip
            {
                Channels = metadata.Channels,
                SampleRate = metadata.SampleRate,
                FrameCount = metadata.FrameCount,
                DurationSeconds = metadata.DurationSeconds,
            };

            m_clip.EncodedData.AddRange(decoded.Bytes);
            m_audibleFraction = ((metadata.FrameCount > 0) && (decoded.AudibleFrames > 0))
                ? System.Math.Min((float)(decoded.AudibleFrames / (double)metadata.FrameCount),
                    1.0f)
                : 1.0f;
            m_normalizeGain = (decoded.Peak > 0)
                ? AudioEdits.NormalizeTarget / decoded.Peak
                : 1.0f;
            m_message.Text = string.Empty;
            m_message.Displayed = false;
            ShowSettings();
        }

        m_onChanged?.Invoke();
    }

    /// On the GUI's clock while it plays: the playhead and the state follow the voice; false once it
    /// ends, which ends the following.
    private bool Follow()
    {
        bool playing = m_voice.Poll(out float cursor) && (m_clip != null)
            && (m_clip.DurationSeconds > 0.0f);
        if (playing && m_asImported && (cursor >= (ImportedEnd() * m_clip!.DurationSeconds)))
        {
            // The trim cuts it here.
            m_voice.Stop();
            playing = false;
        }

        if (!playing)
        {
            m_waveform.SetPlayhead(-1.0f);
            Audition.ShowTransportState(m_state, "stopped", "Stopped");
            return false;
        }

        m_waveform.SetPlayhead(System.Math.Min(cursor / m_clip!.DurationSeconds, 1.0f));
        Audition.ShowTransportState(m_state, "playing",
            string.Create(CultureInfo.InvariantCulture, $"Playing {cursor:F1} s"));
        return true;
    }

    /// The gain Normalize gives it; 1 when the setting is off or there are no settings.
    private float ImportedGain() =>
        ((m_options is AudioImportOptions settings) && settings.Normalize)
            ? m_normalizeGain
            : 1.0f;

    /// Where the trim cuts, a fraction of its length; 1 when the setting is off or there are none.
    private float ImportedEnd() =>
        ((m_options is AudioImportOptions settings) && settings.TrimTrailingSilence)
            ? m_audibleFraction
            : 1.0f;

    /// The settings on the waveform: the trimmed tail shaded, the bars normalized.
    private void ShowSettings()
    {
        m_waveform.SetGain(ImportedGain());
        m_waveform.SetCutFrom(ImportedEnd());
    }

    private void StopFollowing()
    {
        if (m_follow == null)
        {
            return;
        }

        m_follow.Stop();
        m_follow = null;
    }

    /// What the worker reads, for the main thread to show: nothing else touches it until it is back.
    private sealed class Decoded
    {
        internal List<byte> Bytes { get; } = [];

        internal AudioClipMetadata Metadata { get; set; }

        internal List<float> Peaks { get; } = [];

        /// What the trim keeps.
        internal int AudibleFrames { get; set; }

        /// The loudest sample, of 32767.
        internal int Peak { get; set; }

        internal bool Ok { get; set; }
    }
}

/// Previews the sound files an importer lists by one asset type; it plays through the audio of the
/// host its page services name when it makes a preview.
public sealed class SoundFilePreviewFactory : IImportPreviewFactory
{
    private readonly Type m_type;

    /// Borrowed: the editor's (or a test's), which outlives it; null: nothing plays.
    private readonly AssetPageServicesSource? m_services;

    public SoundFilePreviewFactory(Type type, AssetPageServicesSource? services)
    {
        m_type = type;
        m_services = services;
    }

    public Type AssetType => m_type;

    public IImportPreview? Create(ImportPreviewSource file, TaskPool tasks)
    {
        AudioSubsystem? audio = null;
        if (m_services != null)
        {
            AssetPageServices services = m_services.Make();
            audio = services.Host?.Subsystems.GetSubsystem<AudioSubsystem>();
        }

        return new SoundFilePreview(file.Path, file.Options, tasks, audio);
    }
}
