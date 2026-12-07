using System;

namespace Diligent.Core.Reflection;

/// Generates a RegisterAll that adds every [<see cref="ReflectAttribute"/>] type declared in the
/// project this is applied in to a <see cref="TypeCatalog"/>.
///
/// Scoped to the PROJECT, for the reason SerializableRegistryAttribute gives: a generator sees
/// only its own project's syntax, so one of these per project collects that project's types and
/// no others. A program's full surface is therefore the union of its projects' catalogs, each
/// registered by whoever composes them, which is also what lets a plugin contribute its own.
///
/// Calling RegisterAll stays explicit, because when the catalog is populated is the
/// application's business, not Core's.
///
/// THE CLASS MUST BE `partial`: the generated RegisterAll needs a part to go in.
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class ReflectCatalogAttribute : Attribute
{
}
