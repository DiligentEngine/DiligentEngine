using Diligent.Core;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Render.Tests;

/// RenderExtract.LightAt: how much light reaches a point. Every enabled light with the
/// renderer's falloff and cone, a shadow casting one stopped by what stands between (the
/// scene's ray query, faked here by a wall), plus the ambient. A game's light meter and a
/// guard's eye read it.
public sealed class LightAtTests
{
    [Fact]
    public void EachEnabledLightIsSummedByTheRenderersFalloffPlusTheAmbient()
    {
        using Scene scene = new Scene("lightAt");
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        EnvironmentSystem environment = scene.AddSystem<EnvironmentSystem>();
        environment.Environment.AmbientColor = new Color(1.0f, 1.0f, 1.0f, 1.0f);
        environment.Environment.AmbientIntensity = 0.1f;
        EntityHandle lampOwner = Place(scene, new Float3(0.0f, 2.0f, 0.0f));
        ref LightComponent lamp = ref lights.Add(lampOwner);
        lamp.Type = LightType.Point;
        lamp.Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);
        lamp.Intensity = 4.0f;
        lamp.Range = 10.0f;
        scene.UpdateTransforms();

        // Two metres below a lamp of range ten: d = 0.2, window (1 - d^4)^2 = 0.99680256, over
        // 4.
        float expected = (4.0f * 0.99680256f / (4.0f + 1e-4f)) + 0.1f;
        Float3 lit = RenderExtract.LightAt(scene, new Float3(0.0f, 0.0f, 0.0f));
        Assert.True(IsNear(lit.X, expected) && IsNear(lit.Y, expected) && IsNear(lit.Z, expected));

        // Past its range: the ambient alone.
        Assert.True(IsNear(RenderExtract.LightAt(scene, new Float3(0.0f, 2.0f, 12.0f)).X, 0.1f));

