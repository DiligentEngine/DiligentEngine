using Diligent.Engine.Domain;

namespace Diligent.Engine.Net;

/// The net domain's declaration for the engine composition: its scene content. Built on first use,
/// so no static initialisation order matters.
public static class NetDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module =>
        s_module ??= new DomainModule("net", NetworkScene.AddNetworkSceneManagers);
}
