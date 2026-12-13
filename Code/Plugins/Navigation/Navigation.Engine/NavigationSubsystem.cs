using System;
using System.Collections.Generic;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Runtime;
using Diligent.Scenes;
using static Diligent.Profiling.GlobalProfiler;

namespace Navigation;

/// The application level navigation broker.
///
/// It owns NO cross scene state: the per scene tick is the scene system's. What this does is
/// watch the scenes so the persistent debug overlay has something to iterate, which follows
/// the physics debugging precedent.
public sealed class NavigationSubsystem : Subsystem, ISceneObserver
{
    private readonly List<SceneEntry> m_scenes = [];

    /// The scenes watched for the overlay.
    internal int WatchedSceneCount => m_scenes.Count;

    /// Reactive: the scene's navigation system is tracked for the overlay's scan.
    public void OnSystemsReady(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        m_scenes.Add(new SceneEntry(scene, scene.GetSystem<NavigationSceneSystem>()));
    }

    public void OnDestroying(Scene scene)
    {
        for (int i = m_scenes.Count - 1; i >= 0; --i)
        {
            if (ReferenceEquals(m_scenes[i].Scene, scene))
            {
                m_scenes.RemoveAt(i);
                return;
            }
        }
    }

    /// The persistent overlay: while a scene has its debug flag on, its loaded navmesh and
    /// agent paths are drawn into the renderer's per scene debug list each frame.
    public override void Update(float deltaTime)
    {
        if (Manager == null)
        {
            return;
        }

        RenderSubsystem? render = Manager.GetSubsystem<RenderSubsystem>();
        if (render == null)
        {
            return;
        }

        foreach (SceneEntry entry in m_scenes)
        {
            if ((entry.System == null) || (entry.Scene == null)
                || !entry.System.NavigationSettings.DebugDraw)
            {
                continue;
            }

            using (ProfileScope("Navigation.DebugDraw"))
            {
                NavigationDebugDraw.Draw(entry.Scene, entry.System.NavigationSettings,
                    render.DebugScene(entry.Scene));
            }
        }
    }

    protected override void OnReady()
    {
        if (Manager == null)
        {
            return;
        }

        SceneSubsystem? scenes = Manager.GetSubsystem<SceneSubsystem>();
        if (scenes == null)
        {
            return;
        }

        scenes.RegisterObserver(this, SceneLifecycleStage.SystemsReady);
        scenes.RegisterObserver(this, SceneLifecycleStage.Destroying);

        // Joined while scenes already live (its plugin loaded after they were made): each is
        // tracked as a scene made now would be.
        scenes.ForEachScene(OnSystemsReady);
    }

    protected override void OnShutdown()
    {
        Manager?.GetSubsystem<SceneSubsystem>()?.UnregisterObserver(this);
    }

    /// One watched scene and its navigation system, both BORROWED.
    private readonly struct SceneEntry
    {
        public SceneEntry(Scene scene, NavigationSceneSystem? system)
        {
            Scene = scene;
            System = system;
        }

        public Scene Scene { get; }

        public NavigationSceneSystem? System { get; }
    }
}
