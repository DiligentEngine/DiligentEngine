using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// Clamping a caster's depth onto the near plane suits a cascade: a tall caster toward the sun
/// past it still shadows. A spot's shadow clamped too, and a lamp's own housing around its light
/// landed on the near plane and shadowed the whole cone: a square under each post lamp.
public sealed class ShadowClampTests
{
    [Fact]
    public void TheSunsCascadesClampTheirCastersAndASpotsShadowDoesNot()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        ClampRecordingRenderer recorder = new ClampRecordingRenderer();
        RendererRegistry registry = new RendererRegistry();
        registry.Register(recorder);
        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);

        using ExtractedScene scene = new ExtractedScene();
        JunkRenderData caster = scene.Add<JunkRenderData>();
        caster.Category = RenderCategories.Opaque;
        caster.RendererId = recorder.RendererId;
        caster.WorldCenter = new Float3(0, 0, 0);
        caster.WorldRadius = 1.0f;
        DirectionalShadow sun = new DirectionalShadow
        {
            Direction = new Float3(0, -1, 0),
            Valid = true,
        };

        scene.SetDirectionalShadow(sun);
        LocalShadowCaster lamp = new LocalShadowCaster
        {
            Type = 2,
            PositionWS = new Float3(0, 3, 0),
            DirectionWS = new Float3(0, -1, 0),
            Range = 8.0f,
            OuterAngle = 0.6f,
        };

        scene.AddLocalShadowCaster(lamp);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();
        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        int cascades = 0;
        int locals = 0;
        foreach (ClampRecordingRenderer.PassRecord pass in recorder.Passes)
        {
            // A cascade clamps; a spot's tile does not.
            Assert.Equal(pass.Cascade, pass.Clamp);
            if (pass.Cascade)
            {
                cascades++;
            }
            else
            {
                locals++;
            }
        }

        // The sun's cascades drew, and the spot's tile drew.
        Assert.True(cascades >= 1);
        Assert.Equal(1, locals);
    }

    /// Notes each shadow pass it is asked to draw: whether the pass clamps its casters' depth,
    /// and whether it is a cascade's (which follows its view's level selection, so it carries
    /// the view) or a local light's tile (which carries none).
    private sealed class ClampRecordingRenderer : Renderer
    {
        private static readonly ushort[] Categories = [RenderCategories.Opaque];

        public List<PassRecord> Passes { get; } = [];

        public override ReadOnlySpan<ushort> SupportedCategories => Categories;

        public override void Resolve(RenderRecordContext context, ReadOnlySpan<DrawItem> items,
            List<ResolvedDraw> outDraws)
        {
        }

        public override void ResolveDepthOnly(RenderRecordContext context,
            ReadOnlySpan<DrawItem> items, List<ResolvedDraw> outDraws)
        {
            if (!context.DepthPrepass)
            {
                Passes.Add(new PassRecord(context.View != null, context.ClampShadowCasters));
            }
        }

        /// One recorded pass. A NAMED struct where the Beef used a tuple, which C# has but
        /// names nothing in.
        internal readonly struct PassRecord
        {
            public PassRecord(bool cascade, bool clamp)
            {
                Cascade = cascade;
                Clamp = clamp;
            }

            public bool Cascade { get; }

            public bool Clamp { get; }
        }
    }
}
