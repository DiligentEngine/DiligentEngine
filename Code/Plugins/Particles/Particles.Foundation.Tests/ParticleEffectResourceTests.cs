using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Particles.Tests;

/// The authoring path end to end: an effect built in code, cooked into a database, and bound
/// back through the manager with every polymorphic module rebuilt.
public class ParticleEffectResourceTests
{
    private const string EffectTypeName = "Particles.ParticleEffectResource";

    [Fact]
    public void ACookedEffectBindsBackWithItsModulesRebuilt()
    {
        Fixture fixture = new Fixture("scratch_particle_resource");
        try
        {
            ParticleEffectResource record = new ParticleEffectResource();
            BuildEffect(record.Effect);
            Guid id = fixture.Cook("effect", record);

            Proxy<ParticleEffectResource> bound =
                fixture.Manager.Bind<ParticleEffectResource>(id);
            Assert.NotNull(bound.Get);
            ParticleEffect effect = bound.Get!.Effect;

            Assert.Equal(2, effect.SystemCount);
            Assert.Single(effect.GetSystem(0)!.SubEmitters);
            Assert.Equal(1, effect.GetSystem(0)!.SubEmitters[0].ChildSystemIndex);
            Assert.Empty(effect.GetSystem(1)!.SubEmitters);

            ParticleSystem fountain = effect.GetSystem(0)!;
            Assert.Equal("fountain", fountain.Name);
            Assert.Equal(5000, fountain.MaxParticles);
            Assert.Equal(0xABCDEF01UL, fountain.Seed);
            Assert.Equal(ParticleBlendMode.Additive, fountain.BlendMode);
            Assert.True(fountain.SortParticles);
            Assert.Equal(1.25f, fountain.SoftDistance, 0.001f);
            Assert.Equal(0.35f, fountain.StretchScale, 0.001f);
            Assert.Equal(250.0f, fountain.Emitter.SpawnRate, 0.001f);
            Assert.Equal(4, fountain.InitializerCount);
            Assert.Equal(2, fountain.BehaviorCount);

            // Rebuilt as the right CONCRETE type, in the authored order.
            Assert.IsType<PositionInitializer>(fountain.GetInitializer(0));
            Assert.IsType<AlphaOverLifetimeBehavior>(fountain.GetBehavior(1));

            ParticleSystem sparks = effect.GetSystem(1)!;
            Assert.False(sparks.Emitter.IsEmitting);
            Assert.Equal(1, sparks.BehaviorCount);
        }
        finally
        {
            fixture.Dispose();
        }
    }

    [Fact]
    public void ARebuiltEffectStillSimulates()
    {
        Fixture fixture = new Fixture("scratch_particle_resource_sim");
        try
        {
            ParticleEffectResource record = new ParticleEffectResource();
            BuildEffect(record.Effect);
            Guid id = fixture.Cook("effect", record);

            Proxy<ParticleEffectResource> bound =
                fixture.Manager.Bind<ParticleEffectResource>(id);
            Assert.NotNull(bound.Get);

            // The modules declared their streams as they were added back, so the reconstructed
            // effect runs rather than reading channels nothing allocated.
            ParticleEffectInstance instance = new ParticleEffectInstance(bound.Get!.Effect);
            instance.Update(0.1f);
            Assert.True(bound.Get.Effect.GetSystem(0)!.AliveCount > 0);
        }
        finally
        {
            fixture.Dispose();
        }
    }

    [Fact]
    public void AModulesParametersSurviveTheRoundTrip()
    {
        Fixture fixture = new Fixture("scratch_particle_resource_params");
        try
        {
            ParticleEffectResource record = new ParticleEffectResource();
            BuildEffect(record.Effect);
            Guid id = fixture.Cook("effect", record);

            Proxy<ParticleEffectResource> bound =
                fixture.Manager.Bind<ParticleEffectResource>(id);
            Assert.NotNull(bound.Get);
            ParticleSystem fountain = bound.Get!.Effect.GetSystem(0)!;

            GravityBehavior? gravity = fountain.GetBehavior(0) as GravityBehavior;
            Assert.NotNull(gravity);
            Assert.Equal(1.4f, gravity.Multiplier, 0.001f);

            LifetimeInitializer? lifetime = fountain.GetInitializer(1) as LifetimeInitializer;
            Assert.NotNull(lifetime);
            Assert.Equal(1.5f, lifetime.Lifetime.Min, 0.001f);
            Assert.Equal(2.5f, lifetime.Lifetime.Max, 0.001f);

            PositionInitializer? placed = fountain.GetInitializer(0) as PositionInitializer;
            Assert.NotNull(placed);
            EmissionShape shape = placed.Shape;
            Assert.Equal(EmissionShapeType.Cone, shape.Type);
            Assert.Equal(0.4f, shape.Radius, 0.001f);
            Assert.Equal(0.35f, shape.Angle, 0.001f);

            // The hand written body: its counts and its shapes.
            CollisionBehavior? collision =
                bound.Get.Effect.GetSystem(1)!.GetBehavior(0) as CollisionBehavior;
            Assert.NotNull(collision);
            Assert.Equal(0.6f, collision.Bounce, 0.001f);
            Assert.Equal(1, collision.PlaneCount);
        }
        finally
        {
            fixture.Dispose();
        }
    }

