using System;
using Xunit;

using static JoltC.JoltCNative;

namespace JoltC.Tests;

/// Drives the binding against the real joltc, by running a physics simulation.
///
/// The binding is generated, so what needs proving is not that 1,201 declarations were typed
/// out: `generate.py --audit` proves they are all there. What needs proving is that the shapes
/// the generator CHOSE are right, and the only honest way to show that is to build a world, drop
/// a body into it, step it, and read back a position that obeys gravity. A wrong struct layout or
/// a `bool` of the wrong width does not fail at the call; it fails as a body that never moves,
/// or a world that will not start.
///
/// Jolt is global state: JPH_Init and JPH_Shutdown are process wide and a factory is registered
/// inside them, so every case here runs under one collection and one fixture rather than
/// initialising the library per case.
[Collection("Jolt")]
public unsafe class BindingTests : IClassFixture<JoltFixture>
{
    /// Two object layers, which is the smallest arrangement with anything to say: moving
    /// bodies collide with static ones, and static bodies do not collide with each other.
    private const uint LayerStatic = 0;
    private const uint LayerMoving = 1;
    private const uint ObjectLayers = 2;
    private const uint BroadPhaseLayers = 2;

    [Fact]
    public void TheLibraryIsInitialisedAndTheConstantsAreTheHeaders()
    {
        // The fixture called JPH_Init; this is the evidence it took, since a world cannot be
        // built without it and the next case builds one.
        Assert.Equal(1.0e-4f, JoltCConstants.JPH_DEFAULT_COLLISION_TOLERANCE);
        Assert.Equal(1.0e-4f, JoltCConstants.JPH_DEFAULT_PENETRATION_TOLERANCE);
        Assert.Equal(0.05f, JoltCConstants.JPH_DEFAULT_CONVEX_RADIUS);
        Assert.Equal(0.02f, JoltCConstants.JPH_CAPSULE_PROJECTION_SLOP);
        Assert.Equal(2048, JoltCConstants.JPH_MAX_PHYSICS_JOBS);
        Assert.Equal(8, JoltCConstants.JPH_MAX_PHYSICS_BARRIERS);
        Assert.Equal(uint.MaxValue, JoltCConstants.JPH_INVALID_COLLISION_GROUP_ID);
        Assert.Equal(uint.MaxValue, JoltCConstants.JPH_INVALID_COLLISION_SUBGROUP_ID);
        Assert.Equal(MathF.PI, JoltCConstants.JPH_M_PI, 6);
    }

    /// The shapes, which are the simplest thing in the library that returns a handle and
    /// answers a question about itself.
    [Fact]
    public void ShapesReportTheirOwnGeometry()
    {
        JPH_SphereShape* sphere = JPH_SphereShape_Create(2.5f);
        Assert.True(sphere != null);
        try
        {
            Assert.Equal(2.5f, JPH_SphereShape_GetRadius(sphere));

            // Every shape is a JPH_Shape, which is the inheritance the opaque handles encode
            // by being separate types a caller casts between deliberately.
            JPH_Shape* asShape = (JPH_Shape*)sphere;
            Assert.Equal(JPH_ShapeType.JPH_ShapeType_Convex, JPH_Shape_GetType(asShape));
            Assert.Equal(JPH_ShapeSubType.JPH_ShapeSubType_Sphere,
                JPH_Shape_GetSubType(asShape));

            // A sphere of radius 2.5 has volume 4/3 pi r^3.
            float expected = 4.0f / 3.0f * MathF.PI * 2.5f * 2.5f * 2.5f;
            Assert.Equal(expected, JPH_Shape_GetVolume(asShape), 2);
        }
        finally
        {
            JPH_Shape_Destroy((JPH_Shape*)sphere);
        }

        JPH_Vec3 halfExtent = new JPH_Vec3 { x = 1.0f, y = 2.0f, z = 3.0f };
        JPH_BoxShape* box = JPH_BoxShape_Create(&halfExtent, JoltCConstants.JPH_DEFAULT_CONVEX_RADIUS);
        Assert.True(box != null);
        try
        {
            JPH_Vec3 back = default;
            JPH_BoxShape_GetHalfExtent(box, &back);

            // The vector struct read back field for field, which is the layout check that
            // everything else in the suite rests on.
            Assert.Equal(1.0f, back.x);
            Assert.Equal(2.0f, back.y);
            Assert.Equal(3.0f, back.z);

            // 2x4x6.
            Assert.Equal(48.0f, JPH_Shape_GetVolume((JPH_Shape*)box), 1);
        }
        finally
        {
            JPH_Shape_Destroy((JPH_Shape*)box);
        }
    }

