using System;
using System.Collections.Generic;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Terrain;

/// The application level vegetation broker: it registers each scene's layer manager as that
/// scene's render data provider.
///
/// The manager itself is injected by scene composition rather than here, and it owns no GPU
/// state of its own: the instanced sets live in the mesh renderer's pool, which evicts them
/// once they stop being extracted.
public sealed class VegetationSubsystem : Subsystem, ISceneObserver
{
    /// Each scene's manager, registered with the renderer as its scene's provider.
    private readonly List<TerrainVegetationComponentManager> m_providers = [];

    /// BORROWED: the render subsystem outlives this one.
    private RenderSubsystem? m_render;

    public void OnSystemsReady(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        TerrainVegetationComponentManager? manager =
            scene.GetSystem<TerrainVegetationComponentManager>();
        if ((manager == null) || (m_render == null))
        {
            return;
        }

        m_render.RegisterProvider(scene, manager);
        if (!m_providers.Contains(manager))
        {
            m_providers.Add(manager);
        }
    }

    /// The scene's manager goes with it: no longer one to take back from the renderer.
    public void OnDestroying(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        TerrainVegetationComponentManager? manager =
            scene.GetSystem<TerrainVegetationComponentManager>();
        if (manager != null)
        {
            _ = m_providers.Remove(manager);
        }
    }

    protected override void OnReady()
    {
        if (Manager == null)
        {
            return;
        }

        SceneSubsystem? scenes = Manager.GetSubsystem<SceneSubsystem>();
        if (scenes != null)
        {
            scenes.RegisterObserver(this, SceneLifecycleStage.SystemsReady);
            scenes.RegisterObserver(this, SceneLifecycleStage.Destroying);
        }

        m_render = Manager.GetSubsystem<RenderSubsystem>();

        // Joined while scenes already live (its plugin loaded after they were made): each is
        // wired as a scene made now would be.
        scenes?.ForEachScene(OnSystemsReady);
    }

    protected override void OnShutdown()
    {
        if (Manager == null)
        {
            return;
        }

        Manager.GetSubsystem<SceneSubsystem>()?.UnregisterObserver(this);

        // The plugin unloading while the renderer goes on: each scene's manager is taken back.
        if (m_render != null)
        {
            foreach (TerrainVegetationComponentManager provider in m_providers)
            {
                m_render.UnregisterProvider(provider);
            }
        }

        m_providers.Clear();
        m_render = null;
    }
}
