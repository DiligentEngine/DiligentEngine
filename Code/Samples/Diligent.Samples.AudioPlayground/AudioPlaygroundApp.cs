using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using AudioMiniaudio;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Engine.Audio;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Render;
using Diligent.Graphics;
using Diligent.Render;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Scenes;
using Diligent.Shell;
using Imgui;

namespace Diligent.Samples.AudioPlayground;

/// The audio stack from a component to a speaker: a looping bed on the music bus, four spatial
/// emitters at four pitches, a reverb zone, and one shots fired through a cue.
///
/// Four pitches of ONE clip rather than four clips, because that is what proves the resampler:
/// the same samples come out at four different rates.
public sealed class AudioPlaygroundApp : DefaultApplication
{
    private readonly List<EntityHandle> m_emitters = [];

    private Scene? m_scene;
    private EntityHandle m_camera = EntityHandle.Invalid;

    private AudioClip? m_ambient;
    private AudioClip? m_beepHigh;
    private AudioClip? m_beepLow;
    private AudioClip? m_click;
    private SoundCue? m_shotCue;

    /// The subsystem Imgui's part added, null without a graphics device. BORROWED.
    private ImguiSubsystem? m_overlay;

    /// The audio plugin's subsystem, found once the plugins load. BORROWED.
    private AudioSubsystem? m_audio;

    private VoiceHandle m_lastOneShot;
    private Float3 m_lastOneShotPosition = new Float3(0, 0, 0);
    private bool m_haveOneShot;
    private uint m_randomState = 0x12345678;

    private FlyCamera m_fly = new FlyCamera();

    public override void Configure(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.Configure(host);

        // Audio, its miniaudio backend and Dear ImGui are plugins: this process's host enables
        // them, and each adds its own subsystem (audio's plays through the backend, loaded first).
        // The audio parts' assemblies are named by nothing before this, so their parts are
        // registered first (see PluginRegistry).
        RuntimeHelpers.RunModuleConstructor(typeof(AudioEnginePart).Module.ModuleHandle);
        RuntimeHelpers.RunModuleConstructor(typeof(AudioMiniaudioEnginePart).Module.ModuleHandle);
        PluginHost? plugins = CreatePluginHost(HostRole.Player);
        if (plugins != null)
        {
            _ = plugins.AddRegistered();
            plugins.Load(["audio_miniaudio", "audio", "imgui"], new PluginLoadReport());
        }

        m_audio = host.Subsystems.GetSubsystem<AudioSubsystem>();
        m_overlay = host.Subsystems.GetSubsystem<ImguiSubsystem>();
    }

