using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Resource;
using Xunit;
using static Diligent.Core.Math;

namespace Particles.Tests;

/// The effect and its instance: systems, sub emitter routing, and local space.
public class ParticleEffectTests
{
    [Fact]
    public void SystemsCanBeAddedAndRemoved()
    {
        ParticleEffect effect = new ParticleEffect();
        _ = effect.AddSystem(100);
        _ = effect.AddSystem(100);
        Assert.Equal(2, effect.SystemCount);
        effect.RemoveSystem(0);
        Assert.Equal(1, effect.SystemCount);
        effect.Clear();
        Assert.Equal(0, effect.SystemCount);
    }

    [Fact]
    public void ASystemRemovedTheSubEmittersFollowIt()
    {
        ParticleEffect effect = new ParticleEffect("shells");
        ParticleSystem first = effect.AddSystem(16);
        _ = effect.AddSystem(16);
        _ = effect.AddSystem(16);
        SubEmitterLink intoSecond = SubEmitterLink.Default();
        intoSecond.ChildSystemIndex = 1;
        SubEmitterLink intoThird = SubEmitterLink.Default();
        intoThird.ChildSystemIndex = 2;
        first.SubEmitters.Add(intoSecond);
        first.SubEmitters.Add(intoThird);

        effect.RemoveSystem(1);
        Assert.Equal(2, first.SubEmitters.Count);
        Assert.Equal(-1, first.SubEmitters[0].ChildSystemIndex);
        Assert.Equal(1, first.SubEmitters[1].ChildSystemIndex);
    }

    [Fact]
    public void EveryAuthoredFieldOfASystemIsReflectedItsModesNamedEachRowWhereItActs()
    {
        // The modes are enums a row can offer.
        Assert.Equal(7, Enum.GetValues<ParticleRenderMode>().Length);
        Assert.Equal(4, Enum.GetValues<ParticleBlendMode>().Length);

        // The references are typed: each names what it binds, and shows where its render mode
        // uses it.
        FieldInfo? texture = typeof(ParticleSystem).GetField("TextureRef");
        Assert.NotNull(texture);
        Assert.Equal(typeof(Diligent.Textures.Resource.Texture),
            ReferenceShape.Target(texture.FieldType));
        Assert.Equal("RenderMode=0,1,2,3,5",
            FieldAttribute<VisibleWhenAttribute>(typeof(ParticleSystem), "TextureRef")!.Condition);
        FieldInfo? mesh = typeof(ParticleSystem).GetField("MeshRef");
        Assert.NotNull(mesh);
        Assert.Equal(typeof(Diligent.Geometry.StaticMesh), ReferenceShape.Target(mesh.FieldType));
        // A FIELD, as the inspector's rows must be: the editor's field source walks fields, so a
        // list behind a get-only property has no row and no add.
        FieldInfo? materials = typeof(ParticleSystem).GetField("MaterialRefs");
        Assert.NotNull(materials);
        Assert.Equal(typeof(List<Ref<Diligent.Materials.Material>>), materials.FieldType);
        Assert.NotNull(typeof(ParticleSystem).GetField("SubEmitters"));
        Assert.NotNull(typeof(ParticleSystem).GetField("Emitter"));
        Assert.Equal("RenderMode=5",
            FieldAttribute<VisibleWhenAttribute>(typeof(ParticleSystem), "Trail")!.Condition);
        Assert.Equal("RenderMode=0,1,2,3",
            FieldAttribute<VisibleWhenAttribute>(typeof(ParticleSystem), "Flipbook")!.Condition);

        // Runtime state, no row.
        Assert.NotNull(FieldAttribute<HiddenAttribute>(typeof(ParticleSystem), "Position"));

        // A trail's colour and a colour range are colours; a shape's measures show for its
        // shapes.
        Assert.NotNull(FieldAttribute<AsColorAttribute>(typeof(TrailSettings), "TrailColor"));
        Assert.NotNull(FieldAttribute<AsColorAttribute>(typeof(RangeColor), "Min"));
        Assert.Equal("Type=3",
            FieldAttribute<VisibleWhenAttribute>(typeof(EmissionShape), "Extents")!.Condition);
        Assert.Equal("Mode=0,2",
            FieldAttribute<VisibleWhenAttribute>(typeof(ParticleEmitter), "SpawnRate")!.Condition);
    }

