using Diligent.Core;

using static Diligent.Core.Math;

namespace Diligent.Physics.Tests;

/// What every world test is built out of.
///
/// The Beef wrote the descriptions as mixins so what they handed back lived in the CALLER'S scope:
/// a body description owns its shape list, and a helper that allocated one would have handed the
/// caller a thing to free. In C# the collector owns them, so they are plain methods.
internal static class PhysicsFixture
{
    public const float Step = 1.0f / 60.0f;

    public static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    /// A wide static slab with its top face at y = nought.
    public static BodyDesc FloorDesc()
    {
        BodyDesc floor = new BodyDesc
        {
            Motion = MotionKind.Static,
            Layer = PhysicsLayer.Static,
            Position = new Float3(0.0f, -0.5f, 0.0f),
        };

        ShapeDesc slab = new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(50.0f, 0.5f, 50.0f),
        };
        floor.Shapes.Add(slab);
        return floor;
    }

    /// A unit box centred at a height.
    public static BodyDesc BoxAt(float y, MotionKind motion = MotionKind.Dynamic)
    {
        BodyDesc desc = new BodyDesc
        {
            Motion = motion,
            Layer = (motion == MotionKind.Static) ? PhysicsLayer.Static : PhysicsLayer.Dynamic,
            Position = new Float3(0.0f, y, 0.0f),
        };

        ShapeDesc cube = new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(0.5f, 0.5f, 0.5f),
        };
        desc.Shapes.Add(cube);
        return desc;
    }

    /// A world with nothing but a floor in it.
    public static PhysicsWorld FlatWorld()
    {
        PhysicsWorld world = new PhysicsWorld();
        _ = world.CreateBody(FloorDesc());
        return world;
    }

    /// Steps a number of times, which is what letting something settle means here.
    public static void Simulate(PhysicsWorld world, int steps)
    {
        for (int i = 0; i < steps; i++)
        {
            world.Step(Step);
        }
    }

    /// A cooked shape as a body carries it: the geometry, and the cache unless `withCache` is
    /// false.
    public static ShapeDesc CookedDesc(CookedShape cooked, bool withCache = true)
    {
        ShapeDesc shape = new ShapeDesc
        {
            Kind = ShapeKind.Cooked,
            Geometry = cooked.Geometry.View,
        };
        if (withCache)
        {
            shape.Cache = cooked.Cache;
        }

        return shape;
    }
}
