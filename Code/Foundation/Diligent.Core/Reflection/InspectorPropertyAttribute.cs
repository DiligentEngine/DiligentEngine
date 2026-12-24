using System;
using Diligent.Core.Reflection;

namespace Diligent.Core;

/// A COMPUTED value the inspector shows as a row: the marked getter's result under the given
/// name, written back through the named setter, or read-only without one.
///
/// For a value that is not a field: a flag inside a class the component only points at, a count.
/// A field is a row by being public; this is the same opt in for a method pair.
///
/// The setter is named by string, as in the Beef, and a call site can now say `nameof(SetSpeed)`
/// so a rename takes the attribute with it.
[NeedsAccessors]
[AttributeUsage(AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
public sealed class InspectorPropertyAttribute : Attribute
{
    public InspectorPropertyAttribute(string name, string setter = "")
    {
        Name = name;
        Setter = setter;
    }

    public string Name { get; }

    /// The setter, a method taking the getter's type; empty for a read-only row.
    public string Setter { get; }
}