    /// A shape's bounding box, which returns a struct holding two vectors: a deeper layout than
    /// a single vector and read back through a pointer the caller owns.
    [Fact]
    public void AShapesLocalBoundsComeBackAsAnAABox()
    {
        JPH_Vec3 halfExtent = new JPH_Vec3 { x = 1.0f, y = 2.0f, z = 3.0f };
        JPH_BoxShape* box = JPH_BoxShape_Create(&halfExtent, 0.0f);
        try
        {
            JPH_AABox bounds = default;
            JPH_Shape_GetLocalBounds((JPH_Shape*)box, &bounds);

            Assert.Equal(-1.0f, bounds.min.x, 3);
            Assert.Equal(-2.0f, bounds.min.y, 3);
            Assert.Equal(-3.0f, bounds.min.z, 3);
            Assert.Equal(1.0f, bounds.max.x, 3);
            Assert.Equal(2.0f, bounds.max.y, 3);
            Assert.Equal(3.0f, bounds.max.z, 3);
        }
        finally
        {
            JPH_Shape_Destroy((JPH_Shape*)box);
        }
    }

    /// The whole point: a world that starts, a body that falls, and a floor that stops it.
    ///
    /// This is the case that would fail on a wrong `JPH_PhysicsSystemSettings` layout, a `bool`
    /// marshalled four bytes wide, or a motion type enum off by one. None of those fail at the
    /// call site.
    [Fact]
    public void ABodyFallsUnderGravityAndLandsOnTheFloor()
    {
        using World world = new World();

        // A static floor at the origin, 100 x 1 x 100.
        JPH_Vec3 floorHalf = new JPH_Vec3 { x = 50.0f, y = 0.5f, z = 50.0f };
        JPH_BoxShape* floorShape = JPH_BoxShape_Create(&floorHalf, 0.0f);
        JPH_Vec3 floorAt = new JPH_Vec3 { x = 0.0f, y = -0.5f, z = 0.0f };
        JPH_Quat identity = Identity();
        JPH_BodyCreationSettings* floorSettings = JPH_BodyCreationSettings_Create3(
            (JPH_Shape*)floorShape, &floorAt, &identity, JPH_MotionType.JPH_MotionType_Static,
            LayerStatic);
        uint floor = JPH_BodyInterface_CreateAndAddBody(world.Bodies, floorSettings,
            JPH_Activation.JPH_Activation_DontActivate);
        JPH_BodyCreationSettings_Destroy(floorSettings);

        // A sphere dropped from ten metres up.
        JPH_SphereShape* ballShape = JPH_SphereShape_Create(0.5f);
        JPH_Vec3 ballAt = new JPH_Vec3 { x = 0.0f, y = 10.0f, z = 0.0f };
        JPH_BodyCreationSettings* ballSettings = JPH_BodyCreationSettings_Create3(
            (JPH_Shape*)ballShape, &ballAt, &identity, JPH_MotionType.JPH_MotionType_Dynamic,
            LayerMoving);
        uint ball = JPH_BodyInterface_CreateAndAddBody(world.Bodies, ballSettings,
            JPH_Activation.JPH_Activation_Activate);
        JPH_BodyCreationSettings_Destroy(ballSettings);

        Assert.NotEqual(floor, ball);
        Assert.NotEqual(0, JPH_BodyInterface_IsAdded(world.Bodies, floor));
        Assert.NotEqual(0, JPH_BodyInterface_IsAdded(world.Bodies, ball));

        // The floor is static and the ball is not, which is the motion type reaching Jolt.
        Assert.Equal(0, JPH_BodyInterface_IsActive(world.Bodies, floor));
        Assert.NotEqual(0, JPH_BodyInterface_IsActive(world.Bodies, ball));

        JPH_PhysicsSystem_OptimizeBroadPhase(world.System);

        float startHeight = HeightOf(world, ball);
        Assert.Equal(10.0f, startHeight, 2);

        // A quarter of a second at sixty hertz: enough to fall measurably, not enough to land.
        for (int i = 0; i < 15; i++)
        {
            Assert.Equal(JPH_PhysicsUpdateError.JPH_PhysicsUpdateError_None,
                JPH_PhysicsSystem_Update(world.System, 1.0f / 60.0f, 1, world.Jobs));
        }

        float falling = HeightOf(world, ball);
        Assert.True(falling < startHeight - 0.1f,
            $"the ball did not fall: {startHeight} to {falling}");

        // Gravity is about 9.81, so a quarter second of free fall is roughly 0.3 metres. This
        // is a loose bound on purpose: the exact figure is Jolt's business, and what is being
        // checked is that the body moved DOWN by a physically sensible amount.
        Assert.True(falling > startHeight - 1.0f,
            $"the ball fell implausibly far: {startHeight} to {falling}");

        // Then long enough to land and settle.
        for (int i = 0; i < 400; i++)
        {
            JPH_PhysicsSystem_Update(world.System, 1.0f / 60.0f, 1, world.Jobs);
        }

        float resting = HeightOf(world, ball);

        // Sitting on a floor whose top is y = 0, so its centre is one radius up.
        Assert.Equal(0.5f, resting, 1);

        // And it went to sleep, which only happens if the contact actually resolved.
        Assert.Equal(0, JPH_BodyInterface_IsActive(world.Bodies, ball));

        JPH_BodyInterface_RemoveAndDestroyBody(world.Bodies, ball);
        JPH_BodyInterface_RemoveAndDestroyBody(world.Bodies, floor);
        JPH_Shape_Destroy((JPH_Shape*)ballShape);
        JPH_Shape_Destroy((JPH_Shape*)floorShape);
    }

