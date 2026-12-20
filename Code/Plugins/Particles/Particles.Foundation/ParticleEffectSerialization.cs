using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Textures.Resource;
using Diligent.Core.Serialization;
using Diligent.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// The effect's wire, in ONE bidirectional body per level.
///
/// The modules are POLYMORPHIC, which is why this is hand written rather than generated: an
/// effect is a graph of systems holding module lists whose element types are only known at
/// run time. Each module records its type NAME and its own parameters, and a read rebuilds it
/// through the serializable registry, which is the same machinery a content instance uses for
/// its record.
///
/// The GLOBAL registry, because a Serialize body is handed a serializer and nothing else: the
/// registry a content database was given does not reach this far. Registering the modules is
/// therefore a startup step, which is what ParticleResources.RegisterAll is for.
///
/// THE BEEF'S CAST THROUGH `Object` IS GONE: C# casts an interface reference to an unrelated
/// class with `as`, so a polymorphic read tests the created value against the module bases
/// directly, and a value of the wrong kind is simply dropped where the Beef had to delete it.
public static class ParticleEffectSerialization
{
    /// One system. The budget and the seed come FIRST, because on a read they are what the
    /// system has to be constructed with before anything else can be poured into it.
    /// `effectLinks`: the layout before a system owned its sub-emitters (see SerializeEffect),
    /// with none. `stretch`: false for the layout before a system carried its stretch scale,
    /// which then keeps the 0.1 every stretched billboard drew with. `startDelay`: false for the
    /// layout before an emitter carried its start delay, which then starts at once.
    public static void SerializeSystem(ISerializer ar, ParticleEffect effect, int index,
        bool effectLinks = false, bool stretch = true, bool startDelay = true)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(effect);

        bool reading = ar.Mode == SerializeMode.Read;
        int maxParticles = reading ? 0 : effect.GetSystem(index)!.MaxParticles;
        ulong seed = reading ? 0 : effect.GetSystem(index)!.Seed;
        SerializeValue(ar, "maxParticles", ref maxParticles);
        SerializeValue(ar, "seed", ref seed);

        ParticleSystem system = reading
            ? effect.AddSystem(maxParticles, seed)
            : effect.GetSystem(index)!;

        Serializing.Serialize(ar, "name", ref system.Name);
        ar.Key("desiredMode");
        SerializeEnum(ar, ref system.DesiredMode);
        ar.Key("simSpace");
        SerializeEnum(ar, ref system.SimulationSpace);
        ar.Key("blend");
        SerializeEnum(ar, ref system.BlendMode);
        ar.Key("render");
        SerializeEnum(ar, ref system.RenderMode);

        // The references are stored as the ids they name (nil is none); a read leaves them
        // unbound.
        Guid textureId = system.TextureRef.Id;
        SerializeValue(ar, "textureRef", ref textureId);
        Guid meshId = system.MeshRef.Id;
        SerializeValue(ar, "meshRef", ref meshId);
        SerializeValue(ar, "meshScale", ref system.MeshScale);
        List<Guid> materialIds = [];
        foreach (Ref<Material> material in system.MaterialRefs)
        {
            materialIds.Add(material.Id);
        }

        ar.Key("materialRefs");
        SerializeList(ar, materialIds);
        if (reading)
        {
            system.TextureRef = new Ref<Texture>(textureId);
            system.MeshRef = new Ref<StaticMesh>(meshId);
            system.MaterialRefs.Clear();
            foreach (Guid id in materialIds)
            {
                system.MaterialRefs.Add(new Ref<Material>(id));
            }
        }

        SerializeValue(ar, "sort", ref system.SortParticles);
        SerializeValue(ar, "soft", ref system.SoftParticles);
        SerializeValue(ar, "softDistance", ref system.SoftDistance);
        if (stretch)
        {
            SerializeValue(ar, "stretch", ref system.StretchScale);
        }

