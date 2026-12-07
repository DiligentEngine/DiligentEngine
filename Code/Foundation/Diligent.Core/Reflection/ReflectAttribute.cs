using System;

namespace Diligent.Core.Reflection;

/// Puts this type in the generated type catalog: its name, namespace, base, data members,
/// methods and enum cases, described at COMPILE time.
///
/// OPT IN, and deliberately so. The Beef needed [Reflect] because its reflection was opt-in; .NET
/// reflects whatever is loaded, so it would have been easy to drop the attribute and read the
/// runtime's metadata instead. That does not survive the player: the player is NativeAOT, where
/// the trimmer removes what no code names, so Assembly.GetTypes answers with the survivors rather
/// than with what was written. A tool that reported those as the type surface would be telling an
/// agent a comfortable lie, and the agent's code would fail against the real thing.
///
/// So the Beef's design was the right one all along, and this keeps it: a type says it wants to be
/// described, and the description is ordinary generated code the trimmer has no opinion about.
///
/// A type carrying this needs nothing else. The project it lives in needs one
/// [<see cref="ReflectCatalogAttribute"/>] class to collect them.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum
    | AttributeTargets.Interface, Inherited = false, AllowMultiple = false)]
public sealed class ReflectAttribute : Attribute
{
}
