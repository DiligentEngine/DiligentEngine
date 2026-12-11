using Diligent.Engine.Domain;
using Diligent.Input.Resource;

namespace Diligent.Engine.Input;

/// The input domain's declaration for the engine composition: no scene content, and the resource
/// libraries it brings. Built on first use, so no static initialisation order matters.
public static class InputDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module =>
        s_module ??= new DomainModule("input", null, [InputResources.Module]);
}
