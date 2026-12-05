using System;

namespace Diligent.Core.Serialization;

/// Generates a RegisterAll that registers every [Serialized] type declared in the project this is
/// applied in.
///
/// A hand-maintained list would be a second place to update and a silent failure when someone
/// forgets: the type simply never loads. Here it is read off the declarations, so forgetting is
/// not available.
///
/// Scoped to the PROJECT, where the Beef scoped it to the namespace. Beef's comptime could
/// enumerate every type in the compilation, including a sibling project's, which the emitted code
/// could not name, so the namespace was its honest approximation of "the types this project owns".
/// A C# generator sees only this project's own syntax, which IS that set, so one of these per
/// project is enough however many namespaces it spans. More than one is harmless: a held id keeps
/// the constructor it holds.
///
/// Calling RegisterAll stays explicit, because when the table is populated is the application's
/// business, not Core's.
///
/// THE CLASS MUST BE `partial`, for the reason <see cref="SerializedAttribute"/> gives.
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class SerializableRegistryAttribute : Attribute
{
}
