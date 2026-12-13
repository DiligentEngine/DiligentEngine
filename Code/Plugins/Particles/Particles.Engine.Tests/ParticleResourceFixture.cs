using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;

namespace Particles.Tests;

/// A scratch mount, a database and the effect factory: the real cook and resolve stack, so a
/// component's reference is measured against the product the runtime would load.
///
/// DISPOSABLE where the Beef had a destructor, and each case takes its own folder, since xunit
/// runs classes in parallel.
public sealed class ParticleResourceFixture : IDisposable
{
    private const string EffectTypeName = "Particles.ParticleEffectResource";

    private readonly string m_root;

    public ParticleResourceFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        ParticleResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
        Manager = new ResourceManager(Database);

        Manager.AddFactory(Effects);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Serializers { get; }

    public SerializableRegistry Serializables { get; } = new SerializableRegistry();

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public ParticleEffectFactory Effects { get; } = new ParticleEffectFactory();

    /// Cooks an effect carrying one system of the given size.
    public Guid CookEffect(string name, int maxParticles, bool emitting = true)
    {
        ParticleEffectResource record = new ParticleEffectResource();
        ParticleSystem system = record.Effect.AddSystem(maxParticles);
        system.Emitter.IsEmitting = emitting;

        Instance instance = Database.RootGroup!.CreateInstance(name, EffectTypeName)!;
        _ = instance.WriteObject(record);
        return instance.Id;
    }

    public void Dispose() => RemoveDirectoryRecursive(m_root);
}
