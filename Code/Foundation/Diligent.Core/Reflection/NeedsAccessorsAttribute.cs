using System;

namespace Diligent.Core.Reflection;

/// Marks an ATTRIBUTE whose users are read by name at run time: a type that carries it, or that
/// has a public field carrying it, gets generated field accessors and its attributes registered
/// (MemberAccessGenerator), as a component or a [Reflect] type does.
///
/// It is the attribute that knows its users are read, so they need nothing of their own: a
/// settings block is found by its [Setting] fields and an id reference by its [IdReference],
/// without [Reflect] and the catalog that comes with it.
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class NeedsAccessorsAttribute : Attribute
{
}