    /// Gravity is readable and writable, and a body obeys the new value. That is a vector going
    /// in and the same vector coming back out of the system's own state.
    [Fact]
    public void GravityIsReadBackAndObeyed()
    {
        using World world = new World();

        JPH_Vec3 gravity = default;
        JPH_PhysicsSystem_GetGravity(world.System, &gravity);
        Assert.Equal(0.0f, gravity.x, 3);
        Assert.True(gravity.y < -9.0f, $"default gravity {gravity.y}");
        Assert.Equal(0.0f, gravity.z, 3);

        // Sideways gravity, which nothing else would produce.
        JPH_Vec3 sideways = new JPH_Vec3 { x = 20.0f, y = 0.0f, z = 0.0f };
        JPH_PhysicsSystem_SetGravity(world.System, &sideways);

        JPH_Vec3 back = default;
        JPH_PhysicsSystem_GetGravity(world.System, &back);
        Assert.Equal(20.0f, back.x, 3);
        Assert.Equal(0.0f, back.y, 3);

        JPH_SphereShape* shape = JPH_SphereShape_Create(0.5f);
        JPH_Vec3 at = new JPH_Vec3 { x = 0.0f, y = 0.0f, z = 0.0f };
        JPH_Quat identity = Identity();
        JPH_BodyCreationSettings* settings = JPH_BodyCreationSettings_Create3(
            (JPH_Shape*)shape, &at, &identity, JPH_MotionType.JPH_MotionType_Dynamic,
            LayerMoving);
        uint body = JPH_BodyInterface_CreateAndAddBody(world.Bodies, settings,
            JPH_Activation.JPH_Activation_Activate);
        JPH_BodyCreationSettings_Destroy(settings);

        for (int i = 0; i < 30; i++)
        {
            JPH_PhysicsSystem_Update(world.System, 1.0f / 60.0f, 1, world.Jobs);
        }

        JPH_Vec3 position = default;
        JPH_BodyInterface_GetCenterOfMassPosition(world.Bodies, body, &position);

        // Pulled along positive X and barely at all in Y, which is the vector having gone in
        // the right way round rather than merely having been accepted.
        Assert.True(position.x > 0.5f, $"x {position.x} did not follow gravity");
        Assert.True(MathF.Abs(position.y) < 0.1f, $"y {position.y} moved anyway");

        JPH_BodyInterface_RemoveAndDestroyBody(world.Bodies, body);
        JPH_Shape_Destroy((JPH_Shape*)shape);
    }

