using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Composition;
using Diligent.Materials;
using Diligent.ModelImporter;
using Diligent.Models.Resource;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Samples.AnimStressTest;

/// One model file, cooked at startup and bound back through the resource manager.
///
/// The whole stack lives here because it all has to OUTLIVE the entities: the manager owns the
/// cooked products, the database backs the manager, and the mount backs the database. Taking any
/// of them down early leaves live entities pointing at freed meshes.
///
/// An editor would cook offline and the runtime would only bind. The wiring on this side of the
/// seam is identical either way, which is the point of doing it here.
public sealed class CookedModel : IDisposable
{
    /// Every factory the engine composition describes that this host allows: the texture factory
    /// needs the device, so a headless run goes without it and the materials fall back to their
    /// untextured colours.
    private readonly ResourceFactorySet m_factories = new ResourceFactorySet();

    private readonly List<Material> m_materials = [];
    private readonly List<AnimationClip> m_clips = [];

    private NativeFileSystem? m_mount;
    private ContentDatabase? m_database;
    private ResourceManager? m_resources;

    /// Null until a cook succeeds. Everything downstream checks it, so a missing model file
    /// leaves an empty scene rather than a crash.
    public ModelResource? Resource { get; private set; }

    /// Every material, indexed the way a submesh's material index indexes them.
    public IReadOnlyList<Material> Materials => m_materials;

    /// The clips a spawned instance picks from, so a crowd never moves in lockstep.
    public IReadOnlyList<AnimationClip> Clips => m_clips;

    /// The uniform scale that fits the model's largest extent to the target size.
    public float Fit { get; private set; } = 1.0f;

    public bool Open(string outputDirectory, IDevice? device)
    {
        if (!CreateDirectory(outputDirectory) && !DirectoryExists(outputDirectory))
        {
            return false;
        }

        ModelResources.RegisterAll();

        SerializerFactory serializers = (stream, mode) =>
            new BinarySerializerContext(stream, mode);
        m_mount = new NativeFileSystem(outputDirectory);
        m_database = new ContentDatabase(m_mount, serializers, "rasset");
        m_resources = new ResourceManager(m_database, null);

        ResourceServiceTable services = new ResourceServiceTable();
        services.Add(typeof(IDevice), device);
        EngineComposition.CreateFactories(m_factories, services);
        m_factories.Register(m_resources);

        return true;
    }

    /// Cooks and binds ONCE. Every spawned instance shares these products, and only the transform
    /// and the animation player differ.
    public bool Cook(string namePrefix, string path, float targetSize)
    {
        if (m_database == null)
        {
            return false;
        }

        Result<Guid, Diligent.Models.ModelLoadResult> cooked =
            ModelLoadAndCook.LoadAndCook(path, m_database, namePrefix);
        if (!cooked.TryGetValue(out Guid modelId))
        {
            Console.Error.WriteLine($"AnimStressTest: model import failed ({cooked.Error})");
            return false;
        }

        Resource = m_resources!.Bind<ModelResource>(modelId).Get;
        if (Resource == null)
        {
            Console.Error.WriteLine("AnimStressTest: model bind failed");
            return false;
        }

        // Auto fit, so a model authored in any unit lands at a usable size next to the floor.
        Float3 extent = Resource.BoundsMax - Resource.BoundsMin;
        float largest = MathF.Max(extent.X, MathF.Max(extent.Y, extent.Z));
        Fit = (largest > 0.0001f) ? (targetSize / largest) : 1.0f;

        foreach (Proxy<Material> material in Resource.Materials)
        {
            if (material.Get != null)
            {
                m_materials.Add(material.Get!);
            }
        }

        foreach (Proxy<AnimationClip> clip in Resource.Animations)
        {
            if (clip.Get != null)
            {
                m_clips.Add(clip.Get!);
            }
        }

        return true;
    }

    /// The manager first, then what backs it: live entities point at its products.
    public void Dispose()
    {
        m_resources?.Dispose();
    }
}
