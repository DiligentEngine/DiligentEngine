using System;
using System.Collections.Generic;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RenderGraph;
using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// The distortion layer's place in a view's graph: declared only when the view draws something
/// that distorts, between the blended work and the tone map, and its draws handed the offset
/// image's format. What the passes draw is the backend probes' to answer.
public sealed class DistortionPassTests
{
    /// A view with nothing that distorts costs nothing: no offset image, no pass, no apply.
    [Fact]
    public void AViewWithNothingThatDistortsDeclaresNoDistortion()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using Setup setup = new Setup(fixture);
        using ExtractedScene scene = new ExtractedScene();
        setup.AddCube(scene);

        setup.Render(scene);

        Assert.True(Index(setup.Frame, "transparent") >= 0);
        Assert.Equal(-1, Index(setup.Frame, "distortion"));
        Assert.Equal(-1, Index(setup.Frame, "distortion.apply"));
        foreach (RenderGraphResource? resource in setup.Frame.Graph.Resources)
        {
            Assert.NotEqual("distortion.offsets", resource?.Name);
        }

        Assert.False(setup.Offsets.Resolved);
    }

    /// A distortion draw puts its pass after the blended work and the apply before the tone map,
    /// and its renderer is asked for draws into the offset image's format.
    [Fact]
    public void ADistortionDrawIsDeclaredBetweenTheBlendedWorkAndTheToneMap()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using Setup setup = new Setup(fixture);
        using ExtractedScene scene = new ExtractedScene();
        setup.AddCube(scene);
        setup.AddDistortion(scene);

        setup.Render(scene);

        int transparent = Index(setup.Frame, "transparent");
        int distortion = Index(setup.Frame, "distortion");
        int apply = Index(setup.Frame, "distortion.apply");
        int tonemap = Index(setup.Frame, "tonemap");
        Assert.True(transparent >= 0);
        Assert.True(distortion > transparent, $"distortion {distortion}, transparent {transparent}");
        Assert.True(apply > distortion, $"apply {apply}, distortion {distortion}");
        Assert.True(tonemap > apply, $"tonemap {tonemap}, apply {apply}");

        Assert.True(setup.Offsets.Resolved);
        Assert.Equal(ForwardPass.DistortionOffsetFormat, setup.Offsets.ColorFormat);
    }

    /// Without the pass that applies it, a distortion draw is left out rather than drawn into an
    /// image nobody reads.
    [Fact]
    public void WithoutTheApplyPassADistortionDrawIsLeftOut()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using Setup setup = new Setup(fixture, withDistortionPass: false);
        using ExtractedScene scene = new ExtractedScene();
        setup.AddCube(scene);
        setup.AddDistortion(scene);

        setup.Render(scene);

        Assert.Equal(-1, Index(setup.Frame, "distortion"));
        Assert.False(setup.Offsets.Resolved);
    }

    private static int Index(RenderFrame frame, string name)
    {
        int index = 0;
        foreach (RenderGraphPass pass in frame.Graph.Passes)
        {
            if (pass.Name == name)
            {
                return index;
            }

            index++;
        }

        return -1;
    }

    /// A frame with a mesh renderer, the offset recorder, a tone map and, by default, the
    /// distortion pass.
    private sealed class Setup : IDisposable
    {
        private readonly RenderFrameFixture m_fixture;
        private readonly MeshRenderer m_meshRenderer;
        private readonly TonemapPass m_tonemap;
        private readonly DistortionPass? m_distortion;
        private readonly StaticMesh m_cube = Primitives.Cube(1.0f);
        private readonly Material m_material = new MaterialBuilder("lit").Shader("forward")
            .VertexLayout(VertexLayoutType.Mesh).Build();

        public Setup(RenderFrameFixture fixture, bool withDistortionPass = true)
        {
            m_fixture = fixture;

            m_meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
                fixture.PsoCache!, fixture.Materials!, 2);
            Assert.True(m_meshRenderer.Initialize().IsOk);

            RendererRegistry registry = new RendererRegistry();
            registry.Register(m_meshRenderer);
            registry.Register(Offsets);

            m_tonemap = new TonemapPass(fixture.Device!, fixture.Shaders!, 2);
            Assert.True(m_tonemap.Initialize().IsOk);

            Frame = new RenderFrame(fixture.Device!, registry, 2, null, m_tonemap);
            if (withDistortionPass)
            {
                m_distortion = new DistortionPass(fixture.Device!, fixture.Shaders!);
                Assert.True(m_distortion.Initialize().IsOk);
                Frame.SetDistortion(m_distortion);
            }
        }

        public RenderFrame Frame { get; }

        public OffsetRecorder Offsets { get; } = new OffsetRecorder();

        public void AddCube(ExtractedScene scene)
        {
            MeshRenderData data = scene.Add<MeshRenderData>();
            data.World = Core.Float4x4.Identity();
            data.Mesh = m_cube;
            data.Material = m_material;
            data.Category = RenderCategories.Opaque;
            data.WorldRadius = 1.0f;
        }

        public void AddDistortion(ExtractedScene scene)
        {
            SpriteRenderData data = scene.Add<SpriteRenderData>();
            data.WorldCenter = new Core.Float3(0, 0, 0);
            data.WorldRadius = 1.0f;
            data.Category = RenderCategories.Distortion;
            data.RendererId = Offsets.RendererId;
        }

        public void Render(ExtractedScene scene)
        {
            Frame.Begin(m_fixture.Encoder, 0);
            _ = Frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(), new ViewSettings(),
                m_fixture.ColorView, TextureFormat.BGRA8Unorm, 128, 128);
            Frame.End();
        }

        public void Dispose()
        {
            Frame.Dispose();
            m_distortion?.Dispose();
            m_tonemap.Dispose();
            m_meshRenderer.Dispose();
        }
    }

    /// Records the colour format its distortion draws were asked for, drawing nothing.
    private sealed class OffsetRecorder : Renderer
    {
        private static readonly ushort[] Categories = [RenderCategories.Distortion];

        public bool Resolved { get; private set; }

        public TextureFormat ColorFormat { get; private set; }

        public override ReadOnlySpan<ushort> SupportedCategories => Categories;

        public override void Resolve(RenderRecordContext context, ReadOnlySpan<DrawItem> items,
            List<ResolvedDraw> outDraws)
        {
            Resolved = true;
            ColorFormat = context.ColorFormat;
        }
    }
}
