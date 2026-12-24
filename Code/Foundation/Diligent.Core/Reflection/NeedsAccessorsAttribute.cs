using System;

namespace Diligent.Core.Reflection;

/// Marks what says its users are read by name at run time, so generated field accessors and
/// attributes are registered for them (MemberAccessGenerator), as for a component or a [Reflect]
/// type:
///
/// - AN ATTRIBUTE: a type that carries it, or has a field or method carrying it. A settings block
///   is found by its [Setting] fields and an id reference by its [IdReference], without [Reflect]
///   and the catalog that comes with it.
/// - AN INTERFACE: every type implementing it, as every ISerializable is an object the editor and
///   its tools read.
/// - A TYPE PARAMETER: every type given to it as typeof, wherever declared, as an inspector over
///   the type it is handed reads it. A type that reaches it some other way is not seen: its origin
///   carries the mark, or the type [Reflect].
///
/// It is the attribute, the interface or the method that knows its users are read, so they need
/// nothing of their own.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface | AttributeTargets.Parameter,
    Inherited = false, AllowMultiple = false)]
public sealed class NeedsAccessorsAttribute : Attribute
{
}
