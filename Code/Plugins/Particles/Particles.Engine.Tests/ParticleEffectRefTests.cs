using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Particles.Tests;

/// A particle component's effect reference: it round trips by id, resolves through the
/// manager's proxies, and the manager then CLONES the cooked effect into a live instance.
public class ParticleEffectRefTests
{
    [Fact]
    public void ASceneRoundTripResolvesTheEffectAndTheManagerAttachesIt()
    {
        using ParticleResourceFixture fixture =
            new ParticleResourceFixture("scratch_engine_pfxref_db");
        Guid effectId = fixture.CookEffect("Puff", 64);

        // Author a scene referencing the effect BY ID only.
        MemoryStream blob = new MemoryStream();
        using (Scene authored = new Scene())
        {
            ParticleEffectComponentManager manager =
                authored.AddSystem<ParticleEffectComponentManager>();
            EntityHandle entity = authored.CreateEntity("Emitter");
            ref ParticleEffectComponent added = ref manager.Add(entity);
            added.EffectAsset.SetId(effectId);
            added.LightRange = 7.0f;

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, authored);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        ParticleEffectComponentManager loadedManager =
            loaded.AddSystem<ParticleEffectComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded);
        Assert.True(reader.IsOk);

        Assert.Equal(1u, loadedManager.ComponentCount);
        EntityHandle owner = Sole(loadedManager);

        // The identity and the tunable survived, and nothing is bound until the resolve.
        Assert.Equal(effectId, loadedManager.Get(owner).EffectAsset.Id);
        Assert.Null(loadedManager.Get(owner).EffectAsset.Get);
        Assert.Equal(7.0f, loadedManager.Get(owner).LightRange, 1e-3f);

        SceneResolve.ResolveSceneResources(loaded, fixture.Manager);
        ParticleEffectResource? live = loadedManager.Get(owner).EffectAsset.Get;
        Assert.NotNull(live);
        Assert.Equal(1, live.Effect.SystemCount);

