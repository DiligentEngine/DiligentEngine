using Diligent.Core.Serialization;

namespace Diligent.Engine.DefaultApp;

/// Registration for this library's user settings sections, which loading the file instantiates by
/// name: the quality choice and the present mode.
///
/// The Beef declared ONE static per section, each with its own `[SerializableRegistry]`, because a
/// Beef comptime registrar walked the namespace it was declared in and there was no other way to
/// group them. One registrar covers the library here.
[SerializableRegistry]
public static partial class DefaultAppUserSettings
{
}
