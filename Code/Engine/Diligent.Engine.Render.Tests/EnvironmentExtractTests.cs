using System;
using Diligent.Core;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Scenes;
using Diligent.Textures.Resource;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// The scene's environment reaching the snapshot: the sky product's IDENTITY and shape, and
/// the lighting dimmers beside it.
public sealed class EnvironmentExtractTests
{
    [Fact]
    public void TheSkyTextureProductCarriesItsIdentityAndCubeFlag()
    {
        using Scene scene = new Scene("s");
        EnvironmentSystem system = scene.AddSystem<EnvironmentSystem>();
        system.Environment.SkyMode = SkyMode.Cubemap;

        // A cube shaped product. No GPU objects are needed: the identity and the shape are
        // what extraction reads.
        using Texture sky = new Texture();
        sky.Adopt(null!, TextureHandle.Invalid, TextureViewHandle.Invalid,
            SamplerHandle.Invalid, 64, 64, TextureFormat.RGBA8Unorm, true);

        // A direct override; the picker and the serialized path bind by id instead.
        system.Environment.SkyTexture.SetDirect(sky);

        // The lighting dimmers ride the snapshot, one being full physical strength.
        system.Environment.IblDiffuseIntensity = 0.4f;
        system.Environment.IblSpecularIntensity = 0.7f;

        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractEnvironmentInto(scene, snapshot);
            SkySnapshot extracted = snapshot.Sky;
            Assert.Equal(SkyMode.Cubemap, extracted.Mode);
            Assert.Equal(sky.Uid, extracted.TextureUid);
            Assert.NotEqual(0ul, extracted.TextureUid);
            Assert.True(extracted.TextureIsCube);
            Assert.True(IsNear(extracted.IblDiffuseIntensity, 0.4f));
            Assert.True(IsNear(extracted.IblSpecularIntensity, 0.7f));
        }

        // No texture means NO identity, which leaves the lighting on its procedural source.
        system.Environment.SkyTexture = new Resource.Ref<Texture>(Guid.Empty);
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractEnvironmentInto(scene, snapshot);
            Assert.Equal(0ul, snapshot.Sky.TextureUid);
        }
    }

    /// The scene's render clock: it adds the scene's OWN delta, holds still at nought, and
    /// rides the snapshot.
    [Fact]
    public void TheSceneClockAddsTheScenesOwnDeltaAndRidesTheSnapshot()
    {
        using Scene scene = new Scene("s");
        RenderScene.AddRenderSceneManagers(scene);
        EnvironmentSystem? system = scene.GetSystem<EnvironmentSystem>();
        Assert.NotNull(system);
        scene.Start();
        Assert.Equal(0.0f, system.TimeSeconds);

        // The delta a scene is updated with is the one its manager composed, the context,
        // group and scene scales together: the clock adds exactly that, once a frame, keeping
        // last frame's value for the motion vectors.
        scene.Update(0.5f);
        Assert.True(IsNear(system.TimeSeconds, 0.5f));
        Assert.True(IsNear(system.PrevTimeSeconds, 0.0f));
        scene.Update(0.25f);
        Assert.True(IsNear(system.TimeSeconds, 0.75f));
        Assert.True(IsNear(system.PrevTimeSeconds, 0.5f));

        // A paused scene, whose scale takes the delta to nought, holds still.
        scene.Update(0.0f);
        Assert.True(IsNear(system.TimeSeconds, 0.75f));
        Assert.True(IsNear(system.PrevTimeSeconds, 0.75f));

        // The editor's editing scene ticks with simulation DISABLED, Simulate being what
        // enables it: the clock does not advance there, so a frozen world's grass stands still.
        scene.SetSimulationEnabled(false);
        scene.Update(0.5f);
        Assert.True(IsNear(system.TimeSeconds, 0.75f));
        Assert.True(IsNear(system.PrevTimeSeconds, 0.75f));
        scene.SetSimulationEnabled(true);
        scene.Update(0.5f);
        Assert.True(IsNear(system.TimeSeconds, 1.25f));
        scene.SetSimulationEnabled(false);
        scene.Update(0.5f);

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractEnvironmentInto(scene, snapshot);
        Assert.True(snapshot.HasTime);
        Assert.True(IsNear(snapshot.TimeSeconds, 1.25f));
        Assert.True(IsNear(snapshot.PrevTimeSeconds, 0.75f));

        // A scene without the system stamps none, and the frame's own clock stands in.
        using Scene bare = new Scene("bare");
        using ExtractedScene none = new ExtractedScene();
        RenderExtract.ExtractEnvironmentInto(bare, none);
        Assert.False(none.HasTime);
    }

    /// The scene's shadow reach rides the snapshot, so two scenes in one frame keep their own;
    /// and a shorter reach gives the near cascade smaller texels, which is what sharpens a
    /// roof's shadow on a wall.
    [Fact]
    public void TheScenesShadowReachRidesTheSnapshot()
    {
        using Scene scene = new Scene("reach");
        EnvironmentSystem system = scene.AddSystem<EnvironmentSystem>();
        system.Environment.ShadowDistance = 60.0f;
        system.Environment.ShadowCascadeSplit = 0.7f;
        system.Environment.ShadowFadeDistance = 8.0f;
        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractEnvironmentInto(scene, snapshot);
        Assert.Equal(60.0f, snapshot.ShadowSettings.Distance);
        Assert.Equal(0.7f, snapshot.ShadowSettings.CascadeSplit);
        Assert.Equal(8.0f, snapshot.ShadowSettings.FadeDistance);

        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 2, 0), new Float3(0, 2, -10),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 16.0f / 9.0f, 0.1f, 400.0f),
            FarZ = 400.0f,
        };
        Float3 sun = Normalized(new Float3(-0.17f, -0.87f, -0.47f));
        ShadowCascades wide = ShadowMath.ComputeCascades(camera, sun, 300.0f, 1024);
        ShadowCascades near = ShadowMath.ComputeCascades(camera, sun, 60.0f, 1024);
        Assert.True(near.TexelWorldSize[0] < (wide.TexelWorldSize[0] * 0.5f));

        // And a split nearer one gives the camera's surroundings more of the map.
        ShadowCascades logarithmic = ShadowMath.ComputeCascades(camera, sun, 60.0f, 1024, 1.0f);
        Assert.True(logarithmic.TexelWorldSize[0] < near.TexelWorldSize[0]);
    }
}
