namespace Diligent.Scene.Resource;

using Diligent.Core.Serialization;
using Diligent.Resource;

/// Registration for the scene resource types.
///
/// WHEN the serializable table is populated stays the application's business, as
/// everywhere else. Without this the documents write fine and read back as null: an
/// instance decodes its primary through the registry, by the type name it stored.
[SerializableRegistry]
public static partial class SceneResources
{
    /// Its types moved from a namespace of another name: what was saved under the former names
    /// is read as these types. Runs before the generated registration does.
    static SceneResources()
    {
        SerializableRenames.Register(
            "Diligent.Scenes.Resource.PrefabDocument",
            "Diligent.Scene.Resource.PrefabDocument");
        SerializableRenames.Register(
            "Diligent.Scenes.Resource.SceneDocument",
            "Diligent.Scene.Resource.SceneDocument");
    }

    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions the
    /// engine composition creates from, built on first use so no static initialisation order
    /// matters. The factories belong here, with the resources they produce, not with an engine
    /// subsystem and not with an executable.
    public static ResourceModule Module => s_module ??= new ResourceModule("scene",
        () => RegisterAll(),
        [
            new ResourceFactoryDesc(typeof(PrefabResource), typeof(PrefabDocument), null,
                PrefabFactory.FromServices, authoredRecord: true),
        ]);
}
