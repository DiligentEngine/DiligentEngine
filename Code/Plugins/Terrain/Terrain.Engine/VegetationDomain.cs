using Diligent.Engine.Domain;

namespace Terrain;

/// The vegetation domain the terrain plugin adds to the engine composition: the resource
/// libraries it brings (the vegetation mask's factory). Its scene manager comes through the
/// plugin's scene contribution. Built on first use, so no static initialisation order matters.
public static class VegetationDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("vegetation", null,
        [VegetationResources.Module]);
}
