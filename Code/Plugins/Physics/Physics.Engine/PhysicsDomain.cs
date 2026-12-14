using Diligent.Engine.Domain;
using Diligent.Physics.Resource;

namespace Diligent.Engine.Physics;

/// The physics domain the plugin adds to the engine composition: the resource library it brings
/// (the collision shape's and the physical material's factories) and the catalog that describes its
/// types. Its scene managers come through the plugin's scene contributions; a heightfield
/// collider's surface is the composition's own heightfield domain. Built on first use, so no
/// static initialisation order matters.
public static class PhysicsDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("physics", null,
        [PhysicsResources.Module], PhysicsReflection.RegisterAll);
}
