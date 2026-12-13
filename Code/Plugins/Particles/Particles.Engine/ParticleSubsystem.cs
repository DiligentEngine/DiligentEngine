using System.Collections.Generic;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Engine.Scenes;
using Diligent.Scenes;
using Diligent.Shaders;

namespace Particles;

/// The application level particle broker.
///
/// It owns the ONE renderer, hands each scene's manager its dispatch id, and registers that
/// manager as the scene's render data provider. The simulation and the packing are the
/// manager's; this only wires them to the renderer.
public sealed class ParticleSubsystem : Subsystem, ISceneObserver
{
    /// Each scene's manager, registered with the renderer as its scene's provider.
    private readonly List<ParticleEffectComponentManager> m_providers = [];

    /// BORROWED: the render subsystem outlives this one.
    private RenderSubsystem? m_render;

    private ParticleRenderer? m_renderer;
    private ushort m_billboardRendererId;

    public void OnSystemsReady(Scene scene)
    {
        System.ArgumentNullException.ThrowIfNull(scene);

        EnsureRenderer();

        ParticleEffectComponentManager? manager =
            scene.GetSystem<ParticleEffectComponentManager>();
        if (manager == null)
        {
            return;
        }

        manager.SetBillboardRendererId(m_billboardRendererId);
        if (m_render != null)
        {
            manager.SetMeshRendererId(m_render.MeshRendererId);
            m_render.RegisterProvider(scene, manager);
            if (!m_providers.Contains(manager))
            {
                m_providers.Add(manager);
            }
        }
    }

    /// The scene's manager goes with it: no longer one to take back from the renderer.
    public void OnDestroying(Scene scene)
    {
        System.ArgumentNullException.ThrowIfNull(scene);

        ParticleEffectComponentManager? manager =
            scene.GetSystem<ParticleEffectComponentManager>();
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

        // The GPU systems are up by now, the render subsystem having initialised first.
        EnsureRenderer();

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

        // The plugin unloading while the renderer goes on: what it registered there is taken
        // back (a provider whose scene went is simply not found), and the GPU finishes the
        // frames that drew with the renderer before it is freed.
        if (m_render != null)
        {
            foreach (ParticleEffectComponentManager provider in m_providers)
            {
                m_render.UnregisterProvider(provider);
            }

            if (m_renderer != null)
            {
                m_render.UnregisterRenderer(m_renderer);
                m_render.Device?.WaitIdle();
            }
        }

        m_providers.Clear();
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

        ParticleRenderer renderer = new ParticleRenderer(device, shaders,
            m_render.FramesInFlight);
        if (renderer.Initialize().IsError)
        {
            renderer.Dispose();
            return;
        }

        m_renderer = renderer;
        m_billboardRendererId = m_render.RegisterRenderer(m_renderer);
    }
}