        // The manager attaches on the NEXT tick, and what it attaches is this component's own
        // CLONE rather than the shared cooked template: two entities running one effect must
        // not share live particle state.
        Assert.Null(loadedManager.Get(owner).Instance);
        loaded.Update(1.0f / 60.0f);
        Assert.NotNull(loadedManager.Get(owner).Instance);
        Assert.NotNull(loadedManager.Get(owner).OwnedEffect);
        Assert.NotSame(live.Effect, loadedManager.Get(owner).OwnedEffect);
        Assert.Equal(1, loadedManager.Get(owner).OwnedEffect!.SystemCount);
        Assert.Same(live, loadedManager.Get(owner).AttachedResource);
    }

    /// Attaching a bound resource by hand takes effect IMMEDIATELY rather than waiting for a
    /// tick, which is the path a sample or a spawn takes.
    [Fact]
    public void AttachingAResourceByHandTakesEffectImmediately()
    {
        using ParticleResourceFixture fixture =
            new ParticleResourceFixture("scratch_engine_pfxref_db2");
        Guid effectId = fixture.CookEffect("Spark", 16, false);

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();
        EntityHandle entity = scene.CreateEntity("Emitter");
        ref ParticleEffectComponent component = ref manager.Add(entity);

        component.EffectAsset.SetId(effectId);
        component.EffectAsset.Bind(fixture.Manager);

        ParticleEffectResource? resource = component.EffectAsset.Get;
        Assert.NotNull(resource);

        manager.AttachResource(ref component, resource);
        Assert.NotNull(manager.Get(entity).Instance);
        Assert.Same(resource, manager.Get(entity).AttachedResource);
    }

    /// A game fires an effect by its path where something happens: it plays there on an entity
    /// the manager pools, which goes back to the pool, inactive, once the effect has played out,
    /// and plays the next one; two at once take two entities; a path that names no effect plays
    /// nothing.
    [Fact]
    public void PlayAtPlaysAnEffectOnAPooledEntityUsedAgainOnceItHasPlayedOut()
    {
        using ParticleResourceFixture fixture =
            new ParticleResourceFixture("scratch_engine_pfx_play_at");
        ParticleEffectResource record = new ParticleEffectResource();
        ParticleSystem system = record.Effect.AddSystem(64);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 8;
        system.Emitter.Duration = 0.5f;
        system.Emitter.Looping = false;
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.5f, 0.5f);
        Diligent.Content.Instance spark = fixture.Database.RootGroup!.CreateInstance("spark",
            "Particles.ParticleEffectResource")!;
        Assert.True(spark.WriteObject(record).IsOk);

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();
        manager.ResolveResources(fixture.Manager);

        EntityHandle first = manager.PlayAt("spark", new Float3(1.0f, 2.0f, 3.0f));
        Assert.True(first.IsAssigned);
        scene.Update(0.25f);
        Assert.Equal(2.0f, scene.GetWorldPosition(first).Y, 3);
        Assert.True(manager.IsPlaying(first));

        // Another while it plays: an entity of its own.
        EntityHandle second = manager.PlayAt(spark.Id, new Float3(-1.0f, 0.0f, 0.0f));
        Assert.True(second.IsAssigned);
        Assert.NotEqual(first, second);

        // Both play out and wait, inactive.
        for (int i = 0; i < 8; i++)
        {
            scene.Update(0.25f);
        }

        Assert.Equal(2, manager.PooledIdleCount(spark.Id));
        Assert.False(scene.IsActive(first));

        // The next plays on one of them, where it is asked to.
        EntityHandle third = manager.PlayAt("spark", new Float3(0.0f, 5.0f, 0.0f));
        Assert.True((third == first) || (third == second));
        Assert.True(scene.IsActive(third));
        Assert.Equal(1, manager.PooledIdleCount(spark.Id));
        scene.Update(0.25f);
        Assert.Equal(5.0f, scene.GetWorldPosition(third).Y, 3);
        Assert.True(manager.IsPlaying(third));

        Assert.False(manager.PlayAt("missing", Float3.Zero).IsAssigned);
    }

    /// An inactive entity never attaches and never emits, and deactivating FREEZES what is
    /// already alive rather than letting it decay.
    [Fact]
    public void AnInactiveEntityNeverAttachesAndFreezesWhatIsAlive()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();
        EntityHandle entity = scene.CreateEntity("Emitter");

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(64);
        system.Emitter.IsEmitting = true;
        system.Emitter.SpawnRate = 100.0f;

        // Long lived, so the alive count is stable across the ticks below.
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(10.0f, 10.0f);

        manager.Add(entity).EffectAsset.SetDirect(resource);

        // Starts inactive: the manager never attaches, and nothing emits.
        scene.SetActive(entity, false);
        scene.Update(0.1f);
        scene.Update(0.1f);
        Assert.Null(manager.Get(entity).Instance);

        // The activation edge attaches and simulates.
        scene.SetActive(entity, true);
        scene.Update(0.1f);
        Assert.NotNull(manager.Get(entity).Instance);
        scene.Update(0.2f);

        int alive = manager.Get(entity).Instance!.Effect!.GetSystem(0)!.AliveCount;
        Assert.True(alive > 0);

        // Deactivating FREEZES the live particles: no simulation, no emission and no decay.
        scene.SetActive(entity, false);
        scene.Update(0.5f);
        Assert.Equal(alive, manager.Get(entity).Instance!.Effect!.GetSystem(0)!.AliveCount);
    }

    /// A one-shot under a transient entity keeps it while it plays, from before it attaches to
    /// its last particle's death, and the entity goes after that; one that does not play on its
    /// own is not playing.
    [Fact]
    public void AOneShotKeepsItsTransientEntityUntilItsLastParticleDies()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();
        TransientComponentManager transients = scene.AddSystem<TransientComponentManager>();
        EntityHandle root = scene.CreateEntity("Hit");
        EntityHandle sparks = scene.CreateEntity("Sparks");
        scene.SetParent(sparks, root);
        _ = transients.Add(root);

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(64);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 8;
        system.Emitter.Duration = 0.5f;
        system.Emitter.Looping = false;
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.5f, 0.5f);
        manager.Add(sparks).EffectAsset.SetDirect(resource);

        IScenePlayback playback = manager.AsPlayback;
        Assert.True(playback.IsPlaying(sparks), "set to play, not attached yet");

        scene.Update(0.25f);
        Assert.True(scene.IsValid(root));
        scene.Update(0.25f);
        Assert.True(scene.IsValid(root), "the sparks still live");
        for (int i = 0; (i < 8) && scene.IsValid(root); i++)
        {
            scene.Update(0.25f);
        }

        Assert.False(scene.IsValid(root));

        EntityHandle held = scene.CreateEntity("Held");
        ref ParticleEffectComponent quiet = ref manager.Add(held);
        quiet.AutoPlay = false;
        quiet.EffectAsset.SetDirect(resource);
        Assert.False(playback.IsPlaying(held));
    }

    /// An effect on an entity made and placed this frame, the way a spawned prefab is, fires
    /// its one-shot burst where the entity IS: the simulation runs once the transforms are
    /// final, not before, when a new entity's world position still reads the origin.
    [Fact]
    public void ASpawnedOneShotBurstsWhereItsEntityIs()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(32);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 6;

        // A scene already running.
        scene.Update(0.016f);
        EntityHandle entity = scene.CreateEntity("Burst");
        scene.SetLocalPosition(entity, new Float3(12, 3, -40));
        manager.Add(entity).EffectAsset.SetDirect(resource);
        scene.Update(0.016f);

        ParticleSystem live = manager.Get(entity).Instance!.Effect!.GetSystem(0)!;
        Assert.Equal(6, live.AliveCount);
        for (int i = 0; i < 6; i++)
        {
            Assert.True(
                Length(live.Streams.Positions![i] - new Float3(12, 3, -40)) < 0.1f,
                $"particle {i} at the entity, not the origin");
        }
    }

    /// The entity's rotation reaches its effect: a world-space start velocity authored along z
    /// leaves along x from an entity turned a quarter about y.
    [Fact]
    public void AnEffectSpawnsInItsEntitysFacing()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(8);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(0, 0, 2);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 1;

        EntityHandle entity = scene.CreateEntity("Breath");
        scene.SetLocalRotation(entity, Quaternion.FromAxisAngle(Float3.UnitY, 1.5707964f));
        manager.Add(entity).EffectAsset.SetDirect(resource);
        scene.Update(0.016f);

        ParticleSystem live = manager.Get(entity).Instance!.Effect!.GetSystem(0)!;
        Assert.Equal(1, live.AliveCount);
        Assert.Equal(2.0f, live.Streams.StartVelocities![0].X, 1e-4f);
        Assert.Equal(0.0f, live.Streams.StartVelocities![0].Z, 1e-4f);
    }

    private static ParticleEffectResource SteadyEffect()
    {
        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(64);
        system.Emitter.IsEmitting = true;
        system.Emitter.SpawnRate = 100.0f;
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(10.0f, 10.0f);
        return resource;
    }

    /// An effect with AutoPlay off attaches idle and starts on Play.
    [Fact]
    public void AnEffectThatDoesNotAutoPlayWaitsForPlay()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();
        EntityHandle entity = scene.CreateEntity("Charge");
        ref ParticleEffectComponent component = ref manager.Add(entity);
        component.AutoPlay = false;
        component.EffectAsset.SetDirect(SteadyEffect());

        scene.Update(0.1f);
        scene.Update(0.1f);
        Assert.NotNull(manager.Get(entity).Instance);
        Assert.Equal(0, Alive(manager, entity));
        Assert.False(manager.IsPlaying(entity));

        manager.Play(entity);
        scene.Update(0.1f);
        Assert.True(Alive(manager, entity) > 0);
    }

    /// Play and Stop called before the effect attaches, as a behaviour's start does, hold when
    /// it attaches, and again when it re-attaches.
    [Fact]
    public void PlayAndStopBeforeTheEffectAttachesHoldWhenItDoes()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();
        EntityHandle stopped = scene.CreateEntity("Stopped");
        manager.Add(stopped).EffectAsset.SetDirect(SteadyEffect());
        EntityHandle played = scene.CreateEntity("Played");
        ref ParticleEffectComponent idle = ref manager.Add(played);
        idle.AutoPlay = false;
        idle.EffectAsset.SetDirect(SteadyEffect());

        manager.Stop(stopped);
        manager.Play(played);
        scene.Update(0.1f);
        Assert.Equal(0, Alive(manager, stopped));
        Assert.True(Alive(manager, played) > 0);

        // A reload swaps the effect: the stopped one stays stopped.
        manager.Edit(stopped).EffectAsset.SetDirect(SteadyEffect());
        scene.Update(0.1f);
        Assert.Equal(0, Alive(manager, stopped));
    }

    /// AutoPlay persists; a record written before it existed reads as playing.
    [Fact]
    public void AutoPlayRoundTripsAndAnOlderRecordPlays()
    {
        MemoryStream blob = new MemoryStream();
        using (Scene authored = new Scene())
        {
            ParticleEffectComponentManager manager =
                authored.AddSystem<ParticleEffectComponentManager>();
            manager.Add(authored.CreateEntity("Idle")).AutoPlay = false;

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, authored);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        ParticleEffectComponentManager loadedManager =
            loaded.AddSystem<ParticleEffectComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        SceneSerializer.SerializeScene(new BinarySerializer(blob, SerializeMode.Read), loaded);
        Assert.False(loadedManager.Get(Sole(loadedManager)).AutoPlay);

        // A version 1 record, as a scene saved before AutoPlay holds it.
        MemoryStream v1 = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(v1, SerializeMode.Write);
            VersionedPayload.Begin(writer, TypeId.Of("particle_effect"), 1);
            Guid nil = Guid.Empty;
            SerializeValue(writer, "effect", ref nil);
            SerializeValue(writer, "mesh", ref nil);
            SerializeValue(writer, "material", ref nil);
            float meshScale = 1.0f;
            SerializeValue(writer, "meshScale", ref meshScale);
            float lightIntensity = 4.0f;
            SerializeValue(writer, "lightIntensity", ref lightIntensity);
            float lightRange = 4.0f;
            SerializeValue(writer, "lightRange", ref lightRange);
            bool visible = true;
            SerializeValue(writer, "visible", ref visible);
            VersionedPayload.End(writer);
            uint written = 77;
            SerializeValue(writer, "trailing", ref written);
            Assert.True(writer.IsOk);
        }

        using Scene older = new Scene();
        ParticleEffectComponentManager olderManager =
            older.AddSystem<ParticleEffectComponentManager>();
        EntityHandle entity = older.CreateEntity("Emitter");
        _ = v1.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(v1, SerializeMode.Read);
        olderManager.ReadComponent(reader, entity);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);

        Assert.True(reader.IsOk);
        Assert.True(olderManager.Get(entity).AutoPlay);
        Assert.Equal(1.0f, olderManager.Get(entity).SizeScale);
        Assert.False(olderManager.Get(entity).PostTonemap); // drawn before the tone map
        Assert.Equal(77u, trailing);
    }

    /// A placement's post tonemap switch persists with the scene.
    [Fact]
    public void PostTonemapRoundTrips()
    {
        MemoryStream blob = new MemoryStream();
        using (Scene authored = new Scene())
        {
            ParticleEffectComponentManager manager =
                authored.AddSystem<ParticleEffectComponentManager>();
            manager.Add(authored.CreateEntity("Board")).PostTonemap = true;

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, authored);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        ParticleEffectComponentManager loadedManager =
            loaded.AddSystem<ParticleEffectComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        SceneSerializer.SerializeScene(new BinarySerializer(blob, SerializeMode.Read), loaded);
        Assert.True(loadedManager.Get(Sole(loadedManager)).PostTonemap);
    }

    /// A placement's size scale persists with the scene.
    [Fact]
    public void SizeScaleRoundTrips()
    {
        MemoryStream blob = new MemoryStream();
        using (Scene authored = new Scene())
        {
            ParticleEffectComponentManager manager =
                authored.AddSystem<ParticleEffectComponentManager>();
            manager.Add(authored.CreateEntity("Large")).SizeScale = 2.5f;

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, authored);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        ParticleEffectComponentManager loadedManager =
            loaded.AddSystem<ParticleEffectComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        SceneSerializer.SerializeScene(new BinarySerializer(blob, SerializeMode.Read), loaded);
        Assert.Equal(2.5f, loadedManager.Get(Sole(loadedManager)).SizeScale);
    }

    /// One effect on two placements: the one scaled up draws its billboards that much larger,
    /// where the particles are unchanged, and its bounds grow with them.
    [Fact]
    public void APlacementsSizeScaleScalesItsBillboards()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(8);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        _ = system.AddInitializer<SizeInitializer>();
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 1;

        EntityHandle small = scene.CreateEntity("Slime");
        manager.Add(small).EffectAsset.SetDirect(resource);
        EntityHandle large = scene.CreateEntity("Golem");
        ref ParticleEffectComponent largeComponent = ref manager.Add(large);
        largeComponent.EffectAsset.SetDirect(resource);
        largeComponent.SizeScale = 3.0f;
        scene.Update(0.016f);

        foreach (EntityHandle entity in new[] { small, large })
        {
            ParticleSystem live = manager.Get(entity).Instance!.Effect!.GetSystem(0)!;
            Assert.Equal(1, live.AliveCount);
            live.Streams.Sizes![0] = new Float2(0.5f, 0.25f);
            live.Streams.Positions![0] = Float3.Zero;
        }

        ExtractedScene snapshot = new ExtractedScene();
        manager.ExtractRenderData(snapshot);
        Assert.Equal(2, snapshot.Size);
        ParticleBillboardRenderData first = (ParticleBillboardRenderData)snapshot.Items[0]!;
        ParticleBillboardRenderData second = (ParticleBillboardRenderData)snapshot.Items[1]!;
        ParticleBillboardInstance smallBillboard = first.Instances.Span[0];
        ParticleBillboardInstance largeBillboard = second.Instances.Span[0];

        Assert.Equal(0.5f, smallBillboard.Width, 1e-5f);
        Assert.Equal(0.25f, smallBillboard.Height, 1e-5f);
        Assert.Equal(1.5f, largeBillboard.Width, 1e-5f);
        Assert.Equal(0.75f, largeBillboard.Height, 1e-5f);
        Assert.Equal(smallBillboard.Position, largeBillboard.Position);
        Assert.True(second.WorldRadius > first.WorldRadius);
    }

    /// A system's depth bias reaches each of its billboards, for the vertex shader to pull
    /// their depth toward the camera by.
    [Fact]
    public void ASystemsDepthBiasReachesItsBillboards()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(8);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 2;
        system.DepthBias = 1.25f;

        EntityHandle entity = scene.CreateEntity("Impact");
        manager.Add(entity).EffectAsset.SetDirect(resource);
        scene.Update(0.016f);

        ExtractedScene snapshot = new ExtractedScene();
        manager.ExtractRenderData(snapshot);
        ParticleBillboardRenderData draw = (ParticleBillboardRenderData)snapshot.Items[0]!;
        Assert.Equal(2, draw.Instances.Length);
        foreach (ParticleBillboardInstance billboard in draw.Instances.Span)
        {
            Assert.Equal(1.25f, billboard.DepthBias);
        }
    }

    /// A distorting system's billboards and ribbons draw in the Distortion category, carrying
    /// its distortion settings.
    [Fact]
    public void ADistortingSystemDrawsInTheDistortionCategoryWithItsSettings()
    {
        ParticleResources.RegisterAll();
        foreach (ParticleRenderMode mode in new[] { ParticleRenderMode.Billboard, ParticleRenderMode.Trail })
        {
            using Scene scene = new Scene();
            ParticleEffectComponentManager manager =
                scene.AddSystem<ParticleEffectComponentManager>();

            ParticleEffectResource resource = new ParticleEffectResource();
            ParticleSystem system = resource.Effect.AddSystem(4);
            system.RenderMode = mode;
            system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(10.0f, 10.0f);
            system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(4, 0, 0);
            system.Emitter.Mode = EmissionMode.Burst;
            system.Emitter.BurstCount = 1;
            system.Trail.Enabled = true;
            system.BlendMode = ParticleBlendMode.Distortion;
            system.DistortionShape = DistortionShape.Swirl;
            system.DistortionStrength = 0.4f;
            system.DistortionScroll = new Float2(0.5f, 0.0f);
            system.DistortionRadius = 0.3f;
            system.DistortionWidth = 0.2f;

            EntityHandle entity = scene.CreateEntity("Haze");
            scene.SetLocalPosition(entity, new Float3(0, 0, -10));
            manager.Add(entity).EffectAsset.SetDirect(resource);
            for (int step = 0; step < 8; step++)
            {
                scene.Update(0.05f);
            }

            ExtractedScene snapshot = new ExtractedScene();
            manager.ExtractRenderData(snapshot);
            Assert.Equal(1, snapshot.Size);
            ParticleRenderDataBase data = (ParticleRenderDataBase)snapshot.Items[0]!;
            Assert.Equal(RenderCategories.Distortion, data.Category);
            Distortion distortion = (mode == ParticleRenderMode.Trail)
                ? ((ParticleTrailRenderData)data).Distortion
                : ((ParticleBillboardRenderData)data).Distortion;
            Assert.Equal(DistortionShape.Swirl, distortion.Shape);
            Assert.Equal(0.4f, distortion.Strength);
            Assert.Equal(new Float2(0.5f, 0.0f), distortion.Scroll);
            Assert.Equal(0.3f, distortion.Radius);
            Assert.Equal(0.2f, distortion.Width);
        }
    }

    /// A placement drawn after tonemap puts its billboards and ribbons among the Post Tonemap
    /// sprites (the WorldUI category); a distorting system keeps its own pass.
    [Theory]
    [InlineData(ParticleRenderMode.Billboard, ParticleBlendMode.Alpha, false)]
    [InlineData(ParticleRenderMode.Billboard, ParticleBlendMode.Alpha, true)]
    [InlineData(ParticleRenderMode.Billboard, ParticleBlendMode.Distortion, true)]
    [InlineData(ParticleRenderMode.Trail, ParticleBlendMode.Alpha, false)]
    [InlineData(ParticleRenderMode.Trail, ParticleBlendMode.Alpha, true)]
    [InlineData(ParticleRenderMode.Trail, ParticleBlendMode.Distortion, true)]
    public void APostTonemapPlacementDrawsItsBillboardsAndRibbonsInTheWorldUICategory(
        ParticleRenderMode mode, ParticleBlendMode blend, bool postTonemap)
    {
        ParticleResources.RegisterAll();
        using Scene scene = new Scene();
        ParticleEffectComponentManager manager = scene.AddSystem<ParticleEffectComponentManager>();
        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(4);
        system.RenderMode = mode;
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(10.0f, 10.0f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(4, 0, 0);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 1;
        system.Trail.Enabled = true;
        system.BlendMode = blend;

        EntityHandle entity = scene.CreateEntity("Spark");
        scene.SetLocalPosition(entity, new Float3(0, 0, -10));
        ref ParticleEffectComponent component = ref manager.Add(entity);
        component.EffectAsset.SetDirect(resource);
        component.PostTonemap = postTonemap;
        for (int step = 0; step < 8; step++)
        {
            scene.Update(0.05f);
        }

        ExtractedScene snapshot = new ExtractedScene();
        manager.ExtractRenderData(snapshot);
        Assert.Equal(1, snapshot.Size);
        ushort expected = (blend == ParticleBlendMode.Distortion) ? RenderCategories.Distortion
            : postTonemap ? RenderCategories.WorldUI
            : RenderCategories.Transparent;
        Assert.Equal(expected, snapshot.Items[0]!.Category);
    }

    /// A ribbon draws its texture's centre column along its length by default, and stretched
    /// over it, newest to oldest, in Stretch; across it the texture's top to bottom either way.
    [Fact]
    public void ATrailLaysItsTextureAlongItsLengthWhenStretched()
    {
        ParticleResources.RegisterAll();
        foreach (TrailTextureMode mode in new[] { TrailTextureMode.Column, TrailTextureMode.Stretch })
        {
            using Scene scene = new Scene();
            ParticleEffectComponentManager manager =
                scene.AddSystem<ParticleEffectComponentManager>();

            ParticleEffectResource resource = new ParticleEffectResource();
            ParticleSystem system = resource.Effect.AddSystem(4);
            system.RenderMode = ParticleRenderMode.Trail;
            system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(10.0f, 10.0f);
            system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(4, 0, 0);
            system.Emitter.Mode = EmissionMode.Burst;
            system.Emitter.BurstCount = 1;
            system.Trail.Enabled = true;
            system.Trail.TextureMode = mode;

            EntityHandle entity = scene.CreateEntity("Bolt");
            scene.SetLocalPosition(entity, new Float3(0, 0, -10));
            manager.Add(entity).EffectAsset.SetDirect(resource);
            for (int step = 0; step < 8; step++)
            {
                scene.Update(0.05f);
            }

            ExtractedScene snapshot = new ExtractedScene();
            manager.ExtractRenderData(snapshot);
            ParticleTrailRenderData trail = (ParticleTrailRenderData)snapshot.Items[0]!;
            float least = 1.0f;
            float most = 0.0f;
            foreach (TrailVertex vertex in trail.Vertices.Span)
            {
                least = Min(least, vertex.TexCoord.X);
                most = Max(most, vertex.TexCoord.X);
                Assert.True((vertex.TexCoord.Y == 0.0f) || (vertex.TexCoord.Y == 1.0f));
            }

            if (mode == TrailTextureMode.Column)
            {
                Assert.Equal(0.5f, least);
                Assert.Equal(0.5f, most);
            }
            else
            {
                Assert.Equal(0.0f, least);
                Assert.Equal(1.0f, most);
            }
        }
    }

    /// The manager's playback controls. Stop lets what is alive run out; SetPaused freezes it
    /// where it stands.
    [Fact]
    public void TheManagerDrivesPlaybackPerEntity()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();
        EntityHandle entity = scene.CreateEntity("Emitter");

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(64);
        system.Emitter.IsEmitting = true;
        system.Emitter.SpawnRate = 100.0f;
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(10.0f, 10.0f);

        // An entity with no effect yet takes every control as a clean no-op.
        _ = manager.Add(entity);
        Assert.False(manager.IsPlaying(entity));
        manager.Play(entity);
        manager.Restart(entity);

        manager.Edit(entity).EffectAsset.SetDirect(resource);
        scene.Update(0.1f);
        scene.Update(0.2f);
        Assert.True(manager.IsPlaying(entity));

        int alive = Alive(manager, entity);
        Assert.True(alive > 0);

        // Paused freezes the simulation outright, live particles included.
        manager.SetPaused(entity, true);
        scene.Update(0.5f);
        Assert.Equal(alive, Alive(manager, entity));

        manager.SetPaused(entity, false);
        scene.Update(0.1f);
        Assert.True(Alive(manager, entity) > alive, "resumed emitting");

        // Restart empties it and begins again, so the count drops back toward one tick's worth.
        int beforeRestart = Alive(manager, entity);
        manager.Restart(entity);
        Assert.Equal(0, Alive(manager, entity));
        scene.Update(0.1f);
        Assert.True(Alive(manager, entity) < beforeRestart);

        // Stop ends emission; what is already alive is long lived and stays.
        int atStop = Alive(manager, entity);
        manager.Stop(entity);
        scene.Update(0.3f);
        Assert.Equal(atStop, Alive(manager, entity));
    }

    /// An effect's colours are authored sRGB like every colour: simulated as entered, and
    /// decoded where they leave the simulation for the renderer.
    [Fact]
    public void TheSimulatedColourReachesBillboardsAndLightsDecodedToLinear()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(8);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(0.5f, 0.25f, 1.0f, 1.0f));

        // A light per particle, and its glow.
        system.RenderMode = ParticleRenderMode.Light;
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 2;

        EntityHandle entity = scene.CreateEntity("Glow");
        manager.Add(entity).EffectAsset.SetDirect(resource);
        scene.Update(0.016f);
        Assert.NotNull(manager.Get(entity).Instance);

        ExtractedScene snapshot = new ExtractedScene();
        manager.ExtractRenderData(snapshot);
        Assert.Equal(2, snapshot.Lights.Length);
        Assert.Equal(SrgbToLinear(0.5f), snapshot.Lights[0].Color.X, 1e-5f);
        Assert.Equal(SrgbToLinear(0.25f), snapshot.Lights[0].Color.Y, 1e-5f);
        Assert.Equal(1.0f, snapshot.Lights[0].Color.Z, 1e-5f);

        Assert.Equal(1, snapshot.Size);
        ParticleBillboardRenderData batch = (ParticleBillboardRenderData)snapshot.Items[0]!;
        Assert.Equal(2u, batch.Count);
        Assert.Equal(SrgbToLinear(0.5f), batch.Instances.Span[0].Color.X, 1e-5f);
        Assert.Equal(1.0f, batch.Instances.Span[0].Color.W);

        // The helper the four upload points share.
        Float4 linear = ParticleBillboardInstance.ColorToLinear(
            new Float4(0.5f, 0.0f, 1.0f, 0.25f));
        Assert.Equal(SrgbToLinear(0.5f), linear.X, 1e-5f);
        Assert.Equal(0.25f, linear.W);
    }

    /// A sorted alpha system's billboards come farthest first, on two frames running (the second
    /// sorting the order the first left), at more particles than a small sort's threshold.
    [Fact]
    public void ASortedAlphaSystemsBillboardsComeFarthestFirstFrameAfterFrame()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(200);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.BlendMode = ParticleBlendMode.Alpha;
        system.SortParticles = true;
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 150;

        EntityHandle entity = scene.CreateEntity("Smoke");
        manager.Add(entity).EffectAsset.SetDirect(resource);
        scene.Update(0.016f);
        Assert.NotNull(manager.Get(entity).Instance);
        ParticleSystem live = manager.Get(entity).Instance!.Effect!.GetSystem(0)!;
        Assert.Equal(150, live.AliveCount);

        for (int frame = 0; frame < 2; frame++)
        {
            // Spread them so their distances from the camera (the origin, there being none)
            // differ.
            uint seed = (uint)(31 + frame);
            for (int i = 0; i < 150; i++)
            {
                unchecked
                {
                    seed = (seed * 1664525) + 1013904223;
                }

                live.Streams.Positions![i] = new Float3(seed >> 24, 0.0f, i % 7);
            }

            ExtractedScene snapshot = new ExtractedScene();
            manager.ExtractRenderData(snapshot);
            Assert.Equal(1, snapshot.Size);
            ParticleBillboardRenderData batch = (ParticleBillboardRenderData)snapshot.Items[0]!;
            Assert.Equal(150u, batch.Count);
            ReadOnlySpan<ParticleBillboardInstance> instances = batch.Instances.Span;
            for (int i = 1; i < (int)batch.Count; i++)
            {
                Float3 p = instances[i].Position;
                Float3 q = instances[i - 1].Position;
                Assert.True((p.X * p.X) + (p.Z * p.Z) <= (q.X * q.X) + (q.Z * q.Z),
                    "farthest first");
            }
        }
    }

    /// The alpha sort and the trail ribbons work from the scene's primary camera: it used to
    /// stay at the origin for the life of the scene (read in three places, written in none).
    [Fact]
    public void TheManagerTakesItsCameraPositionFromTheScenesPrimaryCamera()
    {
        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();

        scene.Update(0.1f);
        Assert.Equal(0.0f, manager.CameraPosition.X, 1e-3f);

        EntityHandle cameraEntity = scene.CreateEntity("Camera");
        scene.SetLocalPosition(cameraEntity, new Float3(3, 4, 5));
        cameras.Add(cameraEntity).Primary = true;
        scene.Update(0.1f);
        scene.Update(0.1f);
        Float3 at = manager.CameraPosition;
        Assert.Equal(3.0f, at.X, 1e-3f);
        Assert.Equal(4.0f, at.Y, 1e-3f);
        Assert.Equal(5.0f, at.Z, 1e-3f);

        // It follows the camera.
        scene.SetLocalPosition(cameraEntity, new Float3(-1, 0, 2));
        scene.Update(0.1f);
        scene.Update(0.1f);
        Assert.Equal(-1.0f, manager.CameraPosition.X, 1e-3f);
        Assert.Equal(2.0f, manager.CameraPosition.Z, 1e-3f);

        // An inactive primary is skipped: nothing else to pick, so the last known point stands.
        scene.SetActive(cameraEntity, false);
        scene.Update(0.1f);
        scene.Update(0.1f);
        Assert.Equal(-1.0f, manager.CameraPosition.X, 1e-3f);
    }

    /// The attached effect is held: a reference re-pointed at nothing (an asset still loading)
    /// leaves the component drawing the effect it attached, which stays loaded however long
    /// nothing else names it, and goes once the component does.
    [Fact]
    public void TheAttachedEffectIsHeldUntilTheComponentGoes()
    {
        using ParticleResourceFixture fixture =
            new ParticleResourceFixture("scratch_engine_particles_hold");
        Guid effectId = fixture.CookEffect("Sparks", 32);
        fixture.Manager.SetUnusedFrames(2);

        Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();
        EntityHandle entity = scene.CreateEntity("Emitter");
        manager.Add(entity).EffectAsset.SetId(effectId);
        SceneResolve.ResolveSceneResources(scene, fixture.Manager);
        scene.Update(1.0f / 60.0f);
        ParticleEffectResource? live = manager.Get(entity).EffectAsset.Get;
        Assert.NotNull(live);
        Assert.Same(live, manager.Get(entity).AttachedResource);
        ResourceHandle? handle = fixture.Manager.FindHandle(effectId);
        Assert.NotNull(handle);

        manager.Edit(entity).EffectAsset.SetId(Guid.NewGuid());
        manager.Edit(entity).EffectAsset.Rebind(fixture.Manager);
        for (int i = 0; i < 6; i++)
        {
            scene.Update(1.0f / 60.0f);
            fixture.Manager.CollectGarbage();
        }

        Assert.Same(live, handle.Product);
        Assert.Same(live, manager.Get(entity).AttachedResource);

        scene.Dispose();
        for (int i = 0; i < 4; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        Assert.Null(handle.Product);
    }

    /// A mesh system whose component names no mesh or material draws with what the effect's own
    /// system references: its mesh, its whole-mesh material in slot nought, and each submesh's.
    /// A mesh particle's material decides its category as a mesh's does: a distortion material
    /// draws in the distortion pass.
    [Fact]
    public void AMeshParticleWithADistortionMaterialDrawsInTheDistortionCategory()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();

        Diligent.Geometry.StaticMesh mesh = new Diligent.Geometry.StaticMesh();
        Diligent.Materials.Material shimmer = new Diligent.Materials.Material();
        shimmer.Pipeline.BlendMode = Diligent.Materials.BlendMode.Distortion;

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(4);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.RenderMode = ParticleRenderMode.Mesh;
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 1;
        system.MeshRef.SetDirect(mesh);
        Ref<Diligent.Materials.Material> reference = new Ref<Diligent.Materials.Material>(Guid.Empty);
        reference.SetDirect(shimmer);
        system.MaterialRefs.Add(reference);

        EntityHandle entity = scene.CreateEntity("Shimmer");
        manager.Add(entity).EffectAsset.SetDirect(resource);
        scene.Update(0.016f);

        ExtractedScene snapshot = new ExtractedScene();
        manager.ExtractRenderData(snapshot);
        Assert.Equal(1, snapshot.Size);
        Assert.Equal(RenderCategories.Distortion, snapshot.Items[0]!.Category);
    }

    [Fact]
    public void AMeshSystemDrawsWithItsOwnReferencesWhenTheComponentNamesNone()
    {
        ParticleResources.RegisterAll();

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();

        Diligent.Geometry.StaticMesh mesh = new Diligent.Geometry.StaticMesh();
        Diligent.Materials.Material whole = new Diligent.Materials.Material();
        Diligent.Materials.Material second = new Diligent.Materials.Material();

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem system = resource.Effect.AddSystem(8);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.RenderMode = ParticleRenderMode.Mesh;
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 2;
        system.MeshRef.SetDirect(mesh);
        foreach (Diligent.Materials.Material material in new[] { whole, second })
        {
            Ref<Diligent.Materials.Material> reference =
                new Ref<Diligent.Materials.Material>(Guid.Empty);
            reference.SetDirect(material);
            system.MaterialRefs.Add(reference);
        }

        EntityHandle entity = scene.CreateEntity("Debris");
        manager.Add(entity).EffectAsset.SetDirect(resource);
        scene.Update(0.016f);
        Assert.Same(resource, manager.Get(entity).AttachedResource);

        ExtractedScene snapshot = new ExtractedScene();
        manager.ExtractRenderData(snapshot);
        Assert.Equal(1, snapshot.Size);
        MultiMeshRenderData? batch = snapshot.Items[0] as MultiMeshRenderData;
        Assert.NotNull(batch);
        Assert.Equal(2u, batch.InstanceCount);
        Assert.Same(mesh, batch.Mesh);
        Assert.Same(whole, batch.Material);
        Assert.Equal(2, batch.SubmeshMaterials.Length);
        Assert.Same(second, batch.SubmeshMaterials.Span[1]);

        // A size with separate axes: X across and through the mesh, Y up it.
        ParticleSystem live = manager.Get(entity).Instance!.Effect!.GetSystem(0)!;
        live.Streams.EnsureStream(ParticleStreamId.Size, StreamElementType.Float2);
        live.Streams.Sizes![0] = new Float2(0.5f, 2.0f);
        live.Streams.Positions![0] = Float3.Zero;
        ExtractedScene sized = new ExtractedScene();
        manager.ExtractRenderData(sized);
        Float4x4 world = ((MultiMeshRenderData)sized.Items[0]!).Transforms.Span[0];
        Assert.Equal(0.5f, Length(new Float3(world[0, 0], world[0, 1], world[0, 2])), 1e-4f);
        Assert.Equal(2.0f, Length(new Float3(world[1, 0], world[1, 1], world[1, 2])), 1e-4f);
        Assert.Equal(0.5f, Length(new Float3(world[2, 0], world[2, 1], world[2, 2])), 1e-4f);
    }

    private static int Alive(ParticleEffectComponentManager manager, EntityHandle entity) =>
        manager.Get(entity).Instance!.Effect!.GetSystem(0)!.AliveCount;

    /// The one component's owner, which is what stands in for the Beef's pointer to it: a ref
    /// cannot be captured out of the visitor, and the handle reaches the component again.
    private static EntityHandle Sole(ParticleEffectComponentManager manager)
    {
        EntityHandle found = EntityHandle.Invalid;
        manager.ForEach((in ParticleEffectComponent component, EntityHandle owner) =>
            found = owner);
        return found;
    }
}