    public override void OnLaunch(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnLaunch(host);

        if (m_audio == null)
        {
            return;
        }

        m_scene = PrimaryScenes.CreateScene("audio-playground");

        m_ambient = SampleClips.Load("ambient_loop.wav", true);
        m_beepHigh = SampleClips.Load("beep_high.wav");
        m_beepLow = SampleClips.Load("beep_low.wav", true);
        m_click = SampleClips.Load("click.wav");

        // The camera entity IS the listener, so flying is what moves the ears.
        m_camera = m_scene.CreateEntity("camera");
        _ = m_scene.GetSystem<CameraComponentManager>()?.Add(m_camera);
        _ = m_scene.GetSystem<AudioListenerComponentManager>()!.Add(m_camera);

        m_fly.Position = new Float3(0.0f, 2.0f, 14.0f);
        m_fly.MoveSpeed = 8.0f;
        m_fly.FastSpeed = 25.0f;

        AudioSourceComponentManager sources =
            m_scene.GetSystem<AudioSourceComponentManager>()!;
        {
            EntityHandle entity = m_scene.CreateEntity("ambient");
            ref AudioSourceComponent source = ref sources.Add(entity);
            source.Clip.SetDirect(m_ambient);
            source.Bus = AudioBus.Music;
            source.Spatial = false;
            source.Loop = true;
            source.AutoPlay = true;

            // QUIET, because the bed shares the beeps' range: level is what keeps the
            // positional sources readable over it.
            source.Volume = 0.35f;
        }

        // Four emitters at the compass points, the same clip at four pitches.
        float[] pitches = [0.75f, 1.0f, 1.5f, 2.0f];
        for (int i = 0; i < 4; ++i)
        {
            float angle = MathF.PI * 0.5f * i;
            EntityHandle entity = m_scene.CreateEntity("emitter");
            m_scene.SetLocalPosition(entity, new Float3(10.0f * MathF.Cos(angle), 1.5f,
                10.0f * MathF.Sin(angle)));

            ref AudioSourceComponent source = ref sources.Add(entity);
            source.Clip.SetDirect(m_beepLow);
            source.Loop = true;
            source.AutoPlay = true;
            source.Spatial = true;
            source.Pitch = pitches[i];
            source.Volume = 0.7f;
            source.MinDistance = 2.0f;
            source.MaxDistance = 60.0f;
            source.DopplerFactor = 1.0f;
            m_emitters.Add(entity);
        }

        // A reverb zone over the origin: the tail fades in across its edge band, so flying
        // through it is audible as a room rather than a switch.
        {
            EntityHandle zone = m_scene.CreateEntity("cave-zone");
            ref AudioReverbZoneComponent reverb =
                ref m_scene.GetSystem<AudioReverbZoneComponentManager>()!.Add(zone);
            reverb.Radius = 12.0f;
            reverb.EdgeFade = 0.4f;
            reverb.RoomSize = 0.8f;
            reverb.Damping = 0.2f;
            reverb.WetLevel = 0.6f;
        }

        // The one shots go through a CUE: weighted variants with pitch jitter, so repeated fire
        // does not sound like the same sample twice.
        m_shotCue = new SoundCue
        {
            PitchMin = 0.85f,
            PitchMax = 1.25f,
        };
        m_shotCue.Variants.Add(new SoundCueVariant { Clip = m_beepHigh, Weight = 3.0f });
        m_shotCue.Variants.Add(new SoundCueVariant { Clip = m_click, Weight = 2.0f });
        m_shotCue.Variants.Add(new SoundCueVariant { Clip = m_beepLow, Weight = 1.0f });

        m_scene.Start();
        m_scene.SetSimulationEnabled(true);

        if ((m_audio.Engine != null) && m_audio.Engine.IsHeadless)
        {
            Console.WriteLine("AudioPlayground: no audio device - running silent.");
        }

        Console.WriteLine(
            "AudioPlayground: WASD and the right button to fly. Left button fires a");
        Console.WriteLine(
            "positional one shot, Space clicks, T pauses the scene, Esc quits.");
    }

    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, deltaTime);

        IInputManager? input = host.Shell?.Input;
        if (input != null)
        {
            m_fly.Update(input.Keyboard, input.Mouse, deltaTime);
        }

        PushCameraToEntity();

        if ((input == null) || (m_scene == null))
        {
            return;
        }

        if (input.Keyboard.IsKeyPressed(KeyCode.Escape))
        {
            host.RequestExit(0);
        }

        if (input.Mouse.IsButtonPressed(MouseButton.Left) && (m_audio != null)
            && (m_shotCue != null))
        {
            // Ahead of the camera and scattered, so each shot lands somewhere new and the
            // panning is audible.
            Float3 forward = m_fly.Forward;
            float distance = 4.0f + (8.0f * Random01());
            Float3 position = new Float3(
                m_fly.Position.X + (forward.X * distance) + ((Random01() - 0.5f) * 4.0f),
                m_fly.Position.Y + (forward.Y * distance),
                m_fly.Position.Z + (forward.Z * distance) + ((Random01() - 0.5f) * 4.0f));

            AudioPlayParams parameters = new AudioPlayParams
            {
                MinDistance = 1.5f,
                MaxDistance = 50.0f,
            };
            m_lastOneShot = m_audio.PlayCueOneShot3D(m_shotCue, position, parameters);
            m_lastOneShotPosition = position;
            m_haveOneShot = true;
        }

        if (input.Keyboard.IsKeyPressed(KeyCode.Space) && (m_audio != null) && (m_click != null))
        {
            _ = m_audio.PlayOneShot(m_click, AudioBus.UI);
        }

        // Pausing the scene fades ITS voices and leaves the rest playing, which is the whole
        // point of a per scene voice group.
        if (input.Keyboard.IsKeyPressed(KeyCode.T))
        {
            m_scene.SetSimulationEnabled(!m_scene.SimulationEnabled);
        }

        DrawEmitterGizmos(host);

        if (m_overlay != null)
        {
            m_overlay.NewFrame(input, deltaTime);
            BuildPanel();
        }
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        // The aspect follows the WINDOW, so a resize does not stretch what is heard to be in
        // front of the camera away from where it is drawn.
        if ((m_scene != null) && (frame.Height > 0))
        {
            CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
            if (cameras != null)
            {
                ref CameraComponent camera = ref cameras.Edit(m_camera);
                if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref camera))
                {
                    camera.Aspect = (float)frame.Width / frame.Height;
                }
            }
        }

        // The scene and the window overlays, the panel among them, before the screenshot copy.
        RenderFrame(host, ref frame);
        FinishFrame(host, ref frame);
    }

    /// A small deterministic generator, so a run is repeatable and nothing drags in a library
    /// for four random numbers.
    private float Random01()
    {
        m_randomState = unchecked((m_randomState * 1664525) + 1013904223);
        return ((m_randomState >> 8) & 0xFFFFFF) / 16777215.0f;
    }

    private void DrawEmitterGizmos(IApplicationHost host)
    {
        RenderSubsystem? renderer = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if ((renderer == null) || (m_scene == null))
        {
            return;
        }

        DebugDraw draw = renderer.DebugScene(m_scene);
        foreach (EntityHandle emitter in m_emitters)
        {
            draw.DrawWireSphere(m_scene.GetWorldPosition(emitter), 0.5f,
                new Color(0.3f, 0.9f, 1.0f, 1.0f));
        }

        // The last shot is drawn only while it is still SOUNDING, which is what ties the mark
        // to the sound rather than to the click.
        if (m_haveOneShot && (m_audio != null) && m_audio.IsPlaying(m_lastOneShot))
        {
            draw.DrawWireSphere(m_lastOneShotPosition, 0.35f, new Color(1.0f, 0.8f, 0.2f, 1.0f));
        }
    }

    private void BuildPanel()
    {
        ImguiUi.SetNextWindowPos(10.0f, 10.0f);
        _ = ImguiUi.Begin("Audio");

        AudioEngine? engine = m_audio?.Engine;
        if (engine != null)
        {
            string device = engine.IsHeadless ? "  (no device)" : string.Empty;
            ImguiUi.Text($"voices: {engine.ActiveVoiceCount}{device}");

            AudioBus[] buses = [AudioBus.Master, AudioBus.Effects, AudioBus.Music, AudioBus.UI];
            string[] labels = ["Master", "Effects", "Music", "UI"];
            for (int i = 0; i < 4; ++i)
            {
                float volume = engine.BusVolume(buses[i]);
                if (ImguiUi.SliderFloat(labels[i], ref volume, 0.0f, 1.5f))
                {
                    engine.SetBusVolume(buses[i], volume);
                }
            }
        }

        if (m_scene != null)
        {
            string state = m_scene.SimulationEnabled ? "running" : "PAUSED";
            ImguiUi.Text($"simulation: {state} (T toggles)");
        }

        ImguiUi.Text("left button fires a 3D one shot, Space clicks, Esc quits");
        ImguiUi.End();
    }

    private void PushCameraToEntity()
    {
        if (m_scene == null)
        {
            return;
        }

        Transform transform = m_scene.GetLocalTransform(m_camera);
        transform.Position = m_fly.Position;
        transform.Rotation = m_fly.Rotation;
        m_scene.SetLocalTransform(m_camera, transform);
    }
}
