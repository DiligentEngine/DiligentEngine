using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Scenes.Resource.Tests;

/// One row of a cast table: a slot and the entity that fills it.
///
/// The Beef needed [Reflect(.NonStaticFields)] on each of these, because its reflection was
/// opt in and the remap walk would otherwise have found no fields. The walk here is generated
/// (ReferenceWalkGenerator) for every type holding an EntityRef, in this project as in any other,
/// so there is nothing to opt into.
public struct CastRow
{
    public int Slot;
    public EntityRef Entity;

    public CastRow()
    {
        Slot = 0;
        Entity = default;
    }

    public CastRow(int slot, EntityRef entity)
    {
        Slot = slot;
        Entity = entity;
    }
}

/// A struct member holding a reference one level down.
public struct CastLead
{
    public float Weight;
    public EntityRef Entity;

    public CastLead()
    {
        Weight = 1.0f;
        Entity = default;
    }
}

/// A row as an object the list owns: a reference inside it, one level down.
public sealed class CastMember
{
    public EntityRef Entity;

    public CastMember()
    {
    }

    public CastMember(EntityRef entity) => Entity = entity;
}

/// References that sit inside a struct member and a list of structs, not on the component
/// itself: what a sequence player's bindings look like.
///
/// The Beef's rows were the caller's to delete; a C# list and its elements go when nothing
/// names them.
[SerializableComponent("test.Cast")]
public struct Cast : ISerializable
{
    public CastLead Lead;
    public List<CastRow>? Rows;

    /// Rows as objects, one of which the tests leave null, so the walk has to meet one.
    public List<CastMember?>? Members;

    public Cast()
    {
        Lead = new CastLead();
        Rows = null;
        Members = null;
    }

    public void Serialize(ISerializer ar) => EntityRefSerializing.Serialize(ar, ref Lead.Entity);
}

public class CastManager : SerializableComponentManager<Cast>
{
}