        // Switched off: the ambient alone.
        lights.Edit(lampOwner).Enabled = false;
        Assert.True(IsNear(RenderExtract.LightAt(scene, new Float3(0.0f, 0.0f, 0.0f)).X, 0.1f));
    }

    [Fact]
    public void ASpotsConeIsFullInsideTheInnerAngleAndNothingPastTheOuter()
    {
        using Scene scene = new Scene("lightAt.spot");
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();

        // Pointing straight down: forward is -Z, turned a quarter about X.
        ref LightComponent spot = ref lights.Add(Place(scene, new Float3(0.0f, 0.0f, 0.0f),
            Quaternion.FromAxisAngle(new Float3(1, 0, 0), -1.5707963f)));
        spot.Type = LightType.Spot;
        spot.Intensity = 1.0f;

        // No range falloff: the cone alone.
        spot.Range = 0.0f;
        spot.InnerAngle = 0.3f;
        spot.OuterAngle = 0.5f;
        scene.UpdateTransforms();

        // On the axis, and outside.
        Assert.True(IsNear(RenderExtract.LightAt(scene, new Float3(0.0f, -2.0f, 0.0f)).X, 1.0f));
        Assert.True(IsNear(RenderExtract.LightAt(scene,
            new Float3(2.0f * Tan(0.7f), -2.0f, 0.0f)).X, 0.0f));

        // In the edge.
        float edge = RenderExtract.LightAt(scene, new Float3(2.0f * Tan(0.4f), -2.0f, 0.0f)).X;
        Assert.True((edge > 0.1f) && (edge < 0.9f));
    }

    [Fact]
    public void AWallStopsAShadowCastingLightByItsStrengthAndOneWithoutShadowsShinesThrough()
    {
        using Scene scene = new Scene("lightAt.wall");
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();

        // Across x = 1.
        Wall wall = scene.AddSystem<Wall>();
        EntityHandle lampOwner = Place(scene, new Float3(2.0f, 0.0f, 0.0f));
        ref LightComponent lamp = ref lights.Add(lampOwner);
        lamp.Type = LightType.Point;

        // No range: the shader applies no falloff at all, so 4 arrives.
        lamp.Range = 0.0f;
        lamp.Intensity = 4.0f;
        scene.UpdateTransforms();
        Float3 here = new Float3(0.0f, 0.0f, 0.0f);

        // No shadows: the wall does not matter, as it does not on screen.
        Assert.True(IsNear(RenderExtract.LightAt(scene, here).X, 4.0f));
        lights.Edit(lampOwner).CastsShadows = true;
        Assert.True(IsNear(RenderExtract.LightAt(scene, here).X, 0.0f));

        // A light shadow: three quarters still arrive.
        lights.Edit(lampOwner).ShadowStrength = 0.25f;
        Assert.True(IsNear(RenderExtract.LightAt(scene, here).X, 3.0f));

        // On the lamp's side of the wall nothing stands between.
        lights.Edit(lampOwner).ShadowStrength = 1.0f;
        Assert.True(RenderExtract.LightAt(scene, new Float3(1.5f, 0.0f, 0.0f)).X > 1.0f);

        // The caller's collision groups reach the ray.
        _ = RenderExtract.LightAt(scene, here, 0x5);
        Assert.Equal(0x5u, wall.LastMask);
    }

    [Fact]
    public void ADirectionalLightReachesEverywhereUnlessSomethingStandsTowardIt()
    {
        using Scene scene = new Scene("lightAt.sun");
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        Wall wall = scene.AddSystem<Wall>();

        // Shining along +X (forward -Z, turned a quarter about Y), so the way to it is -X.
        ref LightComponent sun = ref lights.Add(Place(scene, new Float3(0.0f, 0.0f, 0.0f),
            Quaternion.FromAxisAngle(new Float3(0, 1, 0), -1.5707963f)));
        sun.Type = LightType.Directional;
        sun.Intensity = 0.5f;
        sun.CastsShadows = true;
        scene.UpdateTransforms();

        // Behind, along the light: no matter.
        wall.WallX = 5.0f;
        Assert.True(IsNear(RenderExtract.LightAt(scene, new Float3(0.0f, 0.0f, 0.0f)).X, 0.5f));

        // Between the point and the light.
        wall.WallX = -5.0f;
        Assert.True(IsNear(RenderExtract.LightAt(scene, new Float3(0.0f, 0.0f, 0.0f)).X, 0.0f));
    }

    /// GpuLight.FalloffAt against hand worked values of the forward shader's range window and
    /// spot cone.
    [Fact]
    public void TheFalloffMatchesTheForwardShadersRangeWindowAndSpotCone()
    {
        GpuLight point = new GpuLight
        {
            Type = 1.0f,
            PositionWS = new Float3(0.0f, 2.0f, 0.0f),
            Range = 10.0f,
        };

        // d = 0.2 of the range: window (1 - d^4)^2 = 0.99680256, over dist^2 (+1e-4 as in the
        // shader).
        Assert.True(IsNear(point.FalloffAt(new Float3(0, 0, 0)), 0.99680256f / 4.0001f));

        // At the range: none.
        Assert.True(IsNear(point.FalloffAt(new Float3(0, 12.0f, 0)), 0.0f));

        // No range: the shader answers one, with no inverse square either.
        point.Range = 0.0f;
        Assert.True(IsNear(point.FalloffAt(new Float3(0, 0, 0)), 1.0f));

        GpuLight spot = new GpuLight
        {
            Type = 2.0f,
            DirectionWS = new Float3(0.0f, -1.0f, 0.0f),
            InnerCos = Cos(0.3f),
            OuterCos = Cos(0.5f),
        };

        // The axis, and outside.
        Assert.True(IsNear(spot.FalloffAt(new Float3(0, -2.0f, 0)), 1.0f));
        Assert.True(IsNear(spot.FalloffAt(new Float3(2.0f * Tan(0.7f), -2.0f, 0)), 0.0f));

        // Directional: everywhere alike.
        GpuLight sun = new GpuLight();
        Assert.True(IsNear(sun.FalloffAt(new Float3(5, 5, 5)), 1.0f));
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-4f;

    private static EntityHandle Place(Scene scene, Float3 at) =>
        Place(scene, at, Quaternion.Identity);

    private static EntityHandle Place(Scene scene, Float3 at, Quaternion rotation)
    {
        EntityHandle entity = scene.CreateEntity();
        scene.SetLocalTransform(entity, new Transform
        {
            Position = at,
            Rotation = rotation,
            Scale = new Float3(1, 1, 1),
        });
        return entity;
    }

    /// A wall across the plane x = WallX, answered as the scene's solid surface ray query (the
    /// seam physics fills in a running game). It remembers the group mask it was asked with.
    private sealed class Wall : SceneSystem, ISceneRayQuery
    {
        public float WallX = 1.0f;
        public uint LastMask;

        public override ISceneRayQuery AsRayQuery => this;

        public bool CastRay(Float3 origin, Float3 direction, float maxDistance, uint groupMask,
            out SceneRayHit outHit)
        {
            outHit = default;
            LastMask = groupMask;
            if (Abs(direction.X) < 1.0e-6f)
            {
                return false;
            }

            float t = (WallX - origin.X) / direction.X;
            if ((t < 0.0f) || (t > maxDistance))
            {
                return false;
            }

            outHit.Distance = t;
            outHit.Position = origin + (direction * t);
            return true;
        }
    }
}
