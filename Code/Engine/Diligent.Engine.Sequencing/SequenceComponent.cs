using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sequencing;
using Diligent.Sequencing.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Sequencing;

/// One name of a sequence component's cast and the entity that fills it: Entity, or the component's
/// own entity when This Entity is set (a prefab's staged moment played by its root). An object the
/// component's list owns, so the inspector adds (by its reflected constructor), removes and moves
/// rows.
[Reflect]
[DisplayName("Cast Member")]
public sealed class SequenceCastEntry
{
    [DisplayName("Name")]
    public string Name = string.Empty;

    [DisplayName("Entity")]
    public EntityRef Entity = new EntityRef();

    [DisplayName("This Entity")]
    public bool Self;

    public SequenceCastEntry()
    {
    }

    public SequenceCastEntry(string name, EntityRef entity, bool ownEntity)
    {
        Name = name;
        Entity = entity;
        Self = ownEntity;
    }
}

/// Plays a sequence from an entity: the cast picked in the inspector, what the play reports told to
/// this entity's behaviors as entity events, and the play stopped when the entity is destroyed or
/// disabled. The play runs in the scene's SequenceSystem like any other.
///
/// Play() and Stop() write intent the manager's next update consumes, so a call from a behavior is
/// safe whenever it happens. Everything below the authored block is the manager's.
[SerializableComponent("sequence", 1)]
[DisplayName("Sequence")]
[Category("Animation")]
[Description("Plays a sequence from this entity: a cutscene timeline driving the entities of its cast.")]
public struct SequenceComponent : ISerializable, IComponentResources
{
    // ---- authored ----

    public Ref<SequenceResource> Sequence = new Ref<SequenceResource>(Guid.Empty);

    /// The names the sequence's tracks are bound to and who fills each. The manager makes the list;
    /// a managed list needs no freeing, which is all the Beef's destroy hook did.
    [DisplayName("Cast")]
    public List<SequenceCastEntry>? Cast;

    public bool Autoplay = true;

    public float Speed = 1.0f;

    public bool Loop;

    [DisplayName("At the End")]
    public SequenceFinish Finish = SequenceFinish.Release;

    // ---- the manager's ----

    /// Its play in the scene's SequenceSystem; 0: none.
    [Hidden]
    public uint PlayId;

    /// Play() asked; started at the next update.
    [Hidden]
    public bool StartPending;

    [Hidden]
    public bool StopPending;

    /// Autoplay has started it this run.
    [Hidden]
    public bool Autoplayed;

    public SequenceComponent()
    {
    }

    /// Starts the sequence from the beginning at the next update (again, if it is playing).
    public void Play()
    {
        StartPending = true;
        StopPending = false;
    }

    /// Stops it at the next update.
    public void Stop()
    {
        StopPending = true;
        StartPending = false;
    }

    public void ResolveResources(ResourceManager manager) => Sequence.Bind(manager);

    /// The sequence, the cast as parallel lists (name, entity, this entity), and the settings. The
    /// manager's state is runtime only.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        bool reading = ar.Mode == SerializeMode.Read;
        SerializeValue(ar, "sequence", ref Sequence.Id);
        List<string> names = [];
        List<Guid> entities = [];
        List<byte> ownEntity = [];
        if (!reading && (Cast != null))
        {
            foreach (SequenceCastEntry entry in Cast)
            {
                names.Add(entry.Name);
                entities.Add(entry.Entity.Id);
                ownEntity.Add(entry.Self ? (byte)1 : (byte)0);
            }
        }

        ar.Key("castName");
        SerializeList(ar, names);
        ar.Key("castEntity");
        SerializeList(ar, entities);
        ar.Key("castSelf");
        SerializeList(ar, ownEntity);
        if (reading)
        {
            Cast ??= [];
            Cast.Clear();
            int count = int.Min(names.Count, int.Min(entities.Count, ownEntity.Count));
            for (int i = 0; i < count; i++)
            {
                Cast.Add(new SequenceCastEntry(names[i], new EntityRef(entities[i]),
                    ownEntity[i] != 0));
            }
        }

        SerializeValue(ar, "autoplay", ref Autoplay);
        SerializeValue(ar, "speed", ref Speed);
        SerializeValue(ar, "loop", ref Loop);
        byte finish = (byte)Finish;
        SerializeValue(ar, "finish", ref finish);
        Finish = (finish <= (byte)SequenceFinish.Restore)
            ? (SequenceFinish)finish
            : SequenceFinish.Release;
    }
}