    /// The types the Beef marked [Reflect] reach the plugin's generated catalog: the editor's
    /// rows and the agent tools read a type surface described at compile time, not the runtime's
    /// metadata, since the player's trimmer answers for only what some code names.
    [Fact]
    public void TheMarkedTypesReachTheGeneratedCatalog()
    {
        string[] marked =
        [
            "CollisionBehavior", "EmissionMode", "EmissionShape", "EmissionShapeType",
            "FlipbookSettings", "ParticleBlendMode", "ParticleCurveColor", "ParticleCurveFloat",
            "ParticleEffect", "ParticleEmitter", "ParticleEventType", "ParticleRenderMode",
            "ParticleSpace", "ParticleSystem", "RangeColor", "SimulationMode", "SubEmitterLink",
            "TrailSettings", "TrailTextureMode",
        ];

        TypeCatalog catalog = new TypeCatalog();
        ParticlesReflection.RegisterAll(catalog);
        foreach (string name in marked)
        {
            Assert.NotNull(catalog.FindByName(name, "Particles"));
        }

        // A system's authored members, which are the inspector's rows.
        TypeDescriptor system = catalog.FindByName("ParticleSystem", "Particles")!;
        foreach (string member in new[] { "Emitter", "MaterialRefs", "SubEmitters", "RenderMode" })
        {
            Assert.Contains(member, system.Properties.Select(property => property.Name));
        }

        // The Beef asked for its methods as well, which a script surface and the tools read.
        Assert.NotEmpty(system.Methods);

        // A mode's cases, by name, for a row to offer.
        TypeDescriptor render = catalog.FindByName("ParticleRenderMode", "Particles")!;
        Assert.True(render.IsEnum);
        Assert.Equal(Enum.GetValues<ParticleRenderMode>().Length, render.EnumValues.Count);
        Assert.Contains("Billboard", render.EnumValues.Select(value => value.Name));
    }

    [Fact]
    public void ParentDeathSpawnsIntoTheChild()
    {
        ParticleEffect effect = new ParticleEffect("fireworks");

        // Short lived rockets, which die and so produce death events.
        ParticleSystem rockets = effect.AddSystem(100);
        rockets.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.05f, 0.05f);
        rockets.Emitter.Mode = EmissionMode.Burst;
        rockets.Emitter.BurstCount = 4;
        rockets.Emitter.BurstInterval = 0.0f;

