using System;
using Diligent.Scenes;

namespace Diligent.Behavior;

/// A behaviour that lives for the RUN, across scene loads: the game's own object, which loads the
/// first level and holds whatever outlives it.
///
/// It has no scene of its own on purpose. A run behaviour that wants the scene in play asks its
/// host for it, because which scene that is changes under it.
public abstract class RunBehavior : Behavior
{
    /// Called as the run ends, after the last scene has stopped.
    public virtual void OnStop()
    {
    }
}

/// One scene's behaviour, made when the scene starts: the Level.
public abstract class SceneBehavior : Behavior
{
    /// WEAKLY: the scene outlives its Level in every ordinary case, and a Level that outlives its
    /// scene must read null rather than keep a dead scene alive. This is what the Beef's
    /// `ScriptWeakRef` into the script weak table did; `WeakReference` is that table's whole job.
    private WeakReference<Scene>? m_scene;

    /// The scene it belongs to, or null once that scene has gone.
    public Scene? Scene
    {
        get
        {
            if ((m_scene != null) && m_scene.TryGetTarget(out Scene? scene))
            {
                return scene;
            }

            return null;
        }
    }

    /// Called as the scene stops: the counterpart of OnStart for a Level, which outlives the
    /// behaviours on its entities.
    public virtual void OnStop()
    {
    }

    /// The system's, as it makes the Level.
    internal void AttachScene(Scene scene) => m_scene = new WeakReference<Scene>(scene);
}

/// A behaviour attached to an entity, one per slot of the entity's behaviour component.
public abstract class EntityBehavior : Behavior
{
    private WeakReference<Scene>? m_scene;

    /// The entity it is attached to, given as it is made.
    public EntityHandle Entity { get; private set; } = EntityHandle.Invalid;

    /// The entity's scene, or null once that scene has gone (weakly, as a SceneBehavior holds
    /// its own).
    public Scene? Scene
    {
        get
        {
            if ((m_scene != null) && m_scene.TryGetTarget(out Scene? scene))
            {
                return scene;
            }

            return null;
        }
    }

    /// The system's, as it makes the behaviour.
    internal void AttachEntity(Scene scene, EntityHandle entity)
    {
        m_scene = new WeakReference<Scene>(scene);
        Entity = entity;
    }
}
