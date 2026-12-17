using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RHI;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// Objects whose materials differ, drawn as one wherever a pass draws them alike: eight cubes of
/// one mesh, counted by the device's draws.
public sealed class DrawJoiningTests
{
    private const int Cubes = 8;

    /// A shadow cascade binds no material for a plain opaque mesh, so it draws cubes with a
    /// material each as one, as it does eight of one material: what distinct materials cost over a
    /// shared one is the same with the sun's shadow as without.
    [Fact]
    public void AShadowJoinsCastersWhoseMaterialsDifferButDrawAlikeInDepth()
    {
        using Scenes scenes = new Scenes();
        if (!scenes.Ready)
        {
            return;
        }

        ulong extraWithout = scenes.ItemDraws(true, false) - scenes.ItemDraws(false, false);
        ulong extraWith = scenes.ItemDraws(true, true) - scenes.ItemDraws(false, true);
        Assert.True(extraWithout > 0, "the forward and its prepass draw each material apart");
        Assert.True(scenes.ItemDraws(false, true) > scenes.ItemDraws(false, false),
            "the sun's cascades do draw");
        Assert.Equal(extraWithout, extraWith);
    }

    /// As for items, from a retained mesh scene, whose prepass joins them too: the extra a material
    /// each costs is the same with the sun's shadow as without, and less than a draw a cube for
    /// each pass.
    [Fact]
    public void AMeshScenesDepthLikePassesJoinObjectsWhoseMaterialsDifferButDrawAlike()
    {
        using Scenes scenes = new Scenes();
        if (!scenes.Ready)
        {
            return;
        }

        ulong shared = scenes.MeshSceneDraws(false, false);
        ulong extraWithout = scenes.MeshSceneDraws(true, false) - shared;
        ulong extraWith = scenes.MeshSceneDraws(true, true) - scenes.MeshSceneDraws(false, true);
        Assert.True(shared > 0);
        Assert.True(extraWithout > 0, "the forward draws each material apart");
        Assert.True(extraWithout < 2 * (Cubes - 1), "the prepass joins them");
        Assert.True(scenes.MeshSceneDraws(false, true) > shared, "the sun's cascades do draw");
        Assert.Equal(extraWithout, extraWith);
    }

    /// The cubes drawn through a whole frame, as items or from a mesh scene.
    private sealed class Scenes : System.IDisposable
    {
        private readonly RenderFrameFixture m_fixture = new RenderFrameFixture(256, 256);
        private readonly MeshRenderer? m_meshes;
        private readonly ShadowSystem? m_shadows;
        private readonly RenderFrame? m_frame;
        private readonly StaticMesh m_cube = Primitives.Cube(1.0f);
        private readonly List<Material> m_own = [];
        private uint m_frameIndex;

        public Scenes()
        {
            m_meshes = m_fixture.MakeMeshRenderer();
            if (m_meshes == null)
            {
                return;
            }

            RendererRegistry registry = new RendererRegistry();
            registry.Register(m_meshes);
            m_shadows = new ShadowSystem(m_fixture.Device!, 2);
            Assert.True(ShadowSystem.Initialize().IsOk);
            m_frame = new RenderFrame(m_fixture.Device!, registry, 2, null, null, m_shadows);
            for (int n = 0; n < Cubes; n++)
            {
                m_own.Add(MaterialPresets.CreatePbr("own",
                    new Float4(n / (float)Cubes, 0.5f, 0.5f, 1.0f), 0.0f, 0.5f));
            }

            Ready = true;
        }

        public bool Ready { get; }

        public ulong ItemDraws(bool distinct, bool sun)
        {
            using ExtractedScene scene = new ExtractedScene();
            for (int n = 0; n < Cubes; n++)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.EntityId = (ulong)n + 1;
                data.World = WorldOf(n);
                data.WorldCenter = new Float3(n - 4.0f, 0, 0);
                data.WorldRadius = 1.0f;
                data.Mesh = m_cube;
                data.Material = MaterialOf(n, distinct);
                data.SortBatchKey = SortKeys.BatchKey(data.Mesh, data.Material);
                data.Category = RenderCategories.Opaque;
            }

            return Draws(scene, sun, null);
        }

        public ulong MeshSceneDraws(bool distinct, bool sun)
        {
            MeshScene meshes = new MeshScene();
            try
            {
                for (int n = 0; n < Cubes; n++)
                {
                    MeshObjectDescription description = new MeshObjectDescription
                    {
                        Mesh = m_cube,
                        Materials = new Material?[] { MaterialOf(n, distinct) },
                    };
                    _ = meshes.Add(description, WorldOf(n), m_cube.Bounds);
                }

                // The first frame uploads the scene; the second is measured.
                using ExtractedScene scene = new ExtractedScene();
                _ = Draws(scene, sun, meshes);
                return Draws(scene, sun, meshes);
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

        private static Float4x4 WorldOf(int n) =>
            Float4x4.Translation(new Float3(n - 4.0f, 0, 0));

        private Material MaterialOf(int n, bool distinct) => m_own[distinct ? n : 0];

        private ulong Draws(ExtractedScene scene, bool sun, MeshScene? meshes)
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
}
