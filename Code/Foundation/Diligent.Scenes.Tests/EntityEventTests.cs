using System.Collections.Generic;
using Xunit;

namespace Diligent.Scenes.Tests;

/// A scene's entity events: a domain tells an entity's listeners something happened to it (a
/// contact, an animation ending) through the scene, with no bridge between the domain and them.
public class EntityEventTests
{
    [Fact]
    public void APostReachesEverySinkAtOnceInTheOrderTheyWereAdded()
    {
        using Scene scene = new Scene("events");
        EntityHandle pebble = scene.CreateEntity("pebble");
        EntityHandle floor = scene.CreateEntity("floor");
        Assert.False(scene.WantsEntityEvents, "no sink: a poster builds nothing");

        Turnstile order = new Turnstile();
        RecordingSink first = new RecordingSink { Order = order };
        RecordingSink second = new RecordingSink { Order = order };
        scene.AddEntityEventSink(first);
        scene.AddEntityEventSink(second);

        // Once only.
        scene.AddEntityEventSink(first);
        Assert.True(scene.WantsEntityEvents);

        // An entity travels as an argument like any other value.
        EntityEventArg[] args =
        [
            EntityEventArg.FromEntity(floor),
            EntityEventArg.FromFloat(3.5),
        ];
        scene.PostEntityEvent(new EntityEvent(pebble, "contactBegin", args));
        Assert.True((first.Heard.Count == 1) && (second.Heard.Count == 1));
        Assert.True((first.Turn == 1) && (second.Turn == 2),
            "in the order added, and the first once");

        RecordingSink.Record heard = first.Heard[0];
        Assert.Same(scene, heard.Scene);
        Assert.Equal(pebble, heard.Target);
        Assert.Equal("contactBegin", heard.Name);
        Assert.Equal(2, heard.ArgCount);
        Assert.Equal(floor, heard.Other);
        Assert.Equal(3.5, heard.Speed);

        // Removed, a sink hears no more; the scene stores nothing for it meanwhile.
        scene.RemoveEntityEventSink(first);

        // No arguments at all.
        scene.PostEntityEvent(new EntityEvent(pebble, "animationFinished"));
        _ = Assert.Single(first.Heard);
        Assert.Equal(2, second.Heard.Count);
        Assert.Equal(0, second.Heard[1].ArgCount);
        scene.RemoveEntityEventSink(second);
        Assert.False(scene.WantsEntityEvents);
    }

    /// Where each sink's turn comes from, to check the order of sinks. The Beef shared an `int*`
    /// between the sinks; a shared counter OBJECT is the same thing without an address.
    private sealed class Turnstile
    {
        public int Next { get; set; }
    }

    /// Keeps what each post told it.
    private sealed class RecordingSink : IEntityEventSink
    {
        public struct Record
        {
            public Scene Scene;
            public EntityHandle Target;
            public string Name;
            public int ArgCount;

            /// An entity argument, first.
            public EntityHandle Other;

            /// Then a number.
            public double Speed;
        }

        public List<Record> Heard { get; } = [];

        public Turnstile? Order { get; set; }

        public int Turn { get; private set; }

        public void OnEntityEvent(Scene scene, EntityEvent entityEvent)
        {
            Record heard = default;
            heard.Scene = scene;
            heard.Target = entityEvent.Target;
            heard.Name = entityEvent.Name;
            heard.ArgCount = entityEvent.Args.Length;
            if (entityEvent.Args.Length == 2)
            {
                heard.Other = entityEvent.Args[0].Entity;
                heard.Speed = entityEvent.Args[1].Float;
            }

            Heard.Add(heard);
            if (Order != null)
            {
                Order.Next++;
                Turn = Order.Next;
            }
        }
    }
}
