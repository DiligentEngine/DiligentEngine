using System.Collections.Generic;
using System.Globalization;
using Diligent.Audio;
using Diligent.Audio.Pipeline;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Engine.Audio;
using Diligent.GUI;
using Diligent.Runtime.Client;

namespace Diligent.Editor.Audio;

/// The audition page of an AudioClipAsset, on the GUI from its markup (the package's
/// Data/Editor/AudioClipPage.xml). The clip's peak waveform (decoded from its source file, the
/// bytes the cook writes through) with the kit's transport over it: Play, Stop and Restart are the
/// playback actions over the page, auditioned through the RUNTIME context's AudioSubsystem (the
/// game's engine, buses and voices, so what is heard is what the game plays), honouring the clip's
/// loop, a playhead following the voice. Beside it the clip's options on the grid, each edit one
/// undo step, the audition following them (a loop turned on loops the next play), and its source's
/// facts read only (channels, rate, length).
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Reliability", "CA1001",
    Justification = "The waveform is a GUI node: the markup's stage owns it, as the tree owns every "
        + "node added to it.")]
public sealed class AudioClipEditorPage : AssetObjectPage, IPlaybackPage
{
    public const string MarkupPath = "Editor/AudioClipPage.xml";

    public const uint PeakBuckets = 256;

    /// Through the runtime context's audio (none in a test).
    private readonly AuditionVoice m_voice;

    /// The markup's tree owns it.
    private readonly WaveformView m_waveform;

    // The markup's: the tree holds them.
    private readonly Node? m_stage;
    private readonly Node? m_empty;
    private readonly Label? m_emptyText;
    private readonly Label? m_state;
    private readonly Slider? m_volume;

    /// The engine decodes it on play. Null: no source read.
    private AudioClip? m_clip;

    /// The source the clip was read from (a new one reads it again).
    private string m_loadedFile = string.Empty;

    /// It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage, which reflects; see open question 6.")]
    public AudioClipEditorPage(EditorContext context, AssetPageServices services,
        Instance instance)
        : base(context, services, instance, typeof(AudioClipAsset), MarkupPath)
    {
        m_voice = new AuditionVoice(Services.Host?.Subsystems.GetSubsystem<AudioSubsystem>());
        m_stage = Find<Node>("audio-stage");
        m_empty = Find<Node>("audio-empty");
        m_emptyText = Find<Label>("audio-empty-text");
        m_state = Find<Label>("audio-state");
        m_volume = Find<Slider>("audio-volume");
        m_waveform = new WaveformView();
        if (m_stage != null)
        {
            _ = m_stage.AddChild(m_waveform);
        }

        // The kit's transport: the playback actions over this page, as every page's transport is.
        BindAction(Find<ButtonBase>("audio-restart"), "playback.restart");
        BindAction(Find<ButtonBase>("audio-play"), "playback.play");
        BindAction(Find<ButtonBase>("audio-stop"), "playback.stop");
        m_volume?.SetOnValueChanging(volume => SetAuditionVolume((float)volume));

        LoadClip();
        ShowState("stopped", "Stopped");
    }

    // === IPlaybackPage ===

    public bool CanPlay => (m_clip != null) && m_voice.HasEngine;

    public bool IsPlaying => m_voice.IsPlaying;

    public float AuditionVolume => m_voice.Volume;

    // === For tests ===

    public AudioClip? Clip => m_clip;

    public WaveformView Waveform => m_waveform;

    public string State => (m_state != null) ? m_state.Text : string.Empty;

    public override void OnClose()
    {
        StopAudition();
        m_clip = null;
        base.OnClose();
    }

    public void Play()
    {
        if (!m_voice.IsActive)
        {
            StartAudition();
            return;
        }

        m_voice.SetPaused(false);
        ShowState("playing", "Playing");
    }

    public void Pause()
    {
        if (!m_voice.IsPlaying)
        {
            return;
        }

        m_voice.SetPaused(true);
        ShowState("paused", "Paused");
    }

    /// Stops and rewinds to the start. NOT `Stop`, which the Beef called it: the port renamed the
    /// interface member (CA1716 refuses a reserved word in another language).
    public void StopPlayback() => StopAudition();

    public void Restart() => StartAudition();