    /// A velocity set and read back, which is how a game moves anything. Two vectors through
    /// the same interface in both directions.
    [Fact]
    public void AVelocitySetOnABodyComesBackAndMovesIt()
    {
        using World world = new World();

        JPH_SphereShape* shape = JPH_SphereShape_Create(0.5f);
        JPH_Vec3 at = new JPH_Vec3 { x = 0.0f, y = 0.0f, z = 0.0f };
        JPH_Quat identity = Identity();
        JPH_BodyCreationSettings* settings = JPH_BodyCreationSettings_Create3(
            (JPH_Shape*)shape, &at, &identity, JPH_MotionType.JPH_MotionType_Dynamic,
            LayerMoving);
        uint body = JPH_BodyInterface_CreateAndAddBody(world.Bodies, settings,
            JPH_Activation.JPH_Activation_Activate);
        JPH_BodyCreationSettings_Destroy(settings);

        // No gravity, so the only thing acting is the velocity set below.
        JPH_Vec3 none = default;
        JPH_PhysicsSystem_SetGravity(world.System, &none);

        JPH_Vec3 velocity = new JPH_Vec3 { x = 0.0f, y = 0.0f, z = 5.0f };
        JPH_BodyInterface_SetLinearVelocity(world.Bodies, body, &velocity);

        JPH_Vec3 readBack = default;
        JPH_BodyInterface_GetLinearVelocity(world.Bodies, body, &readBack);
        Assert.Equal(0.0f, readBack.x, 3);
        Assert.Equal(5.0f, readBack.z, 3);

        for (int i = 0; i < 60; i++)
        {
            JPH_PhysicsSystem_Update(world.System, 1.0f / 60.0f, 1, world.Jobs);
        }

        JPH_Vec3 position = default;
        JPH_BodyInterface_GetCenterOfMassPosition(world.Bodies, body, &position);

        // One second at five metres a second, give or take damping.
        Assert.True(position.z > 3.0f, $"z {position.z} after a second at 5 m/s");
        Assert.True(position.z < 5.5f, $"z {position.z} is further than it was pushed");

        JPH_BodyInterface_RemoveAndDestroyBody(world.Bodies, body);
        JPH_Shape_Destroy((JPH_Shape*)shape);
    }

    /// A quaternion through the body interface, which is four floats where the vectors are
    /// three: the case that catches a struct read one field short.
    [Fact]
    public void ARotationSetOnABodyComesBack()
    {
        using World world = new World();

        JPH_Vec3 half = new JPH_Vec3 { x = 1.0f, y = 1.0f, z = 1.0f };
        JPH_BoxShape* shape = JPH_BoxShape_Create(&half, 0.0f);
        JPH_Vec3 at = default;

        // A quarter turn about Y: (0, sin(45), 0, cos(45)).
        float half45 = MathF.PI / 4.0f;
        JPH_Quat quarter = new JPH_Quat
        {
            x = 0.0f,
            y = MathF.Sin(half45),
            z = 0.0f,
            w = MathF.Cos(half45),
        };

        JPH_BodyCreationSettings* settings = JPH_BodyCreationSettings_Create3(
            (JPH_Shape*)shape, &at, &quarter, JPH_MotionType.JPH_MotionType_Static,
            LayerStatic);
        uint body = JPH_BodyInterface_CreateAndAddBody(world.Bodies, settings,
            JPH_Activation.JPH_Activation_DontActivate);
        JPH_BodyCreationSettings_Destroy(settings);

        JPH_Quat back = default;
        JPH_BodyInterface_GetRotation(world.Bodies, body, &back);

        Assert.Equal(quarter.x, back.x, 4);
        Assert.Equal(quarter.y, back.y, 4);
        Assert.Equal(quarter.z, back.z, 4);
        Assert.Equal(quarter.w, back.w, 4);

        JPH_BodyInterface_RemoveAndDestroyBody(world.Bodies, body);
        JPH_Shape_Destroy((JPH_Shape*)shape);
    }

