using Diligent.Core;
using Diligent.Engine.Composition;
using Diligent.Engine.Domain;
using Diligent.Heightfield.Resource;
using Diligent.Physics;
using Diligent.Resource;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics.Tests;

/// A heightfield body collides where its terrain is drawn: at its entity's scale, and on the rim
/// drawn around a hole.
[Collection("EnginePhysics")]
public sealed class PhysicsHeightfieldBodyTests
{
    /// Physics dropped every triangle at a cut sample, while the terrain draws a cell until all its
    /// samples are cut, shaping the rim at the bilinear mask's half: around one cut sample, ground
    /// was drawn where nothing collided.
    [Fact]
    public void AHolesDrawnRimCollidesAndTheCutItselfDoesNot()
    {
        Heightfield.Heightfield heightfield = new Heightfield.Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 4.0f);
        Flatten(heightfield);

        // The sample at the origin.
        heightfield.SetHole(32, 32, true);
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = AddHeightfieldGround(play, heightfield);
        play.Start();
        play.Step(1);

        // In each of the four cells around the cut, the corner away from it is drawn ground.
        float[][] corners =
        [
            [0.75f, 0.75f], [-0.75f, 0.75f], [0.75f, -0.75f], [-0.75f, -0.75f],
        ];
        foreach (float[] c in corners)
        {
            Assert.True(GroundAt(play, c[0], c[1], out float y), $"ground at {c[0]}, {c[1]}");
            Assert.True(Near(y, 2.0f, 0.02f), $"at {c[0]}, {c[1]}: {y}");
        }

        // At the cut sample, and close to it (the mask above one half), there is nothing.
        Assert.False(GroundAt(play, 0.0f, 0.0f, out _), "nothing at the cut");
        Assert.False(GroundAt(play, 0.15f, 0.15f, out _), "nothing beside the cut");

        // Far from it, the heightfield as ever.
        Assert.True(GroundAt(play, 10.0f, 10.0f, out float far));
        Assert.True(Near(far, 2.0f, 0.02f), $"far ground at {far}");
    }

    /// A terrain entity scaled up collided at its unscaled size.
    [Fact]
    public void AHeightfieldTakesItsEntitysScale()
    {
        Heightfield.Heightfield heightfield = new Heightfield.Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 4.0f);
        Flatten(heightfield);
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle ground = AddHeightfieldGround(play, heightfield);
        Transform transform = play.Scene.GetLocalTransform(ground);
        transform.Scale = new Float3(2.0f, 3.0f, 2.0f);
        play.Scene.SetLocalTransform(ground, transform);
        play.Start();
        play.Step(1);

        // Past the unscaled 32 m half extent; a 2 m surface, three times as tall.
        Assert.True(GroundAt(play, 50.0f, 50.0f, out float y), "ground past the unscaled extent");
        Assert.True(Near(y, 6.0f, 0.06f), $"surface at {y}");
    }

    /// A heightfield collider's surface is a Ref&lt;Heightfield&gt;: the engine composition's
    /// heightfield domain registers its resource module, so it resolves in a project without
    /// terrain; physics' own domain brings its shapes and materials alone.
    [Fact]
    public void TheCompositionRegistersTheHeightfieldResourceAColliderNames()
    {
        bool found = false;
        foreach (DomainModule domain in EngineComposition.Modules)
        {
            foreach (ResourceModule module in domain.Resources)
            {
                found = found || ReferenceEquals(module, HeightfieldResources.Module);
            }
        }

        Assert.True(found);
        foreach (ResourceModule module in PhysicsDomain.Module.Resources)
        {
            Assert.False(ReferenceEquals(module, HeightfieldResources.Module));
        }

        // Its managers come as scene contributions.
        Assert.False(PhysicsDomain.Module.HasScene);
    }

    private static bool Near(float a, float b, float epsilon) => Abs(a - b) <= epsilon;

    /// A flat 65x65 heightfield (1 m cells over 64 m, centred) at world Y = 2.
    private static void Flatten(Heightfield.Heightfield heightfield)
    {
        ushort flat = heightfield.WorldYToSample(2.0f);
        System.Span<ushort> samples = heightfield.Samples;
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = flat;
        }
    }

    private static EntityHandle AddHeightfieldGround(PhysicsPlayScene play,
        Heightfield.Heightfield heightfield)
    {
        EntityHandle ground = play.Scene.CreateEntity("heightfield");
        ref RigidBodyComponent body = ref play.Bodies.Add(ground);
        body.Motion = MotionKind.Static;
        body.Layer = PhysicsLayer.Static;
        body.Shape = ShapeKind.Heightfield;
        body.Heightfield.SetDirect(heightfield);
        return ground;
    }

    private static bool GroundAt(PhysicsPlayScene play, float x, float z, out float y)
    {
        y = 0.0f;
        if (!play.Physics.World!.RayCast(new Float3(x, 50.0f, z), new Float3(0, -1, 0), 100.0f,
            out RayHit hit))
        {
            return false;
        }

        y = hit.Position.Y;
        return true;
    }
}
