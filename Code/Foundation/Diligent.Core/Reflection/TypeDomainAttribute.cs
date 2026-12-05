using System;

namespace Diligent.Core;

/// Which processes carry this type, so a generator can leave out what its target cannot have.
///
/// An OPEN SET named by string, not an enum: a layer that did not exist when this was written can
/// name its own domain without editing Core.
///
/// Absent means the runtime. Everything the player runs is that, so the common case carries no
/// annotation and only the exceptions are marked. The Beef kept the names Core itself knows in
/// `ScriptDomains`, which went with the script surface; a domain is a string either way, and
/// whatever replaces that list belongs with the generator that reads it.
///
/// A DECLARATION, not an enforcement. Nothing stops an editor type being referenced from runtime
/// code; what this does is let a generator emitting a runtime module leave out the editor's
/// types, and let a browser mark what it shows. Tooling reads it and runtime behaviour never
/// depends on it.
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum
        | AttributeTargets.Interface | AttributeTargets.Delegate,
    Inherited = false,
    AllowMultiple = false)]
public sealed class TypeDomainAttribute : Attribute
{
    public TypeDomainAttribute(string domain)
    {
        Domain = domain;
    }

    public string Domain { get; }
}
