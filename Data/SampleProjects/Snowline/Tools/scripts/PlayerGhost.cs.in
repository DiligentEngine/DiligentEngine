using System.Collections.Generic;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Run;
using Diligent.Scenes;
using Diligent.Settings;
using static Diligent.Core.Math;

/// PlayerGhost: the player's own best run, ridden again beside them. On the ghost's entity, whose
/// first child is the rider model in its own see through colour. Placed by Tools/course.py.
///
/// Every run is recorded from the rider's first frame ("RunStarted") at `sampleRate` samples a
/// second, each sample the rider's position and facing (x, y, z, yaw). When a run sets the
/// course's best (the game's "NewBest"), its recording is saved as the course's ghost
/// ("ghost.&lt;scene&gt;", a list of numbers in the save) and becomes the ghost of the runs after
/// it. The ghost rides the saved run, interpolated between its samples; with none saved it stays
/// hidden.
public sealed class PlayerGhost : EntityBehavior
{
    /// x, y, z, yaw.
    private const int SampleSize = 4;

    private float m_sampleRate = 10.0f;

    private EntityHandle m_rider = EntityHandle.Invalid;

    private EntityHandle m_model = EntityHandle.Invalid;

    /// This run, as it is ridden.
    private readonly List<float> m_recording = [];

    /// The best run, played back.
    private readonly List<float> m_ghost = [];

    private bool m_started;

    private bool m_recordingOn;

    private float m_time;

    private float m_nextSample;

    public PlayerGhost()
    {
        Properties.Bind("sampleRate", () => m_sampleRate, v => m_sampleRate = v);

        Messages.Subscribe("RunStarted", _ =>
        {
            m_started = true;
            m_recordingOn = true;
        });

        // A new run: record afresh, and ride the best from the top.
        Messages.Subscribe("RunRestart", _ =>
        {
            m_recording.Clear();
            m_recordingOn = true;
            m_time = 0.0f;
            m_nextSample = 0.0f;
            Show(m_ghost.Count >= (SampleSize * 2));
        });

        // The run is over: stop recording (the rider coasts on past the line).
        Messages.Subscribe("RunFinished", _ => m_recordingOn = false);

        // This run is the course's best: it is the ghost from now on, and it is saved.
        Messages.Subscribe("NewBest", _ => NewBest());
    }

    private SaveValues? Saves => FindService<RunSaves>()?.Global.Values;

    private void NewBest()
    {
        m_ghost.Clear();
        m_ghost.AddRange(m_recording);
        SaveValues? saves = Saves;
        if (saves == null)
        {
            return;
        }

        _ = saves.SetFloats(Key(), m_ghost.ToArray());
        _ = FindService<RunSaves>()?.Flush();
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_rider = scene.FindEntityByName("Rider");
        m_model = scene.GetFirstChild(Entity);
        _ = Saves?.GetFloats(Key(), m_ghost);
        Show(m_ghost.Count >= (SampleSize * 2));
    }

    public override void OnUpdate(float deltaTime)
    {
        if (!m_started || !m_rider.IsAssigned)
        {
            return;
        }

        m_time += deltaTime;
        if (m_recordingOn && (m_time >= m_nextSample))
        {
            Record();
            m_nextSample += 1.0f / m_sampleRate;
        }

        Play();
    }

    private void Record()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Float3 at = scene.GetWorldPosition(m_rider);
        Float3 forward = RotateVector(scene.GetLocalTransform(m_rider).Rotation,
            new Float3(0.0f, 0.0f, 1.0f));
        m_recording.Add(at.X);
        m_recording.Add(at.Y);
        m_recording.Add(at.Z);
        m_recording.Add(Atan2(forward.X, forward.Z));
    }

    /// The saved run at this run's time, between its two samples; it stays at its last one once
    /// its run is over.
    private void Play()
    {
        Scene? scene = Scene;
        int samples = m_ghost.Count / SampleSize;
        if ((scene == null) || (samples < 2))
        {
            return;
        }

        float at = m_time * m_sampleRate;
        int i = (int)at;
        if (i >= (samples - 1))
        {
            i = samples - 2;
            at = samples - 1;
        }

        float k = at - i;
        int a = i * SampleSize;
        int b = a + SampleSize;
        Float3 p = new Float3(
            m_ghost[a] + ((m_ghost[b] - m_ghost[a]) * k),
            m_ghost[a + 1] + ((m_ghost[b + 1] - m_ghost[a + 1]) * k),
            m_ghost[a + 2] + ((m_ghost[b + 2] - m_ghost[a + 2]) * k));

        float turn = m_ghost[b + 3] - m_ghost[a + 3];
        while (turn > 3.14159f)
        {
            turn -= 6.28318f;
        }

        while (turn < -3.14159f)
        {
            turn += 6.28318f;
        }

        float yaw = m_ghost[a + 3] + (turn * k);
        scene.SetLocalPosition(Entity, p);
        scene.SetLocalRotation(Entity, FromYawPitchRoll(yaw, 0.0f, 0.0f));
    }

    private void Show(bool visible)
    {
        if (m_model.IsAssigned)
        {
            Scene?.SetActive(m_model, visible);
        }
    }

    private string Key() => "ghost." + (Scene?.Name ?? string.Empty);
}