    [Fact]
    public void MeshAndMaterialReferencesSurviveAClone()
    {
        Diligent.Core.Random rng = new Diligent.Core.Random(0x1234);
        Guid meshId = GuidGeneration.Generate(ref rng);
        Guid firstMaterial = GuidGeneration.Generate(ref rng);
        Guid secondMaterial = GuidGeneration.Generate(ref rng);

        ParticleEffect source = new ParticleEffect();
        ParticleSystem system = source.AddSystem(100);
        system.RenderMode = ParticleRenderMode.Mesh;
        system.MeshRef = new Ref<Diligent.Geometry.StaticMesh>(meshId);
        system.MeshScale = 2.5f;

        // Two submesh slots, whose ORDER is what indexes them.
        system.MaterialRefs.Add(new Ref<Diligent.Materials.Material>(firstMaterial));
        system.MaterialRefs.Add(new Ref<Diligent.Materials.Material>(secondMaterial));

        SerializableRegistry registry = new SerializableRegistry();
        ParticleResources.RegisterAll(registry);
        SerializerFactory serializers = (stream, mode) => new BinarySerializerContext(stream, mode);

        // The clone the cook bakes an authored effect with.
        ParticleEffect destination = new ParticleEffect();
        Assert.True(ParticleEffectSerialization.CloneEffect(source, destination, serializers)
            .IsOk);

        ParticleSystem? copy = destination.GetSystem(0);
        Assert.NotNull(copy);
        Assert.Equal(ParticleRenderMode.Mesh, copy.RenderMode);
        Assert.Equal(meshId, copy.MeshRef.Id);
        Assert.Equal(2.5f, copy.MeshScale, 0.001f);
        Assert.Equal(2, copy.MaterialRefs.Count);
        Assert.Equal(firstMaterial, copy.MaterialRefs[0].Id);
        Assert.Equal(secondMaterial, copy.MaterialRefs[1].Id);
    }

    /// Resolving binds each system's own references through the manager: what a system names is
    /// bound to that id's handle, and what it leaves nil stays unbound, a nil material slot in
    /// its place so the list still lines up with the submeshes.
    [Fact]
    public void ResolvingBindsEachSystemsOwnReferences()
    {
        Diligent.Core.Random rng = new Diligent.Core.Random(0x5150);
        Guid textureId = GuidGeneration.Generate(ref rng);
        Guid meshId = GuidGeneration.Generate(ref rng);
        Guid materialId = GuidGeneration.Generate(ref rng);

        ParticleEffectResource resource = new ParticleEffectResource();
        ParticleSystem sparks = resource.Effect.AddSystem(16);
        sparks.TextureRef = new Ref<Diligent.Textures.Resource.Texture>(textureId);
        ParticleSystem debris = resource.Effect.AddSystem(16);
        debris.RenderMode = ParticleRenderMode.Mesh;
        debris.MeshRef = new Ref<Diligent.Geometry.StaticMesh>(meshId);
        debris.MaterialRefs.Add(new Ref<Diligent.Materials.Material>(Guid.Empty));
        debris.MaterialRefs.Add(new Ref<Diligent.Materials.Material>(materialId));

        // An empty database: each id names nothing, but its bind still leaves a handle.
        Fixture fixture = new Fixture("scratch_particle_resource_resolve");
        try
        {
            ResourceManager manager = fixture.Manager;
            resource.ResolveReferences(manager);

            Assert.True(sparks.TextureRef.IsBound);
            Assert.Same(manager.FindHandle(textureId), sparks.TextureRef.Handle);
            Assert.False(sparks.MeshRef.IsBound, "named nothing, bound to nothing");
            Assert.False(debris.TextureRef.IsBound);
            Assert.True(debris.MeshRef.IsBound);
            Assert.Same(manager.FindHandle(meshId), debris.MeshRef.Handle);
            Assert.Equal(2, debris.MaterialRefs.Count);
            Assert.False(debris.MaterialRefs[0].IsBound, "the empty slot stays, unbound");
            Assert.True(debris.MaterialRefs[1].IsBound);
            Assert.Same(manager.FindHandle(materialId), debris.MaterialRefs[1].Handle);
        }
        finally
        {
            fixture.Dispose();
        }
    }

