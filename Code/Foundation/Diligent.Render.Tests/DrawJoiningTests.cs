using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RHI;
using Diligent.Shaders;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// Objects whose materials differ, drawn as one wherever a pass draws them alike: eight cubes of
/// one mesh, counted by the device's draws.
public sealed class DrawJoiningTests
{
    private const int CubeCount = 8;

    /// Cubes whose materials differ by their constants alone are drawn in every pass as cubes of one
    /// material are: the prepass and a shadow cascade bind no material for a plain opaque mesh, and
    /// the forward reads each one's constants from the material table.
    [Fact]
    public void ItemsOfMaterialsThatDifferByConstantsDrawAsOne()
    {
        using Scenes scenes = new Scenes();
        if (!scenes.Ready)
        {
            return;
        }

        ulong shared = scenes.ItemDraws(Cubes.Shared, false);
        Assert.True(shared > 0);
        Assert.Equal(shared, scenes.ItemDraws(Cubes.Own, false));
        ulong lit = scenes.ItemDraws(Cubes.Shared, true);
        Assert.True(lit > shared, "the sun's cascades do draw");
        Assert.Equal(lit, scenes.ItemDraws(Cubes.Own, true));
    }

    /// Drawn by a shader that does not read the table, each material binds a buffer of its own: the
    /// forward draws them apart, and so does the prepass, whose ranges it reuses; the cascades
    /// still join them, so a material each costs the same with the sun's shadow as without.
    [Fact]
    public void ItemsOfAShaderWithItsOwnBufferDrawApartInTheForwardAndJoinInAShadow()
    {
        using Scenes scenes = new Scenes();
        if (!scenes.Ready)
        {
            return;
        }

        ulong extraWithout = scenes.ItemDraws(Cubes.OwnBuffer, false)
            - scenes.ItemDraws(Cubes.SharedBuffer, false);
        ulong extraWith = scenes.ItemDraws(Cubes.OwnBuffer, true)
            - scenes.ItemDraws(Cubes.SharedBuffer, true);
        Assert.Equal(2u * (CubeCount - 1), extraWithout);
        Assert.Equal(extraWithout, extraWith);
    }

    /// As for items, from a retained mesh scene. An object's overrides are constants too: each
    /// object with its own still draws with the rest.
    [Fact]
    public void AMeshScenesObjectsOfMaterialsThatDifferByConstantsDrawAsOne()
    {
        using Scenes scenes = new Scenes();
        if (!scenes.Ready)
        {
            return;
        }

        ulong shared = scenes.MeshSceneDraws(Cubes.Shared, false);
        Assert.True(shared > 0);
        Assert.Equal(shared, scenes.MeshSceneDraws(Cubes.Own, false));
        Assert.Equal(shared, scenes.MeshSceneDraws(Cubes.Overridden, false));
        ulong lit = scenes.MeshSceneDraws(Cubes.Shared, true);
        Assert.True(lit > shared, "the sun's cascades do draw");
        Assert.Equal(lit, scenes.MeshSceneDraws(Cubes.Own, true));
    }

    /// With a buffer a material, a mesh scene's forward draws them apart; its prepass joins them,
    /// so the extra is a forward's alone.
    [Fact]
    public void AMeshScenesObjectsOfAShaderWithItsOwnBufferDrawApartInTheForwardAlone()
    {
        using Scenes scenes = new Scenes();
        if (!scenes.Ready)
        {
            return;
        }

        ulong extraWithout = scenes.MeshSceneDraws(Cubes.OwnBuffer, false)
            - scenes.MeshSceneDraws(Cubes.SharedBuffer, false);
        ulong extraWith = scenes.MeshSceneDraws(Cubes.OwnBuffer, true)
            - scenes.MeshSceneDraws(Cubes.SharedBuffer, true);
        Assert.Equal((ulong)(CubeCount - 1), extraWithout);
        Assert.Equal(extraWithout, extraWith);
    }

