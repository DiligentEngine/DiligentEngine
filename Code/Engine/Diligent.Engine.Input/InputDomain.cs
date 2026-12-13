using Diligent.Core.Reflection;
using Diligent.Engine.Domain;
using Diligent.Input.Resource;

namespace Diligent.Engine.Input;

/// The input domain's declaration for the engine composition: no scene content, the resource
/// libraries it brings, and the catalogs describing the codes an input map stores as numbers.
/// Built on first use, so no static initialisation order matters.
public static class InputDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module =>
        s_module ??= new DomainModule("input", null, [InputResources.Module],
            RegisterReflection);

    /// The SHELL's codes come with input, which is the domain that gives them meaning: a key, a
    /// mouse button, a gamepad button and axis are what a binding names, and an agent reading an
    /// input map asks type_info which case a stored number is. Neither Diligent.Shell nor
    /// Diligent.Input has a domain of its own.
    private static void RegisterReflection(TypeCatalog catalog)
    {
        Diligent.Shell.ShellReflection.RegisterAll(catalog);
        Diligent.Input.InputReflection.RegisterAll(catalog);
    }
}
