namespace Diligent.Model.Resource;

using System;
using Diligent.Core.Serialization;
using Diligent.Resource;

/// Registration for the model resource types.
///
/// The LEAF families register themselves: a model references meshes, materials, textures and
/// animation, and each of those modules owns the registration of its own types, rather than
/// one module being in charge of five others' identities.
///
/// WHEN the serializable table is populated, and which factories a host wants, stay the
/// application's business, as everywhere else.
[SerializableRegistry]
public static partial class ModelResources
{
    /// Its types moved from a namespace of another name: what was saved under the former names
    /// is read as these types. Runs before the generated registration does.
    static ModelResources()
    {
        SerializableRenames.Register(
            "Diligent.Models.Resource.ModelManifestSource",
            "Diligent.Model.Resource.ModelManifestSource");
    }

    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions
    /// the engine composition creates from, built on first use so no static
    /// initialisation order matters. The factories belong here, with the resources they
    /// produce, not with an engine subsystem and not with an executable.
    public static ResourceModule Module => s_module ??= new ResourceModule("model",
        () => RegisterAll(),
        [ResourceFactoryDesc.ByDefault<ModelResource, ModelManifestSource, ModelFactory>()]);

    /// The manager does not take ownership, so the caller keeps the factory alive for as long
    /// as it keeps the manager.
    public static void AddFactories(ResourceManager manager, ModelFactory models)
    {
        ArgumentNullException.ThrowIfNull(manager);
        manager.AddFactory(models);
    }
}
