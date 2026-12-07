using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Input.Resource;

/// The cooked form of an input map, and the runtime product built from it.
///
/// The SAME type both sides of the cook, because there is nothing to transform: a map is data all
/// the way down, with no GPU form and no build step beyond the validation the cook already ran. A
/// factory that decoded one shape into another would only be moving bytes around.
[Serialized]
public sealed partial class InputMapResource
{
    public InputMap Map = new InputMap();
}

/// Binds a cooked input map.
///
/// The stored object IS the product, so the whole build is reading it. That makes it a pure
/// function of the instance's bytes, which is exactly what the async path asks for: it decodes on
/// a worker and finalize has nothing left to do.
public sealed class InputMapFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<InputMapResource>();

    public Type CookedType => typeof(InputMapResource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Read(instance);

    public object? DecodeStage(Instance instance) => Read(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    /// Anything else stored under this type name is a mismatch rather than a map, and handing it
    /// back as one would fail later, somewhere less obvious.
    private static InputMapResource? Read(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        return instance.ReadObject() as InputMapResource;
    }
}

/// Registration for the input resource types.
///
/// WHEN the serializable table is populated, and which factories a host wants, stay the
/// application's business, as everywhere else.
[SerializableRegistry]
public static partial class InputResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions the
    /// engine composition creates from, built on first use so no static initialisation order
    /// matters.
    public static ResourceModule Module => s_module ??= new ResourceModule("input",
        () => RegisterAll(),
        [ResourceFactoryDesc.ByDefault<InputMapResource, InputMapResource, InputMapFactory>()]);

    /// The manager does not take ownership, so the caller keeps the factory alive for as long as
    /// it keeps the manager.
    public static void AddFactories(ResourceManager manager, InputMapFactory maps)
    {
        ArgumentNullException.ThrowIfNull(manager);

        manager.AddFactory(maps);
    }
}
