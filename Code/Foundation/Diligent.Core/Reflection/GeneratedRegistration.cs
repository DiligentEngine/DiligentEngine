using System;
using System.Runtime.CompilerServices;

namespace Diligent.Core.Reflection;

/// What every registry generated code fills asks before it says a type is missing: generated code
/// registers a type from its assembly's module initializer, which runs when the assembly first
/// runs code, and a Type can be in hand before that (a builder's product type, a component a
/// pool names). Running the type's module initializer first makes the answer the same whenever it
/// is asked. Free once it has run.
internal static class GeneratedRegistration
{
    public static void Ensure(Type type) =>
        RuntimeHelpers.RunModuleConstructor(type.Module.ModuleHandle);
}
