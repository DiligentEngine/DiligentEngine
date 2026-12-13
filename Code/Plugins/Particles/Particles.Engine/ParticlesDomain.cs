using Diligent.Engine.Domain;

namespace Particles;

/// The particles domain the plugin adds to the engine composition: the resource libraries it
/// brings (the effect's factory). Its scene manager comes through the plugin's scene
/// contribution. Built on first use, so no static initialisation order matters.
public static class ParticlesDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("particles", null,
        [ParticleResources.Module]);
}
