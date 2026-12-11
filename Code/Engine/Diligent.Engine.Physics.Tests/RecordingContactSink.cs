using System.Collections.Generic;
using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;

namespace Diligent.Engine.Physics.Tests;

/// What one side of a contact was told: the entity, the other side, and a collision's geometry.
public struct RecordedContact
{
    public ContactKind Kind;
    public Scene? Scene;

    /// The entity the event was posted to.
    public EntityHandle A;

    /// The other side.
    public EntityHandle B;
    public Float3 Point;
    public Float3 Normal;
    public float Speed;
}

/// Records the contact events physics posts to its scene, one per side of each contact.
public sealed class RecordingContactSink : IEntityEventSink
{
    public List<RecordedContact> Contacts { get; } = [];

    public void OnEntityEvent(Scene scene, EntityEvent entityEvent)
    {
        RecordedContact contact = default;
        if (entityEvent.Name == PhysicsEntityEvents.ContactBegin)
        {
            contact.Kind = ContactKind.Begin;
        }
        else if (entityEvent.Name == PhysicsEntityEvents.ContactEnd)
        {
            contact.Kind = ContactKind.End;
        }
        else if (entityEvent.Name == PhysicsEntityEvents.TriggerEnter)
        {
            contact.Kind = ContactKind.TriggerEnter;
        }
        else if (entityEvent.Name == PhysicsEntityEvents.TriggerExit)
        {
            contact.Kind = ContactKind.TriggerExit;
        }
        else
        {
            return;
        }

        contact.Scene = scene;
        contact.A = entityEvent.Target;
        contact.B = entityEvent.Args[0].Entity;
        if (entityEvent.Args.Length == 4)
        {
            contact.Point = entityEvent.Args[1].Float3;
            contact.Normal = entityEvent.Args[2].Float3;
            contact.Speed = (float)entityEvent.Args[3].Float;
        }

        Contacts.Add(contact);
    }
}
