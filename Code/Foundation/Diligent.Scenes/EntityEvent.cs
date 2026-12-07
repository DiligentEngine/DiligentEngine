using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Scenes;

/// What one value of an entity event is.
public enum EntityEventArgKind
{
    Bool,
    Int,
    Float,
    String,
    Guid,

    Float3,

    /// Another entity (a contact's other side), which a listener turns into its own kind of
    /// entity.
    Entity,
}

/// One value of an entity event: a contact's other side, its point, its speed; an animation's
/// clip.
///
/// The Beef's String was a StringView BORROWED for the post's length. A C# string is a reference
/// the collector keeps alive, so a sink that keeps one needs no copy; that also lets this stay an
/// ORDINARY struct, which matters because a ref struct could not go in the span the event carries.
public struct EntityEventArg
{
    public EntityEventArgKind Kind;
    public bool Bool;
    public long Int;
    public double Float;
    public string String;
    public Guid Guid;
    public Float3 Float3;
    public EntityHandle Entity;

    public EntityEventArg() => String = string.Empty;

    public static EntityEventArg FromBool(bool v) =>
        new EntityEventArg { Kind = EntityEventArgKind.Bool, Bool = v };

    public static EntityEventArg FromInt(long v) =>
        new EntityEventArg { Kind = EntityEventArgKind.Int, Int = v };

    public static EntityEventArg FromFloat(double v) =>
        new EntityEventArg { Kind = EntityEventArgKind.Float, Float = v };

    public static EntityEventArg FromString(string v) =>
        new EntityEventArg { Kind = EntityEventArgKind.String, String = v };

    public static EntityEventArg FromGuid(Guid v) =>
        new EntityEventArg { Kind = EntityEventArgKind.Guid, Guid = v };

    public static EntityEventArg FromFloat3(Float3 v) =>
        new EntityEventArg { Kind = EntityEventArgKind.Float3, Float3 = v };

    public static EntityEventArg FromEntity(EntityHandle v) =>
        new EntityEventArg { Kind = EntityEventArgKind.Entity, Entity = v };
}

/// Something that happened to one entity, told to whatever listens on its scene (the entity's
/// behaviors): a contact, an animation ending. Name is the event's ("contactBegin",
/// "animationFinished") and Args its values in order.
///
/// A READONLY REF STRUCT, because the args are BORROWED for the post's length only: the Beef said
/// so and could only ask: this cannot be stored in a field, boxed or captured, so a sink that
/// wants to keep the values copies them, which is what "enqueue only" already required.
public readonly ref struct EntityEvent
{
    public EntityEvent(EntityHandle target, string name,
        ReadOnlySpan<EntityEventArg> args = default)
    {
        Target = target;
        Name = name;
        Args = args;
    }

    public EntityHandle Target { get; }

    public string Name { get; }

    public ReadOnlySpan<EntityEventArg> Args { get; }
}

/// Listens to a scene's entity events (Scene.AddEntityEventSink). A domain posts to the scene and
/// knows nothing of who listens, so physics and animation need no behavior layer.
public interface IEntityEventSink
{
    /// Called during the post. Enqueue only: never call into a behavior from here, since the
    /// poster may be mid-step (physics) and a behavior's call may change the scene under it.
    void OnEntityEvent(Scene scene, EntityEvent entityEvent);
}

/// The registered lists of one kind of entity change (moved, activity): each list holds every
/// entity that changed since its consumer last cleared it, once, as a handle of the entity that
/// changed.
public sealed class EntityChangeLists
{
    /// By ChangeListId; a removed one is reused.
    private readonly List<ChangeList> m_lists = [];

    private int m_inUse;

    /// Whether any list is registered, so a scene with none skips them.
    public bool Any => m_inUse > 0;

    public ChangeListId Add()
    {
        int slot = 0;
        while ((slot < m_lists.Count) && m_lists[slot].InUse)
        {
            slot++;
        }

        if (slot == m_lists.Count)
        {
            m_lists.Add(new ChangeList());
        }

        m_lists[slot].InUse = true;
        m_inUse++;
        return new ChangeListId((uint)slot);
    }

    public void Remove(ChangeListId list)
    {
        ChangeList? found = Find(list);
        if (found == null)
        {
            return;
        }

        found.Entities.Clear();
        found.Listed.Clear();
        found.InUse = false;
        m_inUse--;
    }

    /// Empty for an unknown list. BORROWED until the next change or clear.
    public ReadOnlySpan<EntityHandle> Entries(ChangeListId list)
    {
        ChangeList? found = Find(list);
        return (found != null) ? CollectionsMarshal.AsSpan(found.Entities) : default;
    }

    public void Clear(ChangeListId list)
    {
        ChangeList? found = Find(list);
        if (found == null)
        {
            return;
        }

        foreach (EntityHandle entity in found.Entities)
        {
            if (entity.Index < (uint)found.Listed.Count)
            {
                found.Listed[(int)entity.Index] = false;
            }
        }

        found.Entities.Clear();
    }

    /// Appends entity to every list that does not hold its index yet.
    public void Note(EntityHandle entity)
    {
        foreach (ChangeList list in m_lists)
        {
            if (!list.InUse)
            {
                continue;
            }

            while (list.Listed.Count <= (int)entity.Index)
            {
                list.Listed.Add(false);
            }

            if (!list.Listed[(int)entity.Index])
            {
                list.Listed[(int)entity.Index] = true;
                list.Entities.Add(entity);
            }
        }
    }

    /// The index's next entity is a different one: it is listed afresh when it changes. A handle
    /// already listed stays, and reads as invalid.
    public void Unlist(uint index)
    {
        foreach (ChangeList list in m_lists)
        {
            if (index < (uint)list.Listed.Count)
            {
                list.Listed[(int)index] = false;
            }
        }
    }

    private ChangeList? Find(ChangeListId list)
    {
        if (!list.IsValid || (list.Value >= (uint)m_lists.Count)
            || !m_lists[(int)list.Value].InUse)
        {
            return null;
        }

        return m_lists[(int)list.Value];
    }

    /// One consumer's list: the entities in order, and per entity index whether it is listed.
    private sealed class ChangeList
    {
        public List<EntityHandle> Entities { get; } = [];

        public List<bool> Listed { get; } = [];

        public bool InUse { get; set; }
    }
}