    /// Each one's wind is in the table too, in the row before its constants, so materials that sway
    /// by winds of their own draw as one does, in the prepass and the forward; from their own
    /// buffers they draw apart in both.
    [Fact]
    public void MaterialsThatSwayByTheirOwnWindDrawAsOne()
    {
        using Scenes scenes = new Scenes();
        if (!scenes.Ready)
        {
            return;
        }

        Assert.Equal(scenes.ItemDraws(Cubes.SharedSway, false),
            scenes.ItemDraws(Cubes.OwnSway, false));
        Assert.Equal(scenes.ItemDraws(Cubes.SharedBufferSway, false) + (2u * (CubeCount - 1)),
            scenes.ItemDraws(Cubes.OwnBufferSway, false));

        // The constants' second row holds the roughness.
        MaterialTable table = scenes.Table;
        for (int n = 0; n < CubeCount; n++)
        {
            bool found = false;
            for (uint row = 0; ((row + 2) < table.RowCount) && !found; row++)
            {
                found = (table.Row(row).X == Scenes.StrengthOf(n)) && (table.Row(row).Y == 3.0f)
                    && (table.Row(row + 2).Y == Scenes.RoughnessOf(n));
            }

            Assert.True(found, $"material {n}'s wind is before its constants");
        }
    }

    /// Cut-outs, each with a threshold of its own, join in every pass from the table, the cascades
    /// with the rest, as items and from a mesh scene; from their own buffers they draw apart in the
    /// cascades too.
    [Fact]
    public void CutOutsWithThresholdsOfTheirOwnDrawAsOne()
    {
        using Scenes scenes = new Scenes();
        if (!scenes.Ready)
        {
            return;
        }

        ulong plain = scenes.ItemDraws(Cubes.SharedCut, false);
        ulong lit = scenes.ItemDraws(Cubes.SharedCut, true);
        Assert.True(lit > plain, "the sun's cascades do draw");
        Assert.Equal(plain, scenes.ItemDraws(Cubes.OwnCut, false));
        Assert.Equal(lit, scenes.ItemDraws(Cubes.OwnCut, true));
        ulong meshLit = scenes.MeshSceneDraws(Cubes.SharedCut, true);
        Assert.True(meshLit > scenes.MeshSceneDraws(Cubes.SharedCut, false));
        Assert.Equal(meshLit, scenes.MeshSceneDraws(Cubes.OwnCut, true));

        ulong extraWithout = scenes.ItemDraws(Cubes.OwnBufferCut, false)
            - scenes.ItemDraws(Cubes.SharedBufferCut, false);
        ulong extraWith = scenes.ItemDraws(Cubes.OwnBufferCut, true)
            - scenes.ItemDraws(Cubes.SharedBufferCut, true);
        Assert.True(extraWith > extraWithout);
    }

    /// What the eight cubes draw with.
    private enum Cubes
    {
        /// One material, its constants in the table.
        Shared,

        /// A material each.
        Own,

        /// One material, and an override of its roughness each.
        Overridden,

        /// The same two with a shader whose materials bind buffers of their own.
        SharedBuffer,
        OwnBuffer,

        /// As the four above, swaying.
        SharedSway,
        OwnSway,
        SharedBufferSway,
        OwnBufferSway,

        /// And as cut-outs.
        SharedCut,
        OwnCut,
        SharedBufferCut,
        OwnBufferCut,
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
        private readonly List<Material> m_bound = [];
        private readonly List<Material> m_sway = [];
        private readonly List<Material> m_boundSway = [];
        private readonly List<Material> m_cut = [];
        private readonly List<Material> m_boundCut = [];
        private uint m_frameIndex;

