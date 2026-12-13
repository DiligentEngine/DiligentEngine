using System;
using System.Collections.Generic;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Scenes;
using Diligent.Shaders;

namespace Terrain;

/// The application level terrain broker.
///
/// It owns the ONE renderer, hands each scene's manager the device and the dispatch id, and
/// registers that manager as the scene's render data provider. No terrain code lives in the
/// render subsystem, so attaching a terrain component is all an app has to do.
///
/// The manager itself is injected by scene composition rather than here.
public sealed class TerrainSubsystem : Subsystem, ISceneObserver
{
    /// BORROWED, and pruned as scenes die: what still needs its GPU state freed while the
    /// device is alive.
    private readonly List<TerrainComponentManager> m_managers = [];

    /// BORROWED: the render subsystem outlives this one.
    private RenderSubsystem? m_render;

    private TerrainRenderer? m_renderer;
    private ushort m_rendererId;

    public void OnSystemsReady(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        EnsureRenderer();

        TerrainComponentManager? manager = scene.GetSystem<TerrainComponentManager>();
        if ((manager == null) || (m_render == null) || (m_render.Device == null))
        {
            return;
        }

        manager.SetRenderContext(m_render.Device, m_rendererId);
        m_render.RegisterProvider(scene, manager);
        if (!m_managers.Contains(manager))
        {
            m_managers.Add(manager);
        }
    }

    public void OnDestroying(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        // The scene dies while the device is still alive, so free its manager's GPU state NOW:
        // the manager itself may well be collected after the device has gone.
        TerrainComponentManager? manager = scene.GetSystem<TerrainComponentManager>();
        if (manager == null)
        {
            return;
        }

        manager.ClearGpu();
        _ = m_managers.Remove(manager);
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

        // The GPU systems are up by now, the render subsystem having initialised first.
        EnsureRenderer();

        // Joined while scenes already live (its plugin loaded after they were made): each is
        // wired as a scene made now would be.
        scenes?.ForEachScene(OnSystemsReady);
    }

    protected override void OnPrepareShutdown()
    {
        // A scene still alive at shutdown clears its GPU state HERE, in the prepare phase:
        // every subsystem prepares before any shuts down, so the caches' textures are
        // destroyed while the render subsystem is still up. Shutdown runs in reverse update
        // order, render first.
        // The plugin unloading while scenes live on takes each manager back from the renderer
        // too.
        foreach (TerrainComponentManager manager in m_managers)
        {
            manager.ClearGpu();
            m_render?.UnregisterProvider(manager);
        }

        m_managers.Clear();
    }

    protected override void OnShutdown()
    {
        if (Manager == null)
        {
            return;
        }

        Manager.GetSubsystem<SceneSubsystem>()?.UnregisterObserver(this);

        // The plugin unloading while the renderer goes on: the renderer is taken back, and the
        // GPU finishes the frames that drew with it before it is freed.
        if ((m_render != null) && (m_renderer != null))
        {
            m_render.UnregisterRenderer(m_renderer);
            m_render.Device?.WaitIdle();
        }

        m_renderer?.Dispose();
        m_renderer = null;
        m_render = null;
    }

    /// Creates and registers the renderer once the render systems exist. IDEMPOTENT, because
    /// it is called both when this becomes ready and when each scene does, and which comes
    /// first depends on when the scene was created.
    private void EnsureRenderer()
    {
        if ((m_renderer != null) || (m_render == null))
        {
            return;
        }

        IDevice? device = m_render.Device;
        ShaderSystem? shaders = m_render.Shaders;
        if ((device == null) || (shaders == null))
        {
            return;
        }

        TerrainRenderer renderer = new TerrainRenderer(device, shaders,
            m_render.FramesInFlight);
        if (renderer.Initialize().IsError)
        {
            renderer.Dispose();
            return;
        }

        m_renderer = renderer;
        m_rendererId = m_render.RegisterRenderer(m_renderer);
    }
}
