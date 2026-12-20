using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

namespace Diligent.Scenes;

/// An entity that goes away on its own once it has played out, such as an effect spawned for a
/// hit: with no time set, it and its children are removed once nothing under it plays any more,
/// which every system with playing components (IScenePlayback) answers for its own; with a time,
/// they are removed when it has passed, whatever still plays. Something under it that never ends
/// (a looping effect) needs the time.
[SerializableComponent("transient")]
[Reflect]
[DisplayName("Transient")]
[Category("Utility")]
[Description("Removes this entity and its children while the scene runs: once nothing under it plays any more, or after a set time.")]
public struct TransientComponent : ISerializable
{
    [Description("Seconds it lasts; 0 lasts until nothing under it plays any more (an effect that ran out, a sound that ended).")]
    public float Seconds;

    /// Seconds it has been running. Not saved.
    [Hidden]
    public float Elapsed;

    public TransientComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Serializing.SerializeValue(ar, "seconds", ref Seconds);
    }
}

/// Removes each transient entity once it has played out (TransientComponent), late in the update
/// so what plays under it has stepped this frame. A removal waits for the end of the step, as every
/// destroy asked for during one does.
///
/// SIMULATION GATED: an editor's scene keeps what the author placed.
public class TransientComponentManager : SerializableComponentManager<TransientComponent>
{
    private readonly List<IScenePlayback> m_playback = [];
    private readonly List<EntityHandle> m_stack = [];

    public override bool IsSimulationOnly => true;

    /// After the managers of the update phase it may share with what plays under it.
    public override int UpdateOrder => 100;

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.PostUpdate) || (Scene == null) || (deltaTime <= 0.0f))
        {
            return;
        }

        m_playback.Clear();
        foreach (SceneSystem system in Scene.Systems)
        {
            if (system.AsPlayback is IScenePlayback playback)
            {
                m_playback.Add(playback);
            }
        }

        // Unmarked: the elapsed time is runtime state, not an edit.
        ForEachUnmarked((ref TransientComponent component, EntityHandle owner) =>
        {
            component.Elapsed += deltaTime;
            bool done = (component.Seconds > 0.0f)
                ? (component.Elapsed >= component.Seconds)
                : !AnythingPlaysUnder(owner);
            if (done)
            {
                Scene!.DestroyEntity(owner);
            }
        });
    }

    /// Whether the entity or anything below it has a component still playing.
    private bool AnythingPlaysUnder(EntityHandle root)
    {
        m_stack.Clear();
        m_stack.Add(root);
        while (m_stack.Count > 0)
        {
            EntityHandle entity = m_stack[^1];
            m_stack.RemoveAt(m_stack.Count - 1);
            foreach (IScenePlayback playback in m_playback)
            {
                if (playback.IsPlaying(entity))
                {
                    return true;
                }
            }

            for (EntityHandle child = Scene!.GetFirstChild(entity); Scene.IsValid(child);
                child = Scene.GetNextSibling(child))
            {
                m_stack.Add(child);
            }
        }

        return false;
    }
}
