using System;
using Diligent.Scenes;

namespace Diligent.Engine.Sequencing;

/// One play in one scene, as a game holds it: the scene, weakly, and the play's id. Harmless once
/// its play has ended or its scene is gone: its calls do nothing and IsPlaying is false.
///
/// The Beef reached the scene through the script weak table, which the no-scripting decision takes;
/// a weak reference is the same guarantee, and the handle stays a value a caller can keep.
public readonly struct SequencePlay
{
    /// The scene, weakly: null names none.
    private readonly WeakReference<Scene>? m_scene;

    /// 0: no play.
    private readonly uint m_play;

    public SequencePlay()
    {
    }

    public SequencePlay(Scene? scene, uint play)
    {
        if ((scene != null) && (play != 0))
        {
            m_scene = new WeakReference<Scene>(scene);
            m_play = play;
        }
    }

    /// The play's number, as a SequenceNotice carries it.
    public int Id => (int)m_play;

    public float Time => Find()?.Time ?? 0.0f;

    public float Duration => Find()?.Duration ?? 0.0f;

    public bool IsPlaying => Find()?.IsPlaying ?? false;

    public bool IsHeld => Find()?.IsHeld ?? false;

    /// Fills the sequence's name `name` with `entity` (an actor spawned for the scene). False when
    /// the sequence has no such name or the play has ended.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    public bool Bind(string name, EntityHandle entity)
    {
        Diligent.Sequencing.SequencePlay? play = Find();
        return (play != null) && play.Bind(name, entity);
    }

    /// Starts a play made with the system's Make once its parts are bound, at time 0 on them; on a
    /// play under way, from the start again. False once the play has ended.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    public bool Start()
    {
        SequenceSystem? system = System();
        return (system != null) && system.Start(m_play);
    }

    /// Ends the play (its finish decides what it puts back).
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    public void Stop() => System()?.Stop(m_play);

    public void Pause() => Find()?.Pause();

    /// Continues after a pause, or from a hold (a line of dialogue answered).
    public void Resume() => Find()?.Resume();

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    public void Seek(float time) => Find()?.Seek(time);

    public void SetSpeed(float speed)
    {
        Diligent.Sequencing.SequencePlay? play = Find();
        if (play != null)
        {
            play.Speed = MathF.Max(0.0f, speed);
        }
    }

    private SequenceSystem? System()
    {
        if ((m_play == 0) || (m_scene == null))
        {
            return null;
        }

        return m_scene.TryGetTarget(out Scene? scene) ? scene.GetSystem<SequenceSystem>() : null;
    }

    private Diligent.Sequencing.SequencePlay? Find() => System()?.Find(m_play);
}
