using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render.Tests;

/// A light's shadow controls: extracted onto the shadow it casts, stored with the scene, and
/// read at their defaults from a record written before they existed.
public sealed class LightShadowControlTests
{
    [Fact]
    public void ALightsShadowControlsReachTheShadowItCasts()
    {
        using Scene scene = new Scene("shadows");
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        ref LightComponent sun = ref lights.Add(scene.CreateEntity("sun"));
        sun.CastsShadows = true;
        sun.ShadowNormalBias = 1.5f;
        sun.ShadowDepthBiasScale = 2.0f;
        sun.ShadowStrength = 0.4f;
        EntityHandle spotOwner = scene.CreateEntity("spot");
        ref LightComponent spot = ref lights.Add(spotOwner);
        spot.Type = LightType.Spot;
        spot.CastsShadows = true;
        spot.ShadowNormalBias = 0.5f;
        spot.ShadowDepthBiasScale = 3.0f;
        float outerAngle = spot.OuterAngle;
        scene.UpdateTransforms();

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractLightsInto(scene, snapshot);
        DirectionalShadow directional = snapshot.DirectionalShadowData;
        Assert.True(directional.Valid);
        Assert.True(IsNear(directional.NormalBias, 1.5f));

        // A scale of the default.
        Assert.True(IsNear(directional.DepthBias, ShadowBiasDefaults.DepthBias * 2.0f));
        Assert.True(IsNear(directional.Strength, 0.4f));
        Assert.Equal(2, snapshot.Lights.Length);

        // The forward shader's per light lerp, and the default: a full shadow.
        Assert.True(IsNear(snapshot.Lights[0].ShadowStrength, 0.4f));
        Assert.True(IsNear(snapshot.Lights[1].ShadowStrength, 1.0f));
        Assert.Equal(1, snapshot.LocalShadowCasters.Length);
        LocalShadowCaster caster = snapshot.LocalShadowCasters[0];
        Assert.True(IsNear(caster.NormalBias, 0.5f));
        Assert.True(IsNear(caster.DepthBias, ShadowBiasDefaults.LocalDepthBias * 3.0f));

        // A built atlas entry carries them: the depth bias as it is, the normal offset as world
        // units per unit of distance (its texels times the tile's texel size at distance one).
        GpuLocalShadow entry = ShadowMath.BuildSpotShadow(caster, 0, 2048, 512);
        Assert.True(IsNear(entry.DepthBias, ShadowBiasDefaults.LocalDepthBias * 3.0f));
        float fov = Min((outerAngle * 2.0f) + 0.05f, 3.0f);
        Assert.True(Abs(entry.NormalBiasPerDistance
            - (0.5f * 2.0f * Tan(fov * 0.5f) / 512.0f)) < 1e-6f);
    }