    /// A ray cast, which is the query a game makes most and the one that returns a result
    /// STRUCT the caller allocates. A hit on a body that is there and a miss where nothing is.
    [Fact]
    public void ARayCastHitsABodyAndMissesEmptySpace()
    {
        using World world = new World();

        JPH_Vec3 half = new JPH_Vec3 { x = 1.0f, y = 1.0f, z = 1.0f };
        JPH_BoxShape* shape = JPH_BoxShape_Create(&half, 0.0f);
        JPH_Vec3 at = new JPH_Vec3 { x = 0.0f, y = 0.0f, z = 0.0f };
        JPH_Quat identity = Identity();
        JPH_BodyCreationSettings* settings = JPH_BodyCreationSettings_Create3(
            (JPH_Shape*)shape, &at, &identity, JPH_MotionType.JPH_MotionType_Static,
            LayerStatic);
        uint body = JPH_BodyInterface_CreateAndAddBody(world.Bodies, settings,
            JPH_Activation.JPH_Activation_DontActivate);
        JPH_BodyCreationSettings_Destroy(settings);
        JPH_PhysicsSystem_OptimizeBroadPhase(world.System);

        JPH_NarrowPhaseQuery* query = JPH_PhysicsSystem_GetNarrowPhaseQuery(world.System);
        Assert.True(query != null);

        // Straight down the X axis at the box sitting on the origin.
        JPH_Vec3 origin = new JPH_Vec3 { x = -10.0f, y = 0.0f, z = 0.0f };
        JPH_Vec3 direction = new JPH_Vec3 { x = 20.0f, y = 0.0f, z = 0.0f };
        JPH_RayCastResult hit = default;
        byte found = JPH_NarrowPhaseQuery_CastRay(query, &origin, &direction, &hit,
            null, null, null);

        Assert.NotEqual(0, found);
        Assert.Equal(body, hit.bodyID);

        // The box's near face is at x = -1, so nine of the twenty units along.
        Assert.Equal(9.0f / 20.0f, hit.fraction, 2);

        // And a ray pointing away from everything hits nothing.
        JPH_Vec3 away = new JPH_Vec3 { x = 0.0f, y = 20.0f, z = 0.0f };
        JPH_Vec3 high = new JPH_Vec3 { x = 50.0f, y = 50.0f, z = 50.0f };
        JPH_RayCastResult nothing = default;
        Assert.Equal(0, JPH_NarrowPhaseQuery_CastRay(query, &high, &away, &nothing,
            null, null, null));

        JPH_BodyInterface_RemoveAndDestroyBody(world.Bodies, body);
        JPH_Shape_Destroy((JPH_Shape*)shape);
    }

