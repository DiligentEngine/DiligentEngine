using Diligent.Core;
using Particles;

namespace Diligent.Samples.ParticleFX;

/// Every effect the showcase runs, one builder per cell.
///
/// Each is a plain function over a caller owned effect rather than a factory, because the point
/// of the grid is COMPARISON: two cells can share a builder and differ only in the material,
/// which is what the two mesh cells do.
public static class ShowcaseEffects
{
    /// Additive soft dots on a fast cone: the baseline billboard system.
    public static void Fountain(ParticleEffect effect)
    {
        ParticleSystem system = effect.AddSystem(30000);
        system.Name = "fountain";
        system.BlendMode = ParticleBlendMode.Additive;
        system.RenderMode = ParticleRenderMode.Billboard;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 3000.0f;

        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(0.25f);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.6f, 2.6f);
        {
            VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
            velocity.BaseVelocity = new Float3(0.0f, 13.0f, 0.0f);
            velocity.Randomness = new Float3(3.0f, 2.0f, 3.0f);
            velocity.Shape = EmissionShape.Cone(0.4f, 0.35f);
            velocity.ShapeDirectionSpeed = 4.0f;
        }

        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.35f, 0.35f));
        system.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(1.0f, 0.55f, 0.15f, 1.0f), new Float4(1.0f, 0.85f, 0.4f, 1.0f));

        system.AddBehavior<GravityBehavior>().Multiplier = 1.4f;
        system.AddBehavior<DragBehavior>().Drag = 0.25f;
        system.AddBehavior<ColorOverLifetimeBehavior>().Curve =
            ParticleCurveColor.FadeAlpha(new Float4(1.0f, 0.5f, 0.12f, 1.0f), 0.35f);

        // An eased size, both axes.
        system.AddBehavior<SizeOverLifetimeBehavior>().Size =
            ParticleCurveFloat.Ease(0.4f, 0.04f);
    }

    /// Light mode: each ember contributes a point light, so they paint moving pools on the
    /// floor. FEW of them on purpose: a dense cloud saturates the light clusters and the pools
    /// merge into a grid.
    public static void Embers(ParticleEffect effect)
    {
        ParticleSystem system = effect.AddSystem(400);
        system.Name = "embers";
        system.RenderMode = ParticleRenderMode.Light;
        system.BlendMode = ParticleBlendMode.Additive;
        system.Emitter.Mode = EmissionMode.Continuous;

        // About 45 alive, comfortably under the cap.
        system.Emitter.SpawnRate = 12.0f;

        system.AddInitializer<PositionInitializer>().Shape =
            EmissionShape.Box(new Float3(4.0f, 0.1f, 4.0f));
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(2.5f, 4.5f);
        {
            VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
            velocity.BaseVelocity = new Float3(0.0f, 1.4f, 0.0f);
            velocity.Randomness = new Float3(0.5f, 0.3f, 0.5f);
        }

        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.6f, 0.6f));
        system.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(1.0f, 0.5f, 0.15f, 1.0f), new Float4(1.0f, 0.75f, 0.3f, 1.0f));
        system.AddBehavior<DragBehavior>().Drag = 0.5f;
        system.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.55f);
    }

    /// Big slow quads centred at floor level, so each one STRADDLES the ground plane. That is
    /// what makes the soft particle comparison legible: a hard clip line against the floor
    /// versus a fade.
    public static void Haze(ParticleEffect effect)
    {
        ParticleSystem system = effect.AddSystem(300);
        system.Name = "haze";
        system.RenderMode = ParticleRenderMode.Billboard;
        system.BlendMode = ParticleBlendMode.Additive;

        // A wide band, obvious either way.
        system.SoftDistance = 2.0f;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 14.0f;

        system.AddInitializer<PositionInitializer>().Shape =
            EmissionShape.Box(new Float3(3.5f, 0.05f, 3.5f));
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(4.0f, 6.0f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity =
            new Float3(0.0f, 0.25f, 0.0f);
        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(2.0f, 2.0f));
        system.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(0.35f, 0.28f, 0.45f, 1.0f));
        system.AddBehavior<DragBehavior>().Drag = 0.6f;
        system.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.4f);
    }

    /// Trail mode: arcing sparks, each dragging a camera facing ribbon. Gravity is what curves
    /// them, and a straight ribbon would show nothing.
    public static void Trail(ParticleEffect effect)
    {
        ParticleSystem system = effect.AddSystem(2000);
        system.Name = "sparks";
        system.RenderMode = ParticleRenderMode.Trail;
        system.BlendMode = ParticleBlendMode.Additive;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 40.0f;

        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(0.15f);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.4f, 2.4f);
        {
            VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
            velocity.BaseVelocity = new Float3(0.0f, 8.0f, 0.0f);

            // Spray sideways so the ribbons curve.
            velocity.Randomness = new Float3(6.0f, 3.0f, 6.0f);
            velocity.Shape = EmissionShape.Cone(0.5f, 0.2f);
            velocity.ShapeDirectionSpeed = 3.0f;
        }

        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.2f, 0.2f));
        system.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(0.2f, 0.7f, 1.0f, 1.0f), new Float4(0.9f, 0.4f, 1.0f, 1.0f));

        system.AddBehavior<GravityBehavior>().Multiplier = 1.5f;
        system.AddBehavior<ColorOverLifetimeBehavior>().Curve =
            ParticleCurveColor.FadeAlpha(new Float4(0.5f, 0.6f, 1.0f, 1.0f), 0.3f);

        system.Trail.Enabled = true;
        system.Trail.MaxPoints = 32;
        system.Trail.RecordInterval = 0.02f;

        // How long a recorded point lingers, so the ribbon length.
        system.Trail.Lifetime = 0.6f;
        system.Trail.WidthStart = 0.22f;

        // Taper to a point at the tail.
        system.Trail.WidthEnd = 0.0f;
        system.Trail.MinVertexDistance = 0.04f;
        system.Trail.UseParticleColor = true;
    }

    /// Rain bouncing off the world ground AND a drawn sphere. World space, so the collider
    /// centre is a world position that has to match where the sphere is drawn.
    public static void Collision(ParticleEffect effect, Float3 obstacle, float obstacleRadius)
    {
        ParticleSystem system = effect.AddSystem(4000);
        system.Name = "rain";
        system.RenderMode = ParticleRenderMode.Billboard;
        system.BlendMode = ParticleBlendMode.Alpha;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 500.0f;

        system.AddInitializer<PositionInitializer>().Shape =
            EmissionShape.Box(new Float3(3.0f, 0.1f, 3.0f));
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(3.0f, 4.0f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity =
            new Float3(0.0f, -1.0f, 0.0f);
        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.12f, 0.12f));
        system.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(0.5f, 0.75f, 1.0f, 0.9f));
        system.AddBehavior<GravityBehavior>().Multiplier = 1.0f;

        CollisionBehavior collision = system.AddBehavior<CollisionBehavior>();

        // The world ground.
        collision.Planes[0] = new CollisionPlane(new Float3(0.0f, 1.0f, 0.0f), 0.0f);
        collision.PlaneCount = 1;
        collision.Spheres[0] = new CollisionSphere(obstacle, obstacleRadius);
        collision.SphereCount = 1;

        // A drop sits ON the surface rather than in it.
        collision.Radius = 0.06f;
        collision.Bounce = 0.45f;
        collision.Friction = 0.15f;

        // Lose life on each hit, so splashes settle.
        collision.LifetimeLoss = 0.2f;
    }

    /// One flame, scaled. Shared by the fire cell and the campfire's base.
    public static void ConfigureFire(ParticleSystem system, float scale)
    {
        system.Name = "fire";
        system.RenderMode = ParticleRenderMode.Billboard;
        system.BlendMode = ParticleBlendMode.Additive;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 160.0f;

        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Circle(0.6f * scale);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.6f, 1.1f);
        {
            VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
            velocity.BaseVelocity = new Float3(0.0f, 3.2f * scale, 0.0f);
            velocity.Randomness = new Float3(0.7f, 0.6f, 0.7f);
        }

        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(1.0f * scale, 1.0f * scale));
        system.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(1.0f, 0.9f, 0.5f, 1.0f));

        // The flicker.
        system.AddBehavior<TurbulenceBehavior>().Strength = 1.5f;

        // An eased size, both axes.
        system.AddBehavior<SizeOverLifetimeBehavior>().Size =
            ParticleCurveFloat.Ease(1.0f * scale, 0.15f * scale);

        ParticleCurveColor ramp = new ParticleCurveColor();
        ramp.AddKey(0.0f, new Float4(1.0f, 0.95f, 0.7f, 1.0f));
        ramp.AddKey(0.35f, new Float4(1.0f, 0.6f, 0.2f, 0.9f));
        ramp.AddKey(0.7f, new Float4(0.9f, 0.2f, 0.05f, 0.5f));
        ramp.AddKey(1.0f, new Float4(0.4f, 0.05f, 0.02f, 0.0f));
        system.AddBehavior<ColorOverLifetimeBehavior>().Curve = ramp;
    }

    /// One smoke column, scaled. Soft particles are OFF: the depth fade against the floor
    /// behind a RISING column zeroes its alpha, which is how smoke goes invisible.
    public static void ConfigureSmoke(ParticleSystem system, float scale, float rise)
    {
        system.Name = "smoke";
        system.RenderMode = ParticleRenderMode.Billboard;
        system.BlendMode = ParticleBlendMode.Alpha;
        system.SoftParticles = false;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 40.0f;

        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Circle(0.5f * scale);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(3.0f, 5.0f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(0.0f, rise, 0.0f);
        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(1.0f * scale, 1.0f * scale));

        // Near white rather than grey: grey smoke over a grey floor is invisible, and this has
        // to read against both the floor it starts over and the dark sky it climbs into.
        system.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(0.78f, 0.78f, 0.82f, 1.0f));
        system.AddBehavior<TurbulenceBehavior>().Strength = 0.8f;

        // Light, so the column keeps climbing.
        system.AddBehavior<DragBehavior>().Drag = 0.12f;

        // An eased size, both axes.
        system.AddBehavior<SizeOverLifetimeBehavior>().Size =
            ParticleCurveFloat.Ease(1.0f * scale, 3.5f * scale);

        ParticleCurveFloat alpha = new ParticleCurveFloat();
        alpha.AddKey(0.0f, 0.0f);
        alpha.AddKey(0.15f, 0.9f);
        alpha.AddKey(0.6f, 0.7f);
        alpha.AddKey(1.0f, 0.0f);
        system.AddBehavior<AlphaOverLifetimeBehavior>().Curve = alpha;
    }

    public static void Fire(ParticleEffect effect) =>
        ConfigureFire(effect.AddSystem(2000), 1.0f);

    public static void Smoke(ParticleEffect effect) =>
        ConfigureSmoke(effect.AddSystem(1200), 1.0f, 3.0f);

    /// Fire and smoke in ONE effect, which is the multi system authoring case.
    public static void Campfire(ParticleEffect effect)
    {
        ConfigureFire(effect.AddSystem(2000), 0.7f);

        // A thin wisp scaled to the small flame rather than a billowing column.
        ParticleSystem smoke = effect.AddSystem(400);
        ConfigureSmoke(smoke, 0.35f, 2.0f);
        smoke.Emitter.SpawnRate = 12.0f;
    }

    /// Rockets that burst into sparks on death, through a sub emitter link that inherits the
    /// rocket's position AND colour.
    public static void Fireworks(ParticleEffect effect)
    {
        ParticleSystem rocket = effect.AddSystem(64);
        rocket.Name = "rocket";
        rocket.RenderMode = ParticleRenderMode.Trail;
        rocket.BlendMode = ParticleBlendMode.Additive;
        rocket.Emitter.Mode = EmissionMode.Continuous;
        rocket.Emitter.SpawnRate = 3.0f;
        rocket.AddInitializer<PositionInitializer>().Shape = EmissionShape.Circle(0.4f);
        rocket.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.0f, 1.4f);
        {
            VelocityInitializer velocity = rocket.AddInitializer<VelocityInitializer>();
            velocity.BaseVelocity = new Float3(0.0f, 13.0f, 0.0f);
            velocity.Randomness = new Float3(1.5f, 1.5f, 1.5f);
        }

        rocket.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.25f, 0.25f));

        // Warm hues, because blues wash out against the dark sky. The sparks inherit this.
        rocket.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(1.0f, 0.85f, 0.2f, 1.0f), new Float4(1.0f, 0.25f, 0.7f, 1.0f));

        // Arc to an apex, then die.
        rocket.AddBehavior<GravityBehavior>().Multiplier = 1.0f;
        rocket.Trail.Enabled = true;
        rocket.Trail.MaxPoints = 20;
        rocket.Trail.Lifetime = 0.4f;
        rocket.Trail.WidthStart = 0.12f;
        rocket.Trail.WidthEnd = 0.0f;
        rocket.Trail.RecordInterval = 0.02f;

        // Spawned by rocket deaths only: no self emission, or they would rain from the ground.
        ParticleSystem sparks = effect.AddSystem(6000);
        sparks.Name = "sparks";
        sparks.RenderMode = ParticleRenderMode.Billboard;
        sparks.BlendMode = ParticleBlendMode.Additive;
        sparks.Emitter.IsEmitting = false;
        sparks.AddInitializer<PositionInitializer>().Shape = EmissionShape.Point();
        sparks.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.9f, 1.7f);
        {
            VelocityInitializer velocity = sparks.AddInitializer<VelocityInitializer>();

            // A SHELL, so the burst is radial.
            velocity.Shape = EmissionShape.Sphere(1.0f, true);
            velocity.ShapeDirectionSpeed = 7.0f;
            velocity.Randomness = new Float3(1.0f, 1.0f, 1.0f);
        }

        sparks.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.16f, 0.16f));
        sparks.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(1.0f, 1.0f, 1.0f, 1.0f));
        sparks.AddBehavior<GravityBehavior>().Multiplier = 1.3f;
        sparks.AddBehavior<DragBehavior>().Drag = 0.6f;
        sparks.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.15f);

        SubEmitterLink link = SubEmitterLink.Default();
        link.Trigger = ParticleEventType.OnDeath;
        link.ChildSystemIndex = 1;
        link.SpawnCount = 80;
        link.Probability = 1.0f;
        link.InheritPosition = true;
        link.InheritColor = true;

        // The rockets' own: their deaths burst into sparks.
        rocket.SubEmitters.Add(link);
    }

    /// A dust column swirling up a vertical axis. LOCAL space keeps the vortex and attractor
    /// centres at the origin, so the funnel spins around itself rather than around the world.
    public static void Tornado(ParticleEffect effect)
    {
        ParticleSystem system = effect.AddSystem(4000);
        system.Name = "tornado";
        system.RenderMode = ParticleRenderMode.Billboard;
        system.BlendMode = ParticleBlendMode.Additive;
        system.SoftParticles = false;
        system.SimulationSpace = ParticleSpace.Local;
        system.PrewarmTime = 2.0f;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 600.0f;
        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Circle(1.6f);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.6f, 2.8f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(0.0f, 4.5f, 0.0f);
        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.4f, 0.4f));
        system.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(0.55f, 0.5f, 0.42f, 1.0f), new Float4(0.4f, 0.36f, 0.3f, 1.0f));

        // The tangential swirl, then a pull in that tightens the funnel.
        system.AddBehavior<VortexBehavior>().Strength = 12.0f;
        system.AddBehavior<AttractorBehavior>().Strength = 3.5f;
        system.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.1f);
    }

    /// Burst looping fireballs that play a 4x4 flipbook over their short life. The atlas comes
    /// from the component, which is what makes this the textured billboard case.
    public static void ExplosionBlast(ParticleEffect effect)
    {
        ParticleSystem system = effect.AddSystem(200);
        system.Name = "blast";
        system.RenderMode = ParticleRenderMode.Billboard;
        system.BlendMode = ParticleBlendMode.Additive;

        // Soften where a fireball meets the ground.
        system.SoftParticles = true;
        system.SoftDistance = 1.0f;
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 5;
        system.Emitter.BurstInterval = 1.7f;

        // Forever.
        system.Emitter.BurstCycles = 0;
        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(0.5f);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.7f, 0.9f);
        {
            VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
            velocity.BaseVelocity = new Float3(0.0f, 1.5f, 0.0f);
            velocity.Randomness = new Float3(2.0f, 1.0f, 2.0f);
        }

        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(3.5f, 3.5f));
        system.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(1.0f, 1.0f, 1.0f, 1.0f));

        // Spread the cluster.
        system.AddBehavior<RadialForceBehavior>().Strength = 5.0f;
        system.AddBehavior<DragBehavior>().Drag = 1.5f;
        system.Flipbook.Enabled = true;
        system.Flipbook.Columns = 4;
        system.Flipbook.Rows = 4;

        // All sixteen frames across one life.
        system.Flipbook.OverLifetime = true;
    }

    /// The explosion's untextured half: velocity stretched debris and a flat ground shockwave,
    /// burst synced to the blast so they read as one event.
    public static void ExplosionFx(ParticleEffect effect)
    {
        ParticleSystem debris = effect.AddSystem(1200);
        debris.Name = "debris";
        debris.RenderMode = ParticleRenderMode.StretchedBillboard;
        debris.BlendMode = ParticleBlendMode.Additive;
        debris.SoftParticles = false;
        debris.Emitter.Mode = EmissionMode.Burst;
        debris.Emitter.BurstCount = 140;
        debris.Emitter.BurstInterval = 1.7f;
        debris.Emitter.BurstCycles = 0;
        debris.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(0.3f);
        debris.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.5f, 1.0f);
        {
            VelocityInitializer velocity = debris.AddInitializer<VelocityInitializer>();
            velocity.Shape = EmissionShape.Sphere(1.0f, true);
            velocity.ShapeDirectionSpeed = 13.0f;
            velocity.Randomness = new Float3(2.0f, 2.0f, 2.0f);
        }

        debris.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.14f, 0.14f));
        debris.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(1.0f, 0.85f, 0.35f, 1.0f), new Float4(1.0f, 0.35f, 0.1f, 1.0f));
        debris.AddBehavior<GravityBehavior>().Multiplier = 1.4f;
        debris.AddBehavior<DragBehavior>().Drag = 1.0f;
        debris.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.2f);

        // ONE flat disc that expands and fades on the ground with each boom.
        ParticleSystem ring = effect.AddSystem(16);
        ring.Name = "shock";
        ring.RenderMode = ParticleRenderMode.HorizontalBillboard;
        ring.BlendMode = ParticleBlendMode.Additive;
        ring.SoftParticles = false;
        ring.Emitter.Mode = EmissionMode.Burst;
        ring.Emitter.BurstCount = 1;
        ring.Emitter.BurstInterval = 1.7f;
        ring.Emitter.BurstCycles = 0;
        _ = ring.AddInitializer<PositionInitializer>();
        ring.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.6f, 0.6f);
        ring.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(1.0f, 1.0f));
        ring.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(1.0f, 0.7f, 0.3f, 1.0f));

        // An eased size, both axes.
        ring.AddBehavior<SizeOverLifetimeBehavior>().Size = ParticleCurveFloat.Ease(1.0f, 9.0f);
        ring.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.0f);
    }

    /// A ground flat rune ring with glyph sparks rising off it.
    public static void MagicCircle(ParticleEffect effect)
    {
        ParticleSystem rune = effect.AddSystem(400);
        rune.Name = "rune";
        rune.RenderMode = ParticleRenderMode.HorizontalBillboard;
        rune.BlendMode = ParticleBlendMode.Additive;
        rune.SoftParticles = false;
        rune.PrewarmTime = 1.5f;
        rune.Emitter.Mode = EmissionMode.Continuous;
        rune.Emitter.SpawnRate = 60.0f;
        rune.AddInitializer<PositionInitializer>().Shape = EmissionShape.Ring(2.6f);
        rune.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.4f, 1.8f);
        rune.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.5f, 0.5f));
        rune.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(0.3f, 0.8f, 1.0f, 1.0f));
        _ = rune.AddInitializer<RotationInitializer>();
        _ = rune.AddBehavior<RotationOverLifetimeBehavior>();
        rune.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.PeakAt(0.5f, 1.0f);

        ParticleSystem spark = effect.AddSystem(600);
        spark.Name = "glyph";
        spark.RenderMode = ParticleRenderMode.Billboard;
        spark.BlendMode = ParticleBlendMode.Additive;
        spark.SoftParticles = false;
        spark.Emitter.Mode = EmissionMode.Continuous;
        spark.Emitter.SpawnRate = 40.0f;
        spark.AddInitializer<PositionInitializer>().Shape = EmissionShape.Ring(2.6f);
        spark.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.0f, 1.8f);
        spark.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(0.0f, 1.6f, 0.0f);
        spark.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.18f, 0.18f));
        spark.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(0.4f, 0.9f, 1.0f, 1.0f));
        spark.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.2f);
    }

    /// Glowing points wandering on a gentle wind, twinkling through an oscillating alpha curve.
    public static void Fireflies(ParticleEffect effect)
    {
        ParticleSystem system = effect.AddSystem(700);
        system.Name = "fireflies";
        system.RenderMode = ParticleRenderMode.Billboard;
        system.BlendMode = ParticleBlendMode.Additive;
        system.SoftParticles = false;
        system.PrewarmTime = 2.0f;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 40.0f;
        system.AddInitializer<PositionInitializer>().Shape =
            EmissionShape.Box(new Float3(3.0f, 2.0f, 3.0f));
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(2.5f, 4.0f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(0.0f, 0.2f, 0.0f);
        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.16f, 0.16f));
        system.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(0.8f, 1.0f, 0.3f, 1.0f), new Float4(1.0f, 0.9f, 0.2f, 1.0f));
        {
            WindBehavior wind = system.AddBehavior<WindBehavior>();
            wind.Force = new Float3(0.5f, 0.0f, 0.3f);
            wind.Turbulence = 1.5f;
        }

        system.AddBehavior<TurbulenceBehavior>().Strength = 1.2f;

        ParticleCurveFloat twinkle = new ParticleCurveFloat();
        twinkle.AddKey(0.0f, 0.0f);
        twinkle.AddKey(0.15f, 1.0f);
        twinkle.AddKey(0.35f, 0.25f);
        twinkle.AddKey(0.55f, 1.0f);
        twinkle.AddKey(0.75f, 0.3f);
        twinkle.AddKey(0.9f, 0.9f);
        twinkle.AddKey(1.0f, 0.0f);
        system.AddBehavior<AlphaOverLifetimeBehavior>().Curve = twinkle;
    }

    /// A tight puff that rides its orbiting emitter as a RIGID BODY, which is what local space
    /// means: the cloud does not trail behind.
    public static void Local(ParticleEffect effect)
    {
        ParticleSystem system = effect.AddSystem(2000);
        system.Name = "orbit";
        system.RenderMode = ParticleRenderMode.Billboard;
        system.BlendMode = ParticleBlendMode.Additive;
        system.SimulationSpace = ParticleSpace.Local;

        // Start already populated.
        system.PrewarmTime = 1.5f;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 200.0f;

        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(0.3f);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.0f, 1.6f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(0.0f, 0.4f, 0.0f);
        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.18f, 0.18f));
        system.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(1.0f, 0.8f, 0.3f, 1.0f), new Float4(1.0f, 0.4f, 0.1f, 1.0f));
        system.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.2f);
    }

    /// Tumbling shards, used for BOTH mesh cells: identical simulation, and only the
    /// component's material differs. That is the whole comparison.
    public static void MeshShards(ParticleEffect effect)
    {
        ParticleSystem system = effect.AddSystem(2000);
        system.Name = "shards";
        system.RenderMode = ParticleRenderMode.Mesh;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 80.0f;

        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(0.4f);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.6f, 2.6f);
        {
            VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
            velocity.BaseVelocity = new Float3(0.0f, 3.5f, 0.0f);
            velocity.Randomness = new Float3(1.5f, 1.0f, 1.5f);
        }

        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.3f, 0.3f));
        system.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(0.3f, 0.9f, 1.0f, 1.0f), new Float4(0.5f, 0.3f, 1.0f, 1.0f));
        _ = system.AddInitializer<RotationInitializer>();
        _ = system.AddInitializer<MeshOrientationInitializer>();

        // The tumble.
        _ = system.AddBehavior<RotationOverLifetimeBehavior>();
        system.AddBehavior<DragBehavior>().Drag = 0.5f;
        system.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.1f);
    }

    /// What the cooked demo bakes: a cyan fountain, deliberately unlike cell zero's so a glance
    /// says whether the cooked one is the thing on screen.
    public static void Cooked(ParticleEffect effect)
    {
        ParticleSystem system = effect.AddSystem(4000);
        system.Name = "cooked";
        system.BlendMode = ParticleBlendMode.Additive;
        system.RenderMode = ParticleRenderMode.Billboard;
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 400.0f;
        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Cone(0.3f, 0.5f);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.2f, 2.0f);
        {
            VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
            velocity.BaseVelocity = new Float3(0.0f, 10.0f, 0.0f);
            velocity.Randomness = new Float3(2.5f, 1.0f, 2.5f);
        }

        system.AddInitializer<SizeInitializer>().Size =
            RangeFloat2.Constant(new Float2(0.3f, 0.3f));
        system.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(0.2f, 1.0f, 0.9f, 1.0f), new Float4(0.4f, 0.6f, 1.0f, 1.0f));
        system.AddBehavior<GravityBehavior>().Multiplier = 1.2f;
        system.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.3f);
    }
}