        ar.Key("trail");
        system.Trail.Serialize(ar);
        ar.Key("flipbook");
        system.Flipbook.Serialize(ar);

        SerializeValue(ar, "prewarm", ref system.PrewarmTime);
        SerializeValue(ar, "lodStart", ref system.LodStartDistance);
        SerializeValue(ar, "lodCull", ref system.LodCullDistance);
        SerializeValue(ar, "lodMinRate", ref system.LodMinRate);

        ar.Key("emitter");
        ar.BeginObject();
        ar.Key("mode");
        SerializeEnum(ar, ref system.Emitter.Mode);
        SerializeValue(ar, "spawnRate", ref system.Emitter.SpawnRate);
        SerializeValue(ar, "burstCount", ref system.Emitter.BurstCount);
        SerializeValue(ar, "burstInterval", ref system.Emitter.BurstInterval);
        SerializeValue(ar, "burstCycles", ref system.Emitter.BurstCycles);
        SerializeValue(ar, "isEmitting", ref system.Emitter.IsEmitting);
        SerializeValue(ar, "duration", ref system.Emitter.Duration);
        SerializeValue(ar, "looping", ref system.Emitter.Looping);
        if (startDelay)
        {
            SerializeValue(ar, "startDelay", ref system.Emitter.StartDelay);
        }

        ar.EndObject();

        SerializeInitializers(ar, system);
        SerializeBehaviors(ar, system);
        if (!ar.IsPayloadOk || effectLinks)
        {
            return;
        }

        // Its sub-emitters, each into the system it names.
        uint linkCount = reading ? 0 : (uint)system.SubEmitters.Count;
        ar.Key("subEmitters");
        ar.BeginArray(ref linkCount);
        if (reading)
        {
            system.SubEmitters.Clear();
        }

        for (uint i = 0; i < linkCount; i++)
        {
            ar.BeginObject();
            SubEmitterLink link = reading
                ? new SubEmitterLink()
                : system.SubEmitters[(int)i];
            link.Serialize(ar);
            ar.EndObject();
            if (reading)
            {
                system.SubEmitters.Add(link);
            }
        }