    /// The layer tables, which decide what collides with what and are the one piece of setup a
    /// world cannot be built without. Two bodies on layers that do not collide pass through
    /// each other; the same two on layers that do, do not.
    [Fact]
    public void TheObjectLayerFilterDecidesWhatCollides()
    {
        // Moving against static collides, which is what the fixture's world enables, so a ball
        // dropped on the floor lands: proved in ABodyFallsUnderGravityAndLandsOnTheFloor.
        //
        // Here the ball is put on the STATIC layer instead, which does not collide with
        // itself, so it falls straight through the floor.
        using World world = new World();

        JPH_Vec3 floorHalf = new JPH_Vec3 { x = 50.0f, y = 0.5f, z = 50.0f };
        JPH_BoxShape* floorShape = JPH_BoxShape_Create(&floorHalf, 0.0f);
        JPH_Vec3 floorAt = new JPH_Vec3 { x = 0.0f, y = -0.5f, z = 0.0f };
        JPH_Quat identity = Identity();
        JPH_BodyCreationSettings* floorSettings = JPH_BodyCreationSettings_Create3(
            (JPH_Shape*)floorShape, &floorAt, &identity, JPH_MotionType.JPH_MotionType_Static,
            LayerStatic);
        uint floor = JPH_BodyInterface_CreateAndAddBody(world.Bodies, floorSettings,
            JPH_Activation.JPH_Activation_DontActivate);
        JPH_BodyCreationSettings_Destroy(floorSettings);

        // A DYNAMIC body on the static layer: it moves, but it collides with nothing on that
        // layer, the floor included.
        JPH_SphereShape* ballShape = JPH_SphereShape_Create(0.5f);
        JPH_Vec3 ballAt = new JPH_Vec3 { x = 0.0f, y = 5.0f, z = 0.0f };
        JPH_BodyCreationSettings* ballSettings = JPH_BodyCreationSettings_Create3(
            (JPH_Shape*)ballShape, &ballAt, &identity, JPH_MotionType.JPH_MotionType_Dynamic,
            LayerStatic);
        uint ball = JPH_BodyInterface_CreateAndAddBody(world.Bodies, ballSettings,
            JPH_Activation.JPH_Activation_Activate);
        JPH_BodyCreationSettings_Destroy(ballSettings);

        JPH_PhysicsSystem_OptimizeBroadPhase(world.System);

        for (int i = 0; i < 180; i++)
        {
            JPH_PhysicsSystem_Update(world.System, 1.0f / 60.0f, 1, world.Jobs);
        }

        // Straight through: well below the floor rather than resting at 0.5.
        float height = HeightOf(world, ball);
        Assert.True(height < -2.0f,
            $"the ball stopped at {height}, so the layer filter let it collide");

        JPH_BodyInterface_RemoveAndDestroyBody(world.Bodies, ball);
        JPH_BodyInterface_RemoveAndDestroyBody(world.Bodies, floor);
        JPH_Shape_Destroy((JPH_Shape*)ballShape);
        JPH_Shape_Destroy((JPH_Shape*)floorShape);
    }

    /// The physics settings struct, which is 30-odd fields of mixed int, float and bool. Read,
    /// change one, write, read again: if the layout were off, the field that came back would
    /// not be the one that went in.
    [Fact]
    public void ThePhysicsSettingsStructRoundTrips()
    {
        using World world = new World();

        JPH_PhysicsSettings settings = default;
        JPH_PhysicsSystem_GetPhysicsSettings(world.System, &settings);

        // Jolt's own defaults, so none of this is zero.
        Assert.True(settings.baumgarte > 0.0f, $"baumgarte {settings.baumgarte}");
        Assert.True(settings.numVelocitySteps > 0,
            $"velocity steps {settings.numVelocitySteps}");
        Assert.True(settings.numPositionSteps > 0,
            $"position steps {settings.numPositionSteps}");
        Assert.True(settings.speculativeContactDistance > 0.0f);

        // A value nothing else holds, written to one field in the middle of the struct.
        // These two are uint, not int: the generated struct says so, and the compiler is
        // the thing that told me rather than a wrong number at run time.
        uint wanted = settings.numVelocitySteps + 7;
        settings.numVelocitySteps = wanted;
        JPH_PhysicsSystem_SetPhysicsSettings(world.System, &settings);

        JPH_PhysicsSettings back = default;
        JPH_PhysicsSystem_GetPhysicsSettings(world.System, &back);
        Assert.Equal(wanted, back.numVelocitySteps);

        // And the fields either side of it did not move.
        Assert.Equal(settings.numPositionSteps, back.numPositionSteps);
        Assert.Equal(settings.baumgarte, back.baumgarte);
    }