    [Fact]
    public void TheShadowControlsRoundTripWithTheScene()
    {
        using Scene source = new Scene("light_written");
        LightComponentManager sourceLights = source.AddSystem<LightComponentManager>();
        ref LightComponent written = ref sourceLights.Add(source.CreateEntity("sun"));
        written.ShadowNormalBias = 0.75f;
        written.ShadowDepthBiasScale = 1.5f;
        written.ShadowStrength = 0.25f;

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, source);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        using Scene loaded = new Scene("light_read");
        LightComponentManager lights = loaded.AddSystem<LightComponentManager>();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(1u, lights.ComponentCount);
        ref readonly LightComponent read = ref lights.Get(lights.Owners[0]);
        Assert.True(IsNear(read.ShadowNormalBias, 0.75f));
        Assert.True(IsNear(read.ShadowDepthBiasScale, 1.5f));
        Assert.True(IsNear(read.ShadowStrength, 0.25f));
    }

    /// A record written before the shadow controls (version 1) reads with them at their
    /// defaults, which are what it rendered with, and consumes nothing past its own fields.
    [Fact]
    public void AVersionOneRecordReadsTheShadowControlsDefaults()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            LightComponent v1 = new LightComponent
            {
                CastsShadows = true,
                Intensity = 3.0f,
            };

            // The version one fields, in their order: the current body up to castsShadows.
            uint type = (uint)v1.Type;
            SerializeValue(writer, "type", ref type);
            writer.Key("color");
            Serialize(writer, ref v1.Color);
            SerializeValue(writer, "intensity", ref v1.Intensity);
            SerializeValue(writer, "range", ref v1.Range);
            SerializeValue(writer, "innerAngle", ref v1.InnerAngle);
            SerializeValue(writer, "outerAngle", ref v1.OuterAngle);
            uint shadowUpdate = (uint)v1.ShadowUpdate;
            SerializeValue(writer, "shadowUpdate", ref shadowUpdate);
            SerializeValue(writer, "enabled", ref v1.Enabled);
            SerializeValue(writer, "castsShadows", ref v1.CastsShadows);
            uint written = 77;
            SerializeValue(writer, "trailing", ref written);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("light"), 1)]);
        LightComponent light = new LightComponent();
        light.Serialize(reader);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.True(light.CastsShadows);
        Assert.True(IsNear(light.Intensity, 3.0f));
        Assert.True(IsNear(light.ShadowStrength, 1.0f));
        Assert.True(IsNear(light.ShadowNormalBias, ShadowBiasDefaults.NormalBias));
        Assert.True(IsNear(light.ShadowDepthBiasScale, 1.0f));
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);

        // Nothing past the version one fields was consumed.
        Assert.Equal(77u, trailing);
    }

    /// The local shadow tiles go to the lights nearest the view. They went
    /// first come, first served in component order, so a lamp across the map could take them
    /// while the one beside the camera went without.
    [Fact]
    public void WithoutAViewTheFirstLightsThatFitTakeTheTiles()
    {
        using Scene scene = FiveTorches(new Scene("tiles"));
        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractLightsInto(scene, snapshot);
        List<int> which = Shadowed(snapshot);
        Assert.Equal(2, which.Count);
        Assert.Equal(0, which[0]);
        Assert.Equal(1, which[1]);
    }

    [Fact]
    public void WithAViewTheNearestLightsTakeTheTilesInTheOrderTheyCame()
    {
        using Scene scene = FiveTorches(new Scene("tiles"));
        using ExtractedScene snapshot = new ExtractedScene();

        // Inside the last one's reach, near the fourth.
        snapshot.SetViewOrigin(new Float3(39.0f, 3.0f, 0.0f));
        RenderExtract.ExtractLightsInto(scene, snapshot);
        List<int> which = Shadowed(snapshot);

        // The two nearest, and the earlier light takes the first entries.
        Assert.Equal(2, which.Count);
        Assert.Equal(3, which[0]);
        Assert.Equal(4, which[1]);
        Assert.Equal(0.0f, snapshot.Lights[3].ShadowIndex);
        Assert.Equal(6.0f, snapshot.Lights[4].ShadowIndex);
        Assert.Equal(2, snapshot.LocalShadowCasters.Length);
        Assert.True(Abs(snapshot.LocalShadowCasters[0].PositionWS.X - 30.0f) < 1e-4f);
        Assert.True(Abs(snapshot.LocalShadowCasters[1].PositionWS.X - 40.0f) < 1e-4f);

        // Walking past them to the far side changes which is nearer, not where their tiles are.
        using ExtractedScene later = new ExtractedScene();
        later.SetViewOrigin(new Float3(50.0f, 3.0f, 0.0f));
        RenderExtract.ExtractLightsInto(scene, later);

        // The same tiles.
        Assert.Equal(0.0f, later.Lights[3].ShadowIndex);
        Assert.Equal(6.0f, later.Lights[4].ShadowIndex);
    }

    [Fact]
    public void ASpotStillFitsWhereAPointNoLongerDoes()
    {
        using Scene scene = FiveTorches(new Scene("tiles"));
        EntityHandle entity = scene.CreateEntity("lantern");
        scene.SetLocalPosition(entity, new Float3(100.0f, 0.0f, 0.0f));
        ref LightComponent spot = ref scene.GetSystem<LightComponentManager>()!.Add(entity);
        spot.Type = LightType.Spot;
        spot.CastsShadows = true;
        scene.UpdateTransforms();

        using ExtractedScene snapshot = new ExtractedScene();
        snapshot.SetViewOrigin(new Float3(0.0f, 3.0f, 0.0f));
        RenderExtract.ExtractLightsInto(scene, snapshot);
        List<int> which = Shadowed(snapshot);

        // Two points and the far spot.
        Assert.Equal(3, which.Count);
        Assert.Equal(5, which[2]);
        Assert.Equal(12.0f, snapshot.Lights[5].ShadowIndex);
    }

    [Fact]
    public void TheStaticLayerHasABudgetOfItsOwn()
    {
        using Scene scene = FiveTorches(new Scene("tiles"));
        int n = 0;
        scene.GetSystem<LightComponentManager>()!.ForEachUnmarked(
            (ref LightComponent light, EntityHandle entity) =>
            {
                if (n++ >= 2)
                {
                    light.ShadowUpdate = ShadowUpdateMode.Static;
                }
            });

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractLightsInto(scene, snapshot);
        List<int> which = Shadowed(snapshot);

        // Two realtime, two of the three static.
        Assert.Equal(4, which.Count);
        Assert.Equal(2, which[2]);
        Assert.Equal(3, which[3]);
        Assert.True(snapshot.LocalShadowCasters[2].IsStatic);
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-6f;

    /// Five shadowed point lights in a row, ten metres apart, each in a scene of its own test;
    /// a point takes six of a layer's sixteen tiles, so two fit a layer.
    private static Scene FiveTorches(Scene scene)
    {
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        for (int i = 0; i < 5; i++)
        {
            EntityHandle entity = scene.CreateEntity("torch");
            scene.SetLocalPosition(entity, new Float3(10.0f * i, 0.0f, 0.0f));
            ref LightComponent light = ref lights.Add(entity);
            light.Type = LightType.Point;
            light.Range = 4.0f;
            light.CastsShadows = true;
        }

        scene.UpdateTransforms();
        return scene;
    }

    /// The indices of the lights given a shadow.
    private static List<int> Shadowed(ExtractedScene snapshot)
    {
        List<int> which = [];
        for (int i = 0; i < snapshot.Lights.Length; i++)
        {
            if (snapshot.Lights[i].ShadowIndex >= 0.0f)
            {
                which.Add(i);
            }
        }

        return which;
    }
}