    [Fact]
    public void ReadOverAnEffectItReplacesWhatTheEffectHad()
    {
        ParticleEffect effect = new ParticleEffect();
        BuildEffect(effect);
        SerializerFactory serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        MemoryStream buffer = new MemoryStream();
        SerializerContext writeContext = serializers(buffer, SerializeMode.Write)!;
        ParticleEffectSerialization.SerializeEffect(writeContext.Serializer, effect);
        writeContext.Flush(buffer);
        Assert.True(writeContext.Serializer.IsPayloadOk);

        // The same effect read back over itself, as a whole-asset undo does: two systems, one
        // link.
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        SerializerContext readContext = serializers(buffer, SerializeMode.Read)!;
        ParticleEffectSerialization.SerializeEffect(readContext.Serializer, effect);
        Assert.True(readContext.Serializer.IsPayloadOk);
        Assert.Equal(2, effect.SystemCount);
        Assert.Single(effect.GetSystem(0)!.SubEmitters);
        Assert.Empty(effect.GetSystem(1)!.SubEmitters);
    }

    /// The layout before a system owned its sub-emitters, by hand: three systems, then the
    /// effect's links (one into the third, one into nothing). Read as the old layout, each link
    /// is every other system's, as it behaved; never into itself; the one into nothing dropped.
    [Fact]
    public void TheEffectLevelLinksOfBeforeAreReadOntoEverySystemButTheOneEachSpawnsInto()
    {
        ParticleModules.RegisterModules();
        MemoryStream buffer = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        ParticleEffect fx = new ParticleEffect();
        BuildEffect(fx);
        fx.GetSystem(0)!.SubEmitters.Clear();
        _ = fx.AddSystem(100);

        // The systems as they were written then: no sub-emitters of their own.
        string name = fx.Name;
        Serializing.Serialize(writer, "name", ref name);
        uint systems = (uint)fx.SystemCount;
        writer.Key("systems");
        writer.BeginArray(ref systems);
        for (uint i = 0; i < systems; i++)
        {
            writer.BeginObject();
            ParticleEffectSerialization.SerializeSystem(writer, fx, (int)i, true);
            writer.EndObject();
        }

        writer.EndArray();
        uint count = 2;
        writer.Key("links");
        writer.BeginArray(ref count);
        foreach (int child in new[] { 2, -1 })
        {
            writer.BeginObject();
            SubEmitterLink link = SubEmitterLink.Default();
            link.ChildSystemIndex = child;
            link.SpawnCount = 7;
            link.Serialize(writer);
            writer.EndObject();
        }

        writer.EndArray();

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        ParticleEffect read = new ParticleEffect();
        ParticleEffectSerialization.SerializeEffect(reader, read, true);
        Assert.True(reader.IsPayloadOk);
        Assert.Equal(3, read.SystemCount);

        // As it behaved: every other system's events spawned into the third.
        Assert.Single(read.GetSystem(0)!.SubEmitters);
        Assert.Equal(2, read.GetSystem(0)!.SubEmitters[0].ChildSystemIndex);
        Assert.Equal(7, read.GetSystem(0)!.SubEmitters[0].SpawnCount);
        Assert.Single(read.GetSystem(1)!.SubEmitters);
        Assert.Empty(read.GetSystem(2)!.SubEmitters);
    }