        public Scenes()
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
            for (int n = 0; n < CubeCount; n++)
            {
                Float4 color = new Float4(n / (float)CubeCount, 0.5f, 0.5f, 1.0f);
                m_own.Add(MaterialPresets.CreatePbr("own", color, 0.0f, 0.5f));
                m_bound.Add(MaterialPresets.CreatePbr("bound", color, 0.0f, 0.5f,
                    RenderFrameFixture.BufferShader));
                m_sway.Add(Swaying(n, "forward"));
                m_boundSway.Add(Swaying(n, RenderFrameFixture.BufferShader));
                m_cut.Add(CutOut(n, "forward"));
                m_boundCut.Add(CutOut(n, RenderFrameFixture.BufferShader));
            }

            Ready = true;
        }

        public bool Ready { get; }

        public MaterialTable Table => m_meshes!.Materials;

        public static float StrengthOf(int n) => 0.5f + n;

        public static float RoughnessOf(int n) => 0.125f * (n + 1);

        public ulong ItemDraws(Cubes cubes, bool sun)
        {
            using ExtractedScene scene = new ExtractedScene();
            for (int n = 0; n < CubeCount; n++)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.EntityId = (ulong)n + 1;
                data.World = WorldOf(n);
                data.WorldCenter = new Float3(n - 4.0f, 0, 0);
                data.WorldRadius = 1.0f;
                data.Mesh = m_cube;
                data.Material = MaterialOf(n, cubes);
                data.SortBatchKey = SortKeys.BatchKey(data.Mesh, data.Material);
                data.Category = (data.Material.Pipeline.BlendMode == BlendMode.Masked)
                    ? RenderCategories.Masked
                    : RenderCategories.Opaque;
            }

            return Draws(scene, sun, null);
        }

        public ulong MeshSceneDraws(Cubes cubes, bool sun)
        {
            MeshScene meshes = new MeshScene();
            try
            {
                for (int n = 0; n < CubeCount; n++)
                {
                    MeshObjectDescription description = new MeshObjectDescription
                    {
                        Mesh = m_cube,
                        Materials = new Material?[] { MaterialOf(n, cubes) },
                        EntityId = (ulong)n + 1,
                    };
                    if (cubes == Cubes.Overridden)
                    {
                        description.Overrides = new[]
                        {
                            new MaterialPropertyOverride
                            {
                                Name = "Roughness",
                                Size = sizeof(float),
                                Value = new Float4(0.125f * n, 0, 0, 0),
                            },
                        };
                        description.OverrideVersion = 1;
                    }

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

        private Material Swaying(int n, string shader)
        {
            Material material = MaterialPresets.CreatePbr("sway", new Float4(1, 1, 1, 1), 0.0f,
                RoughnessOf(n), shader);
            material.AddEffectGroup(m_fixture.Shaders!.EffectForFlag(ShaderFlags.Wind)!);
            material.SetDefaultFloat("Wind.Strength", StrengthOf(n));
            material.SetDefaultFloat("Wind.Speed", 3.0f);
            return material;
        }

        private static Material CutOut(int n, string shader)
        {
            Material material = MaterialPresets.CreatePbr("cut", new Float4(1, 1, 1, 1), 0.0f,
                0.5f, shader);
            material.Pipeline.BlendMode = BlendMode.Masked;
            material.SetDefaultFloat("AlphaCutoff", 0.1f * (n + 1));
            return material;
        }

        private Material MaterialOf(int n, Cubes cubes) => cubes switch
        {
            Cubes.Own => m_own[n],
            Cubes.OwnBuffer => m_bound[n],
            Cubes.SharedBuffer => m_bound[0],
            Cubes.OwnSway => m_sway[n],
            Cubes.SharedSway => m_sway[0],
            Cubes.OwnBufferSway => m_boundSway[n],
            Cubes.SharedBufferSway => m_boundSway[0],
            Cubes.OwnCut => m_cut[n],
            Cubes.SharedCut => m_cut[0],
            Cubes.OwnBufferCut => m_boundCut[n],
            Cubes.SharedBufferCut => m_boundCut[0],
            _ => m_own[0],
        };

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