    /// The SHAPE COOKING seam, which joltc itself does not expose: a shape's self describing
    /// binary state in and out of a blob, and its triangles.
    ///
    /// These eight entry points live in joltc-Beef's SECOND .bf file, and the generator read
    /// only the first, so they were silently absent until Physics asked for them. This case is
    /// what would have caught that, so it is here now rather than in the module above.
    [Fact]
    public void AShapeCooksToABlobAndBackAndGivesItsTriangles()
    {
        // A convex hull: cooking produces hulls and meshes, which are LEAF shapes, and the
        // save seam is documented for leaves only.
        JPH_Vec3* points = stackalloc JPH_Vec3[]
        {
            new JPH_Vec3 { x = 0, y = 0, z = 0 },
            new JPH_Vec3 { x = 1, y = 0, z = 0 },
            new JPH_Vec3 { x = 0, y = 1, z = 0 },
            new JPH_Vec3 { x = 0, y = 0, z = 1 },
        };

        JPH_ConvexHullShapeSettings* settings = JPH_ConvexHullShapeSettings_Create(points, 4,
            JoltCConstants.JPH_DEFAULT_CONVEX_RADIUS);
        Assert.True(settings != null);

        // The tolerance knob joltc's own create cannot reach, which is why the seam exists.
        jcb_convex_hull_settings_set_hull_tolerance(settings, 0.001f);

        JPH_ConvexHullShape* hull = JPH_ConvexHullShapeSettings_CreateShape(settings);
        JPH_ShapeSettings_Destroy((JPH_ShapeSettings*)settings);
        Assert.True(hull != null);

        try
        {
            JPH_Shape* shape = (JPH_Shape*)hull;

            // Saved, and the blob has bytes.
            jcb_blob* saved = jcb_shape_save(shape);
            Assert.True(saved != null);
            try
            {
                nuint size = jcb_blob_size(saved);
                Assert.True(size > 0, $"a saved hull is {size} bytes");
                void* data = jcb_blob_data(saved);
                Assert.True(data != null);

                // Restored: the CALLER owns what comes back.
                JPH_Shape* restored = jcb_shape_restore(data, size);
                Assert.True(restored != null);
                try
                {
                    // The same shape: a hull of the same volume.
                    Assert.Equal(JPH_Shape_GetVolume(shape), JPH_Shape_GetVolume(restored), 3);
                    Assert.Equal(JPH_ShapeSubType.JPH_ShapeSubType_ConvexHull,
                        JPH_Shape_GetSubType(restored));
                }
                finally
                {
                    JPH_Shape_Destroy(restored);
                }

                // Nonsense is REFUSED rather than indexed into Jolt's construct table: the
                // leading byte is checked before anything is read.
                byte* rubbish = stackalloc byte[] { 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE };
                Assert.True(jcb_shape_restore(rubbish, 8) == null);
                Assert.True(jcb_shape_restore(null, 0) == null);
            }
            finally
            {
                jcb_blob_destroy(saved);
            }

            // Its triangles, as float triples: three vertices, nine floats, per triangle.
            jcb_blob* triangles = jcb_shape_triangles(shape);
            Assert.True(triangles != null);
            try
            {
                nuint bytes = jcb_blob_size(triangles);
                int floats = (int)bytes / sizeof(float);
                Assert.True(floats >= 9, $"{floats} floats is less than one triangle");
                Assert.Equal(0, floats % 9);
            }
            finally
            {
                jcb_blob_destroy(triangles);
            }

            // And placed in the world, clipped to a box that contains it.
            JPH_Vec3 at = default;
            JPH_Quat rotation = Identity();
            JPH_Vec3 boxMin = new JPH_Vec3 { x = -10, y = -10, z = -10 };
            JPH_Vec3 boxMax = new JPH_Vec3 { x = 10, y = 10, z = 10 };
            jcb_blob* placed = jcb_shape_world_triangles(shape, &at, &rotation, &boxMin,
                &boxMax);
            Assert.True(placed != null);
            try
            {
                Assert.True(jcb_blob_size(placed) > 0);
            }
            finally
            {
                jcb_blob_destroy(placed);
            }

            // A box far from the shape touches nothing.
            JPH_Vec3 farMin = new JPH_Vec3 { x = 1000, y = 1000, z = 1000 };
            JPH_Vec3 farMax = new JPH_Vec3 { x = 1010, y = 1010, z = 1010 };
            jcb_blob* nothing = jcb_shape_world_triangles(shape, &at, &rotation, &farMin,
                &farMax);
            if (nothing != null)
            {
                Assert.Equal((nuint)0, jcb_blob_size(nothing));
                jcb_blob_destroy(nothing);
            }
        }
        finally
        {
            JPH_Shape_Destroy((JPH_Shape*)hull);
        }
    }

    private static JPH_Quat Identity()
        => new JPH_Quat { x = 0.0f, y = 0.0f, z = 0.0f, w = 1.0f };

