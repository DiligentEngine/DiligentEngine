using System;
using Diligent.Core.Reflection;

namespace Diligent.Scenes;

/// Marks a value type as a COMPONENT.
///
/// It carries no data of its own. What it does is make the type's fields findable, which is what
/// lets the engine find and rewrite the entity references inside a component without a line of
/// per component code: spawning a prefab has to remap an EntityRef field that points INSIDE the
/// template, and it can only do that if it can see the field.
///
/// Beef's reflection is opt in, so the attribute carried the opt-in with it (`ReflectUser`) and
/// declaring a component WAS asking: a component that forgot would have had its references
/// silently left pointing at the template. C# reflection is not opt in, so nothing is needed to
/// SEE the fields under CoreCLR. What the player needs instead is for them to survive trimming
/// and AOT, and an attribute cannot ask for that on its user's behalf: the descriptor generator
/// is what roots them, by emitting code that names each field. That is one of the reasons the
/// generator is a stage 0 item, and until it exists a component's fields are reachable in the
/// editor and not guaranteed in the player.
///
/// Its parameterless constructor matters too: an inspector's Reset reads the type's defaults from
/// an instance it makes.
///
/// In namespace Diligent.Scenes, inside Diligent.Core, as the Beef had it: Core owns the attribute
/// machinery and a component is a scene concept.
[NeedsAccessors]
[AttributeUsage(AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class ComponentAttribute : Attribute
{
}