    /// A product cooked before (the resource's data version 1, the effect's links at its end) is
    /// refused cleanly, nothing read from it, rather than misread (its builder's version moved,
    /// so it cooks again: Particles.Pipeline.Tests).
    [Fact]
    public void AProductCookedBeforeIsRefusedCleanly()
    {
        ParticleModules.RegisterModules();
        MemoryStream buffer = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        VersionedPayload.Begin(writer, ParticleEffectResource.TypeId, 1);
        ParticleEffect fx = new ParticleEffect();
        BuildEffect(fx);
        fx.GetSystem(0)!.SubEmitters.Clear();
        string name = fx.Name;
        Serializing.Serialize(writer, "name", ref name);
        uint systems = (uint)fx.SystemCount;
        writer.Key("systems");
        writer.BeginArray(ref systems);
        for (uint i = 0; i < systems; i++)
        {
            writer.BeginObject();
            ParticleEffectSerialization.SerializeSystem(writer, fx, (int)i, true);
            writer.EndObject();
        }

        writer.EndArray();
        uint none = 0;
        writer.Key("links");
        writer.BeginArray(ref none);
        writer.EndArray();
        VersionedPayload.End(writer);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        ParticleEffectResource resource = new ParticleEffectResource();
        resource.Serialize(reader);
        Assert.False(reader.IsPayloadOk, "an old product is refused");
        Assert.Equal(0, resource.Effect.SystemCount);
        Assert.Equal(4u, ParticleEffectResource.DataVersion);
    }

    [Fact]
    public void AnUnknownModuleTypeIsSkippedRatherThanFailingTheEffect()
    {
        Fixture fixture = new Fixture("scratch_particle_resource_unknown");

        // A build that no longer knows what a gravity behaviour is. Put back at the end, since
        // the module table is process wide.
        ulong gravityId = TypeId.Of("Particles.GravityBehavior");
        try
        {
            ParticleEffectResource record = new ParticleEffectResource();
            BuildEffect(record.Effect);
            Guid id = fixture.Cook("effect", record);

            _ = GlobalSerializableRegistry.Current.Unregister(gravityId);

            Proxy<ParticleEffectResource> bound =
                fixture.Manager.Bind<ParticleEffectResource>(id);
            Assert.NotNull(bound.Get);
            ParticleSystem fountain = bound.Get!.Effect.GetSystem(0)!;

            // The unknown module is dropped and the rest of the effect still loads.
            Assert.Equal(1, fountain.BehaviorCount);
            Assert.IsType<AlphaOverLifetimeBehavior>(fountain.GetBehavior(0));
            Assert.Equal(4, fountain.InitializerCount);
        }
        finally
        {
            GlobalSerializableRegistry.Current.Register(gravityId, () => new GravityBehavior());
            fixture.Dispose();
        }
    }

    /// Skipping a module must not shift the SYSTEM after it.
    ///
    /// This is what the framing is for. Unframed, an unknown module's parameters stay in the
    /// positional stream and everything behind them slides: the next system's particle budget
    /// is then read out of the middle of a curve, and a budget read as garbage is a runaway
    /// allocation rather than a wrong-looking effect. Without the frame a reader could not
    /// skip at all; the frame is what buys the choice.
    [Fact]
    public void ASkippedModuleDoesNotShiftTheNextSystem()
    {
        Fixture fixture = new Fixture("scratch_particle_resource_shift");

        // The dropped module sits in system ZERO, so system one is downstream of the hole.
        ulong gravityId = TypeId.Of("Particles.GravityBehavior");
        try
        {
            ParticleEffectResource record = new ParticleEffectResource();
            BuildEffect(record.Effect);
            Guid id = fixture.Cook("effect", record);

            _ = GlobalSerializableRegistry.Current.Unregister(gravityId);

            Proxy<ParticleEffectResource> bound =
                fixture.Manager.Bind<ParticleEffectResource>(id);
            Assert.NotNull(bound.Get);
            Assert.Equal(2, bound.Get!.Effect.SystemCount);

            ParticleSystem? sparks = bound.Get.Effect.GetSystem(1);
            Assert.NotNull(sparks);
            Assert.Equal("sparks", sparks.Name);
            Assert.Equal(2000, sparks.MaxParticles);
            Assert.False(sparks.Emitter.IsEmitting);
            Assert.Equal(1, sparks.InitializerCount);
            Assert.Equal(1, sparks.BehaviorCount);
        }
        finally
        {
            GlobalSerializableRegistry.Current.Register(gravityId, () => new GravityBehavior());
            fixture.Dispose();
        }
    }