    private static float HeightOf(World world, uint body)
    {
        JPH_Vec3 position = default;
        JPH_BodyInterface_GetCenterOfMassPosition(world.Bodies, body, &position);
        return position.y;
    }

    /// One physics world: the layer tables, the system and a job system, torn down in order.
    ///
    /// Jolt wants the broad phase layer mapping and the two filters set up BEFORE the system is
    /// created, and they have to outlive it, which is why they are owned here and not inline in
    /// a case.
    private sealed class World : IDisposable
    {
        private readonly JPH_BroadPhaseLayerInterface* m_broadPhase;
        private readonly JPH_ObjectLayerPairFilter* m_objectPairs;
        private readonly JPH_ObjectVsBroadPhaseLayerFilter* m_objectVsBroadPhase;

        public World()
        {
            m_objectPairs = JPH_ObjectLayerPairFilterTable_Create(ObjectLayers);

            // Moving collides with static and with itself; static does not collide with
            // static, which is what makes the layer filter case above mean something.
            JPH_ObjectLayerPairFilterTable_EnableCollision(m_objectPairs, LayerMoving,
                LayerStatic);
            JPH_ObjectLayerPairFilterTable_EnableCollision(m_objectPairs, LayerMoving,
                LayerMoving);

            m_broadPhase = JPH_BroadPhaseLayerInterfaceTable_Create(ObjectLayers,
                BroadPhaseLayers);
            JPH_BroadPhaseLayerInterfaceTable_MapObjectToBroadPhaseLayer(m_broadPhase,
                LayerStatic, 0);
            JPH_BroadPhaseLayerInterfaceTable_MapObjectToBroadPhaseLayer(m_broadPhase,
                LayerMoving, 1);

            m_objectVsBroadPhase = JPH_ObjectVsBroadPhaseLayerFilterTable_Create(
                m_broadPhase, BroadPhaseLayers, m_objectPairs, ObjectLayers);

            JPH_PhysicsSystemSettings settings = new JPH_PhysicsSystemSettings
            {
                maxBodies = 1024,
                numBodyMutexes = 0,
                maxBodyPairs = 1024,
                maxContactConstraints = 1024,
                broadPhaseLayerInterface = m_broadPhase,
                objectLayerPairFilter = m_objectPairs,
                objectVsBroadPhaseLayerFilter = m_objectVsBroadPhase,
            };

            System = JPH_PhysicsSystem_Create(&settings);
            if (System == null)
            {
                throw new InvalidOperationException("JPH_PhysicsSystem_Create answered null");
            }

            Bodies = JPH_PhysicsSystem_GetBodyInterface(System);

            JobSystemThreadPoolConfig jobs = new JobSystemThreadPoolConfig
            {
                maxJobs = (uint)JoltCConstants.JPH_MAX_PHYSICS_JOBS,
                maxBarriers = (uint)JoltCConstants.JPH_MAX_PHYSICS_BARRIERS,
                numThreads = 1,
            };
            Jobs = JPH_JobSystemThreadPool_Create(&jobs);
        }

        public JPH_PhysicsSystem* System { get; }

        public JPH_BodyInterface* Bodies { get; }

        public JPH_JobSystem* Jobs { get; }

        public void Dispose()
        {
            if (Jobs != null)
            {
                JPH_JobSystem_Destroy(Jobs);
            }

            if (System != null)
            {
                JPH_PhysicsSystem_Destroy(System);
            }

            // The filters and the layer table are owned by the system once it is created, so
            // they are not destroyed here: Jolt frees them with it.
        }
    }
}

/// JPH_Init registers a global factory and allocator, so it happens once for the assembly and
/// JPH_Shutdown once at the end. Two Inits without a Shutdown between them is not something
/// Jolt supports.
public sealed unsafe class JoltFixture : IDisposable
{
    public JoltFixture()
    {
        if (JoltCNative.JPH_Init() == 0)
        {
            throw new InvalidOperationException("JPH_Init failed");
        }
    }

    public void Dispose() => JoltCNative.JPH_Shutdown();
}

[CollectionDefinition("Jolt")]
public sealed class JoltCollection : ICollectionFixture<JoltFixture>;
