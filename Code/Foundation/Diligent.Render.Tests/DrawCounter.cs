using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Shaders;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// Draws scenes through a whole frame, the prepass, a sun's cascades when there is one and the
/// forward, and answers how many draws the device saw. Not Ready where shaders cannot be compiled.
internal sealed class DrawCounter : IDisposable
{
    private readonly RenderFrameFixture m_fixture = new RenderFrameFixture(256, 256);
    private readonly MeshRenderer? m_meshes;
    private readonly ShadowSystem? m_shadows;
    private readonly RenderFrame? m_frame;
    private uint m_frameIndex;

    public DrawCounter()
    {
        m_meshes = m_fixture.MakeMeshRenderer();
        if (m_meshes == null)
        {
            return;
        }

        m_fixture.RegisterBufferShader();
        RendererRegistry registry = new RendererRegistry();
        registry.Register(m_meshes);
        m_shadows = new ShadowSystem(m_fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);
        m_frame = new RenderFrame(m_fixture.Device!, registry, 2, null, null, m_shadows);
    }

    public bool Ready => m_frame != null;

    public MeshRenderer Meshes => m_meshes!;

    public ShaderSystem Shaders => m_fixture.Shaders!;

    /// The draws of a frame of extracted items.
    public ulong Draws(ExtractedScene scene, bool sun) => Draw(scene, sun, null);

    /// The draws of a frame of a mesh scene, once its records are up.
    public ulong Draws(MeshScene meshes, bool sun)
    {
        try
        {
            using ExtractedScene scene = new ExtractedScene();
            _ = Draw(scene, sun, meshes);
            return Draw(scene, sun, meshes);
        }
        finally
        {
            m_meshes!.ForgetMeshScene(meshes);
        }
    }

    public void Dispose()
    {
        m_frame?.Dispose();
        m_shadows?.Dispose();
        m_meshes?.Dispose();
        m_fixture.Dispose();
    }

    private ulong Draw(ExtractedScene scene, bool sun, MeshScene? meshes)
    {
        if (sun)
        {
            scene.SetDirectionalShadow(new DirectionalShadow
            {
                Direction = Normalized(new Float3(0.3f, -1.0f, 0.2f)),
                Valid = true,
            });
        }

        meshes?.BeginFrame();
        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin(12.0f);
        ulong before = m_fixture.Device!.Counters().Draws;
        m_frame!.Begin(m_fixture.Encoder, m_frameIndex++ % 2);
        RenderView view = m_frame.AddView(scene, camera, new ViewSettings(),
            m_fixture.ColorView, TextureFormat.BGRA8Unorm, 256, 256);
        if (meshes != null)
        {
            view.SetMeshScene(meshes);
        }

        m_frame.End();
        return m_fixture.Device.Counters().Draws - before;
    }
}