    /// The audition's volume (this page's voice only, not saved), 0 to 1.
    public void SetAuditionVolume(float volume)
    {
        // Heard as it moves.
        m_voice.SetVolume(volume);
        if ((m_volume != null) && (m_volume.Value != m_voice.Volume))
        {
            m_volume.Value = m_voice.Volume;
        }
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        // The bar, the transport with it, each frame.
        base.OnUpdate(host, dt);
        if (!m_voice.IsActive)
        {
            return;
        }

        if (!m_voice.Poll(out float cursor))
        {
            // Finished, or its voice taken.
            StopAudition();
            return;
        }

        float duration = (m_clip != null) ? m_clip.DurationSeconds : 0.0f;
        if (m_voice.IsPaused || (duration <= 0.0f))
        {
            // A paused audition holds its playhead.
            return;
        }

        float fraction = cursor / duration;
        if (m_clip!.Loop)
        {
            fraction -= (long)fraction;
        }

        m_waveform.SetPlayhead(System.Math.Min(fraction, 1.0f));
        ShowState("playing", string.Create(CultureInfo.InvariantCulture,
            $"Playing {cursor:F1} s"));
    }

    protected override void OnObjectChanged()
    {
        AudioClipAsset? asset = ObjectAs<AudioClipAsset>();
        if ((asset != null) && (asset.FileName.Value != m_loadedFile))
        {
            // Another source: read again.
            LoadClip();
        }
        else
        {
            // The next play takes them.
            ApplyOptions();
        }
    }

    /// Reads the source file named by the asset: the clip to audition, its peaks and its facts; the
    /// waveform's place says why when there is none.
    private void LoadClip()
    {
        StopAudition();

        AudioClipAsset? asset = ObjectAs<AudioClipAsset>();
        if (asset == null)
        {
            return;
        }

        m_loadedFile = asset.FileName.Value;
        if (asset.FileName.IsEmpty || (Context.Project == null))
        {
            ShowEmpty("This clip names no source file.");
            return;
        }

        m_clip = Audition.ReadClip(Context.Project, asset, out AudioClipMetadata metadata);
        if (m_clip == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: audio source missing or undecodable: {asset.FileName.Value}");
            ShowEmpty(string.Create(CultureInfo.InvariantCulture,
                $"{asset.FileName.Value} is missing or did not decode."));
            return;
        }

        List<float> peaks = [];
        if (AudioCodec.BuildWaveformPeaks(m_clip.EncodedBytes, PeakBuckets, peaks))
        {
            m_waveform.SetPeaks([.. peaks]);
        }

        if (m_stage != null)
        {
            m_stage.Displayed = true;
        }

        if (m_empty != null)
        {
            m_empty.Displayed = false;
        }

        string channels = metadata.Channels switch
        {
            1 => "Mono",
            2 => "Stereo",
            _ => metadata.Channels.ToString(CultureInfo.InvariantCulture),
        };

        SetFact("Channels", channels);
        SetFact("Sample Rate", string.Create(CultureInfo.InvariantCulture,
            $"{metadata.SampleRate} Hz"));
        SetFact("Length", string.Create(CultureInfo.InvariantCulture,
            $"{metadata.DurationSeconds:F2} s ({metadata.FrameCount} frames)"));
    }

    /// The clip's options as the asset has them now (an edit, an undo): the next play takes them.
    private void ApplyOptions()
    {
        AudioClipAsset? asset = ObjectAs<AudioClipAsset>();
        if ((asset == null) || (m_clip == null))
        {
            return;
        }

        m_clip.Gain = asset.Gain;
        m_clip.Loop = asset.Loop;
        m_clip.LoopStartFrame = asset.LoopStartFrame;
        m_clip.LoopEndFrame = asset.LoopEndFrame;
    }

    private void StartAudition()
    {
        StopAudition();
        if (!CanPlay)
        {
            return;
        }

        AudioPlayParams parameters = new AudioPlayParams
        {
            Loop = m_clip!.Loop,
        };

        if (!m_voice.Start(m_clip, parameters))
        {
            ShowState("faulted", "No voice: the audio engine did not start one");
            return;
        }

        ShowState("playing", "Playing");
    }

    private void StopAudition()
    {
        m_voice?.Stop();
        m_waveform?.SetPlayhead(-1.0f);
        ShowState("stopped", "Stopped");
    }

    private void ShowState(string state, string text) =>
        Audition.ShowTransportState(m_state, state, text);

    private void ShowEmpty(string why)
    {
        m_clip = null;
        m_waveform?.SetPeaks(default);
        if (m_stage != null)
        {
            m_stage.Displayed = false;
        }

        if (m_empty != null)
        {
            m_empty.Displayed = true;
        }

        if (m_emptyText != null)
        {
            m_emptyText.Text = why;
        }
    }
}