        // Sparks, which emit nothing of their own.
        ParticleSystem sparks = effect.AddSystem(1000);
        sparks.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.0f, 1.0f);
        sparks.Emitter.IsEmitting = false;

        SubEmitterLink link = SubEmitterLink.Default();
        link.Trigger = ParticleEventType.OnDeath;
        link.ChildSystemIndex = 1;
        link.SpawnCount = 10;
        link.Probability = 1.0f;

        // The rockets' sub-emitter.
        rockets.SubEmitters.Add(link);

        ParticleEffectInstance instance = new ParticleEffectInstance(effect);
        instance.Update(0.016f);
        Assert.Equal(4, rockets.AliveCount);
        Assert.Equal(0, sparks.AliveCount);

        // The rockets age out, and each death spawns ten sparks.
        instance.Update(0.1f);
        Assert.Equal(0, rockets.AliveCount);
        Assert.Equal(40, sparks.AliveCount);
    }

    /// An interval sub-emitter spawns every so long of each particle's life, and a distance one
    /// every so far it travels, each where the particle was at the crossing: a bolt at eight
    /// units a second shedding a spark every half second, and one every unit. Steps of a
    /// sixteenth, so the sums are exact.
    [Fact]
    public void TimedSubEmittersSpawnAlongAParticlesLifeAndPath()
    {
        foreach (ParticleEventType trigger in new[] { ParticleEventType.Interval,
            ParticleEventType.Distance })
        {
            ParticleEffect effect = new ParticleEffect("bolt");
            ParticleSystem bolt = effect.AddSystem(4);
            bolt.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(10.0f, 10.0f);
            bolt.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(8, 0, 0);
            bolt.Emitter.Mode = EmissionMode.Burst;
            bolt.Emitter.BurstCount = 1;

            ParticleSystem sparks = effect.AddSystem(100);
            sparks.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(10.0f, 10.0f);
            sparks.Emitter.IsEmitting = false;

            SubEmitterLink link = SubEmitterLink.Default();
            link.Trigger = trigger;
            link.Every = (trigger == ParticleEventType.Interval) ? 0.5f : 1.0f;
            link.ChildSystemIndex = 1;
            bolt.SubEmitters.Add(link);

            // One second: the bolt goes eight units, so two half seconds or eight units.
            ParticleEffectInstance instance = new ParticleEffectInstance(effect);
            for (int step = 0; step < 16; step++)
            {
                instance.Update(0.0625f);
            }

            int expected = (trigger == ParticleEventType.Interval) ? 2 : 8;
            Assert.Equal(expected, sparks.AliveCount);

            // Each where the bolt was at its crossing: x of 4 and 8, or 1 to 8.
            HashSet<float> xs = [];
            for (int i = 0; i < sparks.AliveCount; i++)
            {
                xs.Add(MathF.Round(sparks.Streams.Positions![i].X, 3));
            }

            for (int k = 1; k <= expected; k++)
            {
                Assert.Contains(k * 8.0f / expected, xs);
            }
        }
    }

    [Fact]
    public void SpawnAtAddsVelocityAndModulatesColour()
    {
        ParticleEffect effect = new ParticleEffect("inherit");
        ParticleSystem child = effect.AddSystem(100);
        child.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(1, 0, 0);
        child.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(1, 1, 1, 1));
        child.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);

        child.SpawnAt(1, new Float3(0, 0, 0), new Float3(0, 5, 0), new Float4(1, 0, 0, 1));
        Assert.Equal(1, child.AliveCount);

        Float3 velocity = child.Streams.Velocities![0];

        // The base is kept and the inherited part is ADDED to it.
        Assert.Equal(1.0f, velocity.X, 0.001f);
        Assert.Equal(5.0f, velocity.Y, 0.001f);

        Float4 color = child.Streams.Colors![0];

        // White MODULATED by red.
        Assert.Equal(1.0f, color.X, 0.001f);
        Assert.Equal(0.0f, color.Y, 0.001f);
        Assert.Equal(0.0f, color.Z, 0.001f);
    }

    [Fact]
    public void ALocalSpaceSystemSpawnsAtItsOwnOrigin()
    {
        ParticleEffect effect = new ParticleEffect("local");
        ParticleSystem system = effect.AddSystem(100);
        system.SimulationSpace = ParticleSpace.Local;
        _ = system.AddInitializer<PositionInitializer>();
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 8;

        ParticleEffectInstance instance = new ParticleEffectInstance(effect)
        {
            // A long way from the origin, which a world space system would spawn at.
            Position = new Float3(100, 0, 0),
        };

        instance.Update(0.016f);

        Assert.Equal(8, system.AliveCount);
        Assert.True(Length(system.Streams.Positions![0]) < 1.0f);
    }

    /// A world space system with nothing to place its particles bears them at the emitter,
    /// not at the origin or where a dead particle last was.
    [Fact]
    public void WithNoPositionInitializerParticlesAreBornAtTheEmitter()
    {
        ParticleEffect effect = new ParticleEffect("unplaced");
        ParticleSystem system = effect.AddSystem(16);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 4;

        ParticleEffectInstance instance = new ParticleEffectInstance(effect)
        {
            Position = new Float3(100, 2, -7),
        };

        instance.Update(0.016f);
        Assert.Equal(4, system.AliveCount);
        for (int i = 0; i < 4; i++)
        {
            Assert.True(
                Length(system.Streams.Positions![i] - new Float3(100, 2, -7)) < 0.01f,
                "at the emitter");
        }

        // Reset clears the particles but not their slots: the next burst is born where the
        // emitter is NOW, not where the old ones were.
        instance.Reset();
        instance.Position = new Float3(-50, 0, 3);
        instance.Update(0.016f);
        Assert.Equal(4, system.AliveCount);
        for (int i = 0; i < 4; i++)
        {
            Assert.True(
                Length(system.Streams.Positions![i] - new Float3(-50, 0, 3)) < 0.01f,
                "not a dead particle's spot");
        }
    }

    [Fact]
    public void StopDrainsAndPlayResumes()
    {
        ParticleEffect effect = new ParticleEffect("drain");
        ParticleSystem system = effect.AddSystem(1000);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.1f, 0.1f);
        system.Emitter.SpawnRate = 200.0f;

        ParticleEffectInstance instance = new ParticleEffectInstance(effect);
        instance.Update(0.05f);
        Assert.True(system.AliveCount > 0);
        Assert.False(instance.IsFinished);

        instance.Stop();
        for (int i = 0; i < 30; i++)
        {
            instance.Update(0.02f);
        }

        // Emission stopped AND the live particles finished their lives.
        Assert.True(instance.IsFinished);

        instance.Play();
        instance.Update(0.05f);
        Assert.True(system.AliveCount > 0);
    }

    [Fact]
    public void ALinkNeverRoutesASystemIntoItself()
    {
        ParticleEffect effect = new ParticleEffect("selfloop");
        ParticleSystem system = effect.AddSystem(1000);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.05f, 0.05f);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 4;
        system.Emitter.BurstInterval = 0.0f;

        SubEmitterLink link = SubEmitterLink.Default();
        link.Trigger = ParticleEventType.OnDeath;

        // Pointed at the only system there is, which is its own parent.
        link.ChildSystemIndex = 0;
        link.SpawnCount = 10;
        system.SubEmitters.Add(link);

        ParticleEffectInstance instance = new ParticleEffectInstance(effect);
        instance.Update(0.016f);
        instance.Update(0.1f);

        // The deaths route nowhere, so the system drains instead of feeding itself forever.
        Assert.Equal(0, system.AliveCount);
    }

    /// A sub-emitter spawns from its own system's events alone: two systems die at once (shells
    /// and smoke), one is spawned (sparks), and only the shells burst; a link into itself does
    /// nothing.
    [Fact]
    public void ASubEmitterSpawnsFromItsOwnSystemsDeathsOnly()
    {
        ParticleEffect effect = new ParticleEffect("shells");
        ParticleSystem shells = effect.AddSystem(16);
        ParticleSystem smoke = effect.AddSystem(16);
        foreach (ParticleSystem dying in new[] { shells, smoke })
        {
            dying.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.05f, 0.05f);
            dying.Emitter.Mode = EmissionMode.Burst;
            dying.Emitter.BurstCount = 2;
            dying.Emitter.BurstInterval = 0.0f;
        }

        ParticleSystem sparks = effect.AddSystem(1000);
        sparks.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.0f, 1.0f);
        sparks.Emitter.IsEmitting = false;
        SubEmitterLink link = SubEmitterLink.Default();
        link.Trigger = ParticleEventType.OnDeath;
        link.ChildSystemIndex = 2;
        link.SpawnCount = 5;
        shells.SubEmitters.Add(link);
        SubEmitterLink self = SubEmitterLink.Default();
        self.Trigger = ParticleEventType.OnDeath;

        // Into itself: does nothing.
        self.ChildSystemIndex = 0;
        shells.SubEmitters.Add(self);

        ParticleEffectInstance instance = new ParticleEffectInstance(effect);
        instance.Update(0.016f);

        // Both die: only the shells' deaths spawn sparks.
        instance.Update(0.1f);
        Assert.Equal(10, sparks.AliveCount);
        Assert.Equal(0, shells.AliveCount);
    }

    /// A non-looping emitter past its duration stopped spawning but still counted as emitting,
    /// so the effect never finished (a spent one-shot was never cleaned up).
    [Fact]
    public void AOneShotFinishesAndPlayPlaysItAgain()
    {
        ParticleEffect effect = new ParticleEffect("puff");
        ParticleSystem system = effect.AddSystem(200);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.2f, 0.2f);
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 100.0f;
        system.Emitter.Duration = 0.3f;
        system.Emitter.Looping = false;
        ParticleEffectInstance instance = new ParticleEffectInstance(effect);
        for (int i = 0; i < 60; i++)
        {
            instance.Update(1.0f / 60.0f);
        }

        Assert.True(instance.IsFinished, "the spent one-shot finished");

        instance.Play();
        instance.Update(0.1f);
        Assert.True(system.AliveCount > 0, "a played one-shot runs from its start");
    }

    // A field's attribute of type T, by the field's name.
    private static T? FieldAttribute<T>(Type type, string field)
        where T : Attribute => type.GetField(field)?.GetCustomAttribute<T>();
}
