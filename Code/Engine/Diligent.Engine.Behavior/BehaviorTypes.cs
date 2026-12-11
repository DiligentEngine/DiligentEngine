using Diligent.Core.Serialization;

namespace Diligent.Engine.Behavior;

/// Registration for this module's serializable types: the behaviour component, its attached
/// records and the scene's settings block.
///
/// A scene LOADS through a registry: an unregistered component record is skipped rather than
/// abandoned, so without this call a loaded scene looks like one with no behaviours rather than
/// like a missing registration.
[SerializableRegistry]
public static partial class BehaviorTypes
{
}
