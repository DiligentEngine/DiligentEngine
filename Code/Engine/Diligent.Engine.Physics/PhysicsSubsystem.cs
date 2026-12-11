using System.Collections.Generic;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Runtime;
using Diligent.Scenes;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Physics;

/// The application level physics broker.
///
/// It holds the shared contact listener list, and drives each scene's render frame interpolation
/// and debug drawing. The stepping itself is the scene system's.
public sealed class PhysicsSubsystem : Subsystem, ISceneObserver
{
    private readonly List<SceneEntry> m_systems = [];

    /// BEFORE the scene subsystem: the interpolation's local writes must land before the scene
    /// recomputes its world matrices, or extraction would draw poses a frame behind.
    public override int UpdateOrder => -600;

    public void OnSystemsReady(Scene scene)
    {
        PhysicsSceneSystem? system = scene?.GetSystem<PhysicsSceneSystem>();
        if (system == null)
        {
            return;
        }

        m_systems.Add(new SceneEntry(scene!, system));
    }

    public void OnDestroying(Scene scene)
    {
        for (int i = m_systems.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(m_systems[i].Scene, scene))
            {
                m_systems.RemoveAt(i);
                return;
            }
        }
    }

    public override void Update(float deltaTime)
    {
        if (Manager == null)
        {
            return;
        }

        RenderSubsystem? render = Manager.GetSubsystem<RenderSubsystem>();

        using (ProfileScope("Physics.Interpolate"))
        {
            foreach (SceneEntry entry in m_systems)
            {
                // PER SCENE: each steps on its own accumulator and its own time scale, so one
                // scene's alpha says nothing about another's.
                entry.System.ApplyInterpolation(entry.Scene.FixedAlpha);

                if ((render != null) && entry.System.PhysicsSettings.DebugDraw)
                {
                    PhysicsDebugDraw.Draw(entry.System, render.DebugScene(entry.Scene));
                }
            }
        }
    }

    protected override void OnReady()
    {
        SceneSubsystem? scenes = Manager?.GetSubsystem<SceneSubsystem>();
        if (scenes == null)
        {
            return;
        }

        scenes.RegisterObserver(this, SceneLifecycleStage.SystemsReady);
        scenes.RegisterObserver(this, SceneLifecycleStage.Destroying);
    }

    protected override void OnShutdown() =>
        Manager?.GetSubsystem<SceneSubsystem>()?.UnregisterObserver(this);

    /// One watched scene and its physics system, both BORROWED.
    private readonly struct SceneEntry
    {
        public SceneEntry(Scene scene, PhysicsSceneSystem system)
        {
            Scene = scene;
            System = system;
        }

        public Scene Scene { get; }

        public PhysicsSceneSystem System { get; }
    }
}
