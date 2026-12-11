using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render;

/// An entity drawn as one instance of another entity's instanced mesh, at its own world
/// transform and on its clip (an index into the pose pool's clips: an instanced skinning's
/// list), instead of a mesh of its own. Whatever moves the entity moves the instance:
/// navigation, physics, replication, a script, the editor's gizmo. Many entities, one draw:
/// pickups, props, units, the guests of a crowd. Extraction adds the members after the
/// instanced mesh's own authored instances each frame; nothing of theirs is saved into it.
///
/// Data version 2 adds the tint; version 1 still reads (untinted), since every crowd saved
/// before it holds it.
[SerializableComponent("instance_member", 2, 1)]
[Reflect]
[DisplayName("Instance Member")]
[Category("Rendering")]
[Description("Draws this entity as one instance of another entity's instanced mesh, wherever it moves, on one of that mesh's animation clips.")]
public struct InstanceMemberComponent : ISerializable
{
    /// The entity whose instanced mesh draws this one.
    [Description("The entity whose instanced mesh draws this one")]
    public EntityRef InstancedMesh;

    /// Its clip: the index in the instanced skinning's clip list.
    [Description("Its clip: the index in the instanced skinning's clip list")]
    public uint Clip;

    /// Its own tint (sRGB, as entered), times the set's colour when the set authors no tints:
    /// the instance's colour, which a custom shader reads as its input colour (a glow, a mark),
    /// so one guest can look different from the rest.
    [Description("Its own tint, times the set's colour: the colour a custom shader reads")]
    public Color Tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    public InstanceMemberComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "instancedMesh", ref InstancedMesh.Id);
        SerializeValue(ar, "clip", ref Clip);

        // A version 1 member is untinted.
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 2))
        {
            ar.Key("tint");
            Serializing.Serialize(ar, ref Tint);
        }
    }
}

/// The pool of instance members.
public class InstanceMemberComponentManager
    : SerializableComponentManager<InstanceMemberComponent>
{
}
