using System;
using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.Messaging.Tests;

/// The bus's whole contract: delivery is deferred, order is subscription order, and a cascade is
/// bounded.
///
/// The Beef's payloads were `Variant.Create&lt;double&gt;(7.0)` and a bare `Variant()` for none.
/// A payload is an object here, so those are `7.0` and `null`, and the Beef's `payload.Get&lt;T&gt;()`
/// is a cast.
public class EventBusTests
{
    /// Publishing does NOT deliver. That is the point: a handler runs at the top of a scope's
    /// tick with nothing else in flight, never inside whatever emitted.
    [Fact]
    public void PublishIsDeferredAndDrainDelivers()
    {
        EventBus bus = new EventBus();

        double got = 0.0;
        int calls = 0;
        bus.Subscribe(new StringHash("score"), payload =>
        {
            calls++;
            got = (double)payload!;
        });

        bus.Publish(new StringHash("score"), 7.0);
        Assert.Equal(0, calls);
        Assert.Equal(1, bus.PendingCount);

        bus.Drain();
        Assert.Equal(1, calls);
        Assert.Equal(7.0, got);
        Assert.Equal(0, bus.PendingCount);
    }

    /// A subscriber hears only its own event, subscribers fire in the order they subscribed, and
    /// unsubscribing actually stops delivery.
    [Fact]
    public void NamesFilterAndOrderIsSubscriptionOrder()
    {
        EventBus bus = new EventBus();
        StringBuilder order = new StringBuilder();

        bus.Subscribe(new StringHash("A"), _ => order.Append('1'));
        bus.Subscribe(new StringHash("A"), _ => order.Append('2'));
        uint handleB = bus.Subscribe(new StringHash("B"), _ => order.Append('B'));

        bus.Publish(new StringHash("A"), null);
        bus.Drain();
        Assert.Equal("12", order.ToString());

        bus.Unsubscribe(handleB);
        bus.Publish(new StringHash("B"), null);
        bus.Drain();
        Assert.Equal("12", order.ToString());
    }

    /// A handler's own publish lands in the SAME drain rather than waiting a frame: a chain of
    /// events settles within the tick that started it.
    [Fact]
    public void AHandlersEmitCascadesInTheSameDrain()
    {
        EventBus bus = new EventBus();
        int aCalls = 0;
        int bCalls = 0;

        bus.Subscribe(new StringHash("A"), _ =>
        {
            aCalls++;
            bus.Publish(new StringHash("B"), null);
        });
        bus.Subscribe(new StringHash("B"), _ => bCalls++);

        bus.Publish(new StringHash("A"), null);
        bus.Drain();
        Assert.Equal(1, aCalls);
        Assert.Equal(1, bCalls);
    }

    /// A handler that re-emits its own event forever must not hang the tick. The drain stops at
    /// the pass cap and says so, which is recoverable; spinning is not.
    [Fact]
    public void ARunawayEmitIsBounded()
    {
        EventBus bus = new EventBus();
        int calls = 0;

        bus.Subscribe(new StringHash("loop"), _ =>
        {
            calls++;
            bus.Publish(new StringHash("loop"), null);
        });

        bus.Publish(new StringHash("loop"), null);
        bus.Drain();

        Assert.True(calls >= 1);
        Assert.True(calls <= (int)EventBus.MaxDrainPasses, $"capped, not infinite: {calls}");
    }

    /// Clearing a scope drops its subscribers AND whatever was still queued, so a torn down
    /// scope delivers nothing afterwards.
    [Fact]
    public void ClearDropsSubscribersAndPendingEvents()
    {
        EventBus bus = new EventBus();
        int calls = 0;
        bus.Subscribe(new StringHash("A"), _ => calls++);
        bus.Publish(new StringHash("A"), null);

        Assert.Equal(1, bus.SubscriberCount);
        Assert.Equal(1, bus.PendingCount);

        bus.Clear();
        Assert.Equal(0, bus.SubscriberCount);
        Assert.Equal(0, bus.PendingCount);

        bus.Drain();
        Assert.Equal(0, calls);
    }

    /// A handler that unsubscribes itself finishes its call, and the subscriber after it still
    /// hears the event.
    ///
    /// The Beef case was also about its `deleteCallback` handover: the bus took the callback and
    /// deleted it once the handler had returned, so the test had to prove the captures were still
    /// there after the unsubscribe. Nothing here can tear a running delegate down, so what is
    /// left to check is the delivery.
    [Fact]
    public void AHandlerThatUnsubscribesItselfFinishesItsCallAndTheNextStillHears()
    {
        EventBus bus = new EventBus();
        StringBuilder order = new StringBuilder();
        uint self = 0;

        self = bus.Subscribe(new StringHash("A"), _ =>
        {
            bus.Unsubscribe(self);
            order.Append('1');
        });
        bus.Subscribe(new StringHash("A"), _ => order.Append('2'));

        bus.Publish(new StringHash("A"), null);
        bus.Publish(new StringHash("A"), null);
        bus.Drain();

        Assert.Equal("122", order.ToString());
        Assert.Equal(1, bus.SubscriberCount);
    }

    /// A subscription made by a handler joins after that event; many at once move nothing that
    /// runs.
    [Fact]
    public void ASubscriptionMadeByAHandlerJoinsAfterThatEvent()
    {
        EventBus bus = new EventBus();
        int late = 0;
        StringBuilder order = new StringBuilder();
        Action<object?> lateHandler = _ => late++;

        bus.Subscribe(new StringHash("A"), _ =>
        {
            for (int i = 0; i < 64; i++) // enough to grow the list many times over
            {
                bus.Subscribe(new StringHash("A"), lateHandler);
            }

            order.Append('a');
        });

        bus.Publish(new StringHash("A"), null);
        bus.Publish(new StringHash("A"), null);
        bus.Drain();

        Assert.Equal("aa", order.ToString());
        Assert.Equal(64, late);
        Assert.Equal(129, bus.SubscriberCount);
    }

    /// Clear from a handler stops every delivery; a Drain from a handler leaves the events to the
    /// one running.
    [Fact]
    public void ClearFromAHandlerStopsEveryDeliveryANestedDrainDoesNothing()
    {
        EventBus bus = new EventBus();
        StringBuilder order = new StringBuilder();

        bus.Subscribe(new StringHash("A"), _ =>
        {
            bus.Publish(new StringHash("B"), null);
            bus.Drain(); // nested: does nothing; B goes in the next pass
            order.Append('A');
        });
        bus.Subscribe(new StringHash("B"), _ => order.Append('B'));

        bus.Publish(new StringHash("A"), null);
        bus.Drain();
        Assert.Equal("AB", order.ToString());

        EventBus closing = new EventBus();
        int after = 0;
        closing.Subscribe(new StringHash("A"), _ => closing.Clear());
        closing.Subscribe(new StringHash("A"), _ => after++);
        closing.Publish(new StringHash("A"), null);
        closing.Drain();

        Assert.Equal(0, after);
        Assert.Equal(0, closing.SubscriberCount);
    }
}