    /// A type id that still constructs, but into the WRONG KIND, is skipped like an unknown
    /// one rather than misread as the kind the slot expected.
    ///
    /// Constructible but wrong is the nastier half: the object exists, so a build that only
    /// checked for null would hand it the next module's parameters to parse.
    [Fact]
    public void ATypeOfTheWrongKindInAModuleSlotIsSkipped()
    {
        Fixture fixture = new Fixture("scratch_particle_resource_wrongkind");

        // The lifetime slot now constructs a BEHAVIOUR: registered, constructible, and not an
        // initializer.
        ulong lifetimeId = TypeId.Of("Particles.LifetimeInitializer");
        try
        {
            ParticleEffectResource record = new ParticleEffectResource();
            BuildEffect(record.Effect);
            Guid id = fixture.Cook("effect", record);

            _ = GlobalSerializableRegistry.Current.Unregister(lifetimeId);
            GlobalSerializableRegistry.Current.Register(lifetimeId, () => new GravityBehavior());

            Proxy<ParticleEffectResource> bound =
                fixture.Manager.Bind<ParticleEffectResource>(id);
            Assert.NotNull(bound.Get);

            ParticleSystem fountain = bound.Get!.Effect.GetSystem(0)!;
            Assert.Equal(3, fountain.InitializerCount);
            Assert.Equal(2, fountain.BehaviorCount);

            // The system behind the hole is intact, which is the alignment claim again.
            ParticleSystem sparks = bound.Get.Effect.GetSystem(1)!;
            Assert.Equal(2000, sparks.MaxParticles);
        }
        finally
        {
            _ = GlobalSerializableRegistry.Current.Unregister(lifetimeId);
            GlobalSerializableRegistry.Current.Register(lifetimeId,
                () => new LifetimeInitializer());
            fixture.Dispose();
        }
    }

    /// A fountain and a spark burst, linked so the fountain's deaths feed the sparks.
    private static void BuildEffect(ParticleEffect effect)
    {
        ParticleSystem fountain = effect.AddSystem(5000, 0xABCDEF01UL);
        fountain.Name = "fountain";
        fountain.BlendMode = ParticleBlendMode.Additive;
        fountain.RenderMode = ParticleRenderMode.Billboard;
        fountain.SortParticles = true;
        fountain.SoftDistance = 1.25f;
        fountain.StretchScale = 0.35f;
        fountain.Emitter.Mode = EmissionMode.Continuous;
        fountain.Emitter.SpawnRate = 250.0f;
        fountain.AddInitializer<PositionInitializer>().Shape = EmissionShape.Cone(0.4f, 0.35f);
        fountain.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.5f, 2.5f);
        fountain.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(0, 9, 0);
        fountain.AddInitializer<ColorInitializer>().Color = new RangeColor(
            new Float4(1, 0.5f, 0.1f, 1), new Float4(1, 0.9f, 0.3f, 1));
        fountain.AddBehavior<GravityBehavior>().Multiplier = 1.4f;
        fountain.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
            ParticleCurveFloat.FadeOut(1.0f, 0.4f);

        ParticleSystem sparks = effect.AddSystem(2000);
        sparks.Name = "sparks";
        sparks.Emitter.IsEmitting = false;
        sparks.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.5f, 1.0f);
        sparks.AddBehavior<CollisionBehavior>().Bounce = 0.6f;

        SubEmitterLink link = SubEmitterLink.Default();
        link.Trigger = ParticleEventType.OnDeath;
        link.ChildSystemIndex = 1;
        link.SpawnCount = 12;

        // The fountain's own: its deaths feed the sparks.
        fountain.SubEmitters.Add(link);
    }

    /// A scratch database with the effect factory wired in.
    ///
    /// The registry is its own for the RECORD, which is what the database resolves. The
    /// MODULES also land in the global table, because that is the only one an effect's
    /// Serialize can reach.
    ///
    /// ITS OWN SCRATCH FOLDER PER CASE, as the Beef's fixture took: xunit runs classes in
    /// parallel, so two cases in one directory would race.
    private sealed class Fixture : IDisposable
    {
        private readonly string m_root;

        public Fixture(string root)
        {
            m_root = root;
            _ = RemoveDirectoryRecursive(m_root);
            _ = CreateDirectory(m_root);

            ParticleResources.RegisterAll(Serializables);

            Mount = new NativeFileSystem(m_root);
            Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
            Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
            Manager = new ResourceManager(Database);

            ParticleResources.AddFactories(Manager, Effects);
        }

        public NativeFileSystem Mount { get; }

        public SerializerFactory Serializers { get; }

        public SerializableRegistry Serializables { get; } = new SerializableRegistry();

        public ContentDatabase Database { get; }

        public ResourceManager Manager { get; }

        public ParticleEffectFactory Effects { get; } = new ParticleEffectFactory();

        public Guid Cook(string name, ParticleEffectResource resource)
        {
            Instance instance = Database.RootGroup!.CreateInstance(name, EffectTypeName)!;
            _ = instance.WriteObject(resource);
            return instance.Id;
        }

        public void Dispose() => RemoveDirectoryRecursive(m_root);
    }
}