        ar.EndArray();
    }

    /// The whole effect. A read replaces what the effect had (an editor's whole-asset undo reads
    /// over the effect it shows). `effectLinks`: the layout before a system owned its
    /// sub-emitters, the effect's own list of links each into a system on every other system's
    /// births or deaths (the authoring asset's data version 0); read, each becomes a sub-emitter
    /// of every system but the one it spawns into, as it behaved, and one into nothing (which did
    /// nothing) is dropped. `stretch` and `startDelay`: as SerializeSystem's.
    public static void SerializeEffect(ISerializer ar, ParticleEffect effect,
        bool effectLinks = false, bool stretch = true, bool startDelay = true)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(effect);

        bool reading = ar.Mode == SerializeMode.Read;
        if (reading)
        {
            // Read over an effect, not added to what it had.
            effect.Clear();
        }

        Serializing.Serialize(ar, "name", ref effect.Name);

        uint systemCount = reading ? 0 : (uint)effect.SystemCount;
        ar.Key("systems");
        ar.BeginArray(ref systemCount);
        for (uint i = 0; i < systemCount; i++)
        {
            ar.BeginObject();
            SerializeSystem(ar, effect, (int)i, reading && effectLinks, stretch, startDelay);
            ar.EndObject();
        }

        ar.EndArray();

        if (!reading || !effectLinks)
        {
            return;
        }

        uint linkCount = 0;
        ar.Key("links");
        ar.BeginArray(ref linkCount);
        for (uint i = 0; i < linkCount; i++)
        {
            ar.BeginObject();
            SubEmitterLink link = new SubEmitterLink();
            link.Serialize(ar);
            ar.EndObject();
            if ((link.ChildSystemIndex < 0) || (link.ChildSystemIndex >= effect.SystemCount))
            {
                // Into nothing, it did nothing: dropped.
                continue;
            }

            for (int s = 0; s < effect.SystemCount; s++)
            {
                if (s != link.ChildSystemIndex)
                {
                    effect.GetSystem(s)!.SubEmitters.Add(link);
                }
            }
        }

        ar.EndArray();
    }

    /// A deep copy through a serialize round trip, which is what the cook clones an authored
    /// effect with.
    ///
    /// A round trip rather than a copy constructor because the modules are polymorphic: this
    /// is the one piece of code that already knows how to rebuild every one of them, and a
    /// hand written clone would be a second place to forget a new module type.
    public static Result CloneEffect(ParticleEffect source, ParticleEffect destination,
        SerializerFactory factory)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(factory);

        destination.Clear();

        MemoryStream buffer = new MemoryStream();
        SerializerContext? writeContext = factory(buffer, SerializeMode.Write);
        if (writeContext == null)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        SerializeEffect(writeContext.Serializer, source);
        writeContext.Flush(buffer);
        if (!writeContext.Serializer.IsPayloadOk)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        SerializerContext? readContext = factory(buffer, SerializeMode.Read);
        if (readContext == null)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        SerializeEffect(readContext.Serializer, destination);
        return readContext.Serializer.IsPayloadOk ? Result.Ok : Result.Fail(ErrorCode.Internal);
    }

    /// Reads or writes one module list.
    ///
    /// Each module's parameters sit in a FRAMED REGION, so a module whose type this build does
    /// not know can be skipped: the frame records its length, and ending it lands on the next
    /// module whatever was left unread. Without the frame a binary stream is positional, and
    /// an unknown module would not be skipped but would silently shift everything after it.
    private static void SerializeInitializers(ISerializer ar, ParticleSystem system)
    {
        bool reading = ar.Mode == SerializeMode.Read;
        uint count = reading ? 0 : (uint)system.InitializerCount;
        ar.Key("initializers");
        ar.BeginArray(ref count);

        for (uint i = 0; i < count; i++)
        {
            ar.BeginObject();

            ParticleInitializer? module = null;
            string typeName = string.Empty;
            if (!reading)
            {
                module = system.GetInitializer((int)i);
                typeName = module!.GetType().FullName ?? string.Empty;
            }

            ar.Key("type");
            ar.Text(ref typeName);

            if (reading)
            {
                module = GlobalSerializableRegistry.Current.Create(TypeId.Of(typeName))
                    as ParticleInitializer;
            }

            ar.BeginFramedRegion();
            if (module != null)
            {
                ((ISerializable)module).Serialize(ar);
            }

            ar.EndFramedRegion();
            ar.EndObject();

            // Added AFTER its parameters are read, because adding declares its streams and a
            // module that was never constructed has none to declare.
            if (reading && (module != null))
            {
                system.AddInitializer(module);
            }
        }

        ar.EndArray();
    }

    private static void SerializeBehaviors(ISerializer ar, ParticleSystem system)
    {
        bool reading = ar.Mode == SerializeMode.Read;
        uint count = reading ? 0 : (uint)system.BehaviorCount;
        ar.Key("behaviors");
        ar.BeginArray(ref count);

        for (uint i = 0; i < count; i++)
        {
            ar.BeginObject();

            ParticleBehavior? module = null;
            string typeName = string.Empty;
            if (!reading)
            {
                module = system.GetBehavior((int)i);
                typeName = module!.GetType().FullName ?? string.Empty;
            }

            ar.Key("type");
            ar.Text(ref typeName);

            if (reading)
            {
                module = GlobalSerializableRegistry.Current.Create(TypeId.Of(typeName))
                    as ParticleBehavior;
            }

            ar.BeginFramedRegion();
            if (module != null)
            {
                ((ISerializable)module).Serialize(ar);
            }

            ar.EndFramedRegion();
            ar.EndObject();

            if (reading && (module != null))
            {
                system.AddBehavior(module);
            }
        }

        ar.EndArray();
    }
}
