namespace Diligent.Shaders.Resource;

using global::System;
using Diligent.Core.Serialization;
using Diligent.Resource;

/// Registration for the shader resource types.
///
/// When to populate the serializable table, and which factories a host wants, stay the
/// application's business, as everywhere else.
[SerializableRegistry]
public static partial class ShaderResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions the
    /// engine composition creates from, built on first use so no static initialisation order
    /// matters. The factories belong here, with the resources they produce, not with an engine
    /// subsystem and not with an executable.
    public static ResourceModule Module => s_module ??= new ResourceModule("shaders",
        () => RegisterAll(),
        [
            new ResourceFactoryDesc(typeof(ShaderResource), typeof(ShaderSource),
                typeof(ShaderSystem),
                services => (services.Service(typeof(ShaderSystem)) is ShaderSystem system)
                    ? new ShaderFactory(system)
                    : null),
        ]);

    /// The manager does not take ownership, so the caller keeps the factory alive for as long as
    /// it keeps the manager.
    public static void AddFactories(ResourceManager manager, ShaderFactory shaders)
    {
        ArgumentNullException.ThrowIfNull(manager);
        manager.AddFactory(shaders);
    }
}
