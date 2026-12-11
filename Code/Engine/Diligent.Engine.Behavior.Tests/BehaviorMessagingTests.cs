using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Behavior.Tests;

/// What a behaviour hears: messages sent to its entity, events published on its scene's bus, and
/// the entity events a domain posts, all delivered at the top of a tick and only to what listens.
public sealed class BehaviorMessagingTests
{
    /// A message reaches only the behaviours that subscribed to its name, and it arrives AFTER the
    /// sender's call returned, never inside it.
    [Fact]
    public void AMessageReachesWhatListensAndOnlyAtTheTickTop()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass orb = play.Class<TestOrb>("Game.Orb");
        BehaviorClass sender = play.Class<TestSender>("Game.Sender");
        EntityHandle target = play.Add(orb, "orb");
        EntityHandle from = play.Add(sender, "sender");
        play.Start();
        play.Step();

        TestOrb live = play.Instance<TestOrb>(target);
        TestSender sending = play.Instance<TestSender>(from);
        sending.Target = target;
        sending.Watching = live;
        sending.Armed = true;

        play.Step();
        Assert.Equal(1, sending.Sends);

        // What the target had heard at the moment of the send: nothing, because the delivery waits
        // for the top of a tick.
        Assert.Equal(0, sending.SeenAtSend);
        Assert.Equal(3, live.Pinged);

        // A name nothing listens for reaches nothing and is not an error.
        play.Behaviors.Send(target, "nobodyListens", BehaviorValue.FromInt(9));
        play.Step();
        Assert.Equal(3, live.Pinged);
        play.Stop();
    }

    /// A disabled behaviour, and one on an inactive entity, hear nothing.
    [Fact]
    public void ADisabledBehaviourOrAnInactiveEntityHearsNothing()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass orb = play.Class<TestOrb>("Game.Orb");
        EntityHandle disabled = play.Add(orb, "off");
        EntityHandle inactive = play.Add(orb, "frozen");
        play.Start();
        play.Step();
        TestOrb offLive = play.Instance<TestOrb>(disabled);
        TestOrb frozenLive = play.Instance<TestOrb>(inactive);

        play.AttachedTo(disabled).Enabled = false;
        play.World.SetActive(inactive, false);
        play.Step();

        play.Behaviors.Send(disabled, "ping", BehaviorValue.FromInt(1));
        play.Behaviors.Send(inactive, "ping", BehaviorValue.FromInt(1));
        play.Step();
        Assert.Equal(0, offLive.Pinged);
        Assert.Equal(0, frozenLive.Pinged);
        play.Stop();
    }

    /// A message to an entity that has gone is dropped rather than faulting the sender.
    [Fact]
    public void AMessageToAnEntityThatHasGoneIsDropped()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<TestOrb>("Game.Orb"), "orb");
        play.Start();
        play.Step();

        play.Behaviors.Send(entity, "ping", BehaviorValue.FromInt(1));
        play.World.DestroyEntity(entity);
        play.Step();
        Assert.False(play.Components.Has(entity));
        play.Stop();
    }

    /// A send loop is broken: the drain delivers up to its cap and clears what is left, so a
    /// frame returns rather than hanging.
    [Fact]
    public void ARunawaySendLoopIsBrokenRatherThanHangingTheFrame()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<TestLooper>("Game.Looper"), "loop");
        play.Start();
        play.Step();

        TestLooper live = play.Instance<TestLooper>(entity);
        play.Step();

        // It heard the cap's worth and no more, and the frame came back.
        Assert.InRange(live.Heard, 1, 4096);
        int afterFirst = live.Heard;
        play.Step();
        Assert.InRange(live.Heard - afterFirst, 0, 4096);
        play.Stop();
    }

    /// An event published on the scene's run bus reaches the Level and every listening behaviour,
    /// and nothing that does not listen.
    [Fact]
    public void ABusEventReachesTheLevelAndEveryListeningBehaviour()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        play.SetLevel(play.Class<TestLevel>("Game.Level", BehaviorKind.Scene));
        EntityHandle listener = play.Add(play.Class<TestListener>("Game.Listener"), "listener");
        EntityHandle deaf = play.Add(play.Class<TestOrb>("Game.Orb"), "orb");
        play.Start();
        play.Step();

        TestLevel level = (TestLevel)play.Behaviors.Level!;
        TestListener hears = play.Instance<TestListener>(listener);
        TestOrb orb = play.Instance<TestOrb>(deaf);

        play.Behaviors.Emit("orbCollected", BehaviorValue.FromText("gold"));
        play.Step();

        Assert.Equal("gold", Assert.Single(hears.Events));
        Assert.Equal("gold", Assert.Single(level.Heard));
        Assert.Equal(0, orb.Pinged);
        play.Stop();
    }

    /// An entity event a domain posts (a contact) arrives as a message of that name, with its
    /// first value as the payload.
    [Fact]
    public void AnEntityEventArrivesAsAMessageWithItsFirstValue()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<TestListener>("Game.Listener"), "listener");
        play.Start();
        play.Step();
        TestListener live = play.Instance<TestListener>(entity);

        EntityEventArg[] args =
        [
            EntityEventArg.FromString("wall"),
            EntityEventArg.FromFloat(12.0),
        ];
        play.World.PostEntityEvent(new EntityEvent(entity, "contactBegin", args));
        play.Step();

        Assert.Equal("wall", Assert.Single(live.Contacts));
        play.Stop();
    }

    /// A stopped scene hears nothing: the subscriptions are dropped with the instances.
    [Fact]
    public void AStoppedSceneHearsNothing()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<TestListener>("Game.Listener"), "listener");
        play.Start();
        play.Step();
        TestListener live = play.Instance<TestListener>(entity);

        play.Behaviors.Emit("orbCollected", BehaviorValue.FromText("before"));
        play.Step();
        Assert.Single(live.Events);

        play.Stop();
        play.Behaviors.Emit("orbCollected", BehaviorValue.FromText("after"));
        play.Run.Events.Drain();
        Assert.Single(live.Events);
    }
}
