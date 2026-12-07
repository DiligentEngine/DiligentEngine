using System;
using System.Runtime.CompilerServices;
using Xunit;

namespace Diligent.Resource.Tests;

/// What a ResourceHold is for, and how it ends.
///
/// A hold belongs to a PRODUCT, not to a caller: a material drawing with a texture's GPU view
/// keeps a hold on the texture's handle beside the view, because the view belongs to the texture
/// and the texture must not be released while the material draws with it. Nothing disposes a
/// product, so the handle watches each hold WEAKLY and stops counting one whose owner has been
/// collected. Beef read the same question off a SharedObject's reference count, where the last
/// share out released the handle.
///
/// A holder that DOES know when it is finished disposes its hold and the handle is free at once,
/// which is what a sequence runner released by its play does.
[Collection("Resource")]
public class ResourceHoldTests
{
    [Fact]
    public void AHoldKeepsAResourceLoadedAndGivesItBackWhenItsOwnerIsCollected()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_hold_owner");
        fixture.Manager.AddFactory(new TestProductFactory());
        fixture.Manager.SetUnusedFrames(2);

        Guid id = fixture.Author("mesh", 3, 3);
        ResourceHandle? handle = fixture.Manager.Bind<TestProduct>(id).Handle;
        Assert.NotNull(handle);
        Assert.Equal(0, handle.Holds);

        // An owner with a hold, as a material has: its life is a frame that ends, because a
        // debug build keeps a local alive to the end of its method and the case could not
        // otherwise observe its own subject.
        WeakReference<object> owner = HoldInAFrameThatEnds(handle);

        // While the owner lived the hold counted, and the resource survived its frames.
        Assert.Equal(1, handle.Holds);
        for (int i = 0; i < 10; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        Assert.NotNull(handle.Product);

        // The owner goes, and with it the hold: this is the Beef's last share out.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(owner.TryGetTarget(out _), "the owner was collected");
        Assert.Equal(0, handle.Holds);

        for (int i = 0; i < 10; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        Assert.Null(handle.Product);
    }

    /// Disposing is how a holder that knows it is finished gives the hold back at once, rather
    /// than at the next collection.
    [Fact]
    public void ADisposedHoldIsGivenBackAtOnce()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_hold_dispose");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 2, 2);
        ResourceHandle? handle = fixture.Manager.Bind<TestProduct>(id).Handle;
        Assert.NotNull(handle);

        ResourceHold hold = new ResourceHold(handle);
        Assert.Equal(1, handle.Holds);
        Assert.Same(handle, hold.Handle);

        hold.Dispose();
        Assert.Equal(0, handle.Holds);

        // Twice is a no op: a holder disposed on two paths must not take a hold it never had.
        hold.Dispose();
        Assert.Equal(0, handle.Holds);

        // Handle still answers, and that is deliberate: it says which handle this refers to, not
        // which it holds. A holder reading it after letting go is asking the wrong question.
        Assert.Same(handle, hold.Handle);
    }

    /// Two holders are two holds, so the resource stands while either lives. The Beef shared one
    /// hold between them and counted the shares; the count that matters is the handle's either
    /// way.
    [Fact]
    public void TwoHoldsBothCountAndTheResourceStandsWhileEitherLives()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_hold_two");
        fixture.Manager.AddFactory(new TestProductFactory());
        fixture.Manager.SetUnusedFrames(2);

        Guid id = fixture.Author("mesh", 4, 4);
        ResourceHandle? handle = fixture.Manager.Bind<TestProduct>(id).Handle;
        Assert.NotNull(handle);

        ResourceHold first = new ResourceHold(handle);
        ResourceHold second = new ResourceHold(handle);
        Assert.Equal(2, handle.Holds);

        first.Dispose();
        Assert.Equal(1, handle.Holds);
        for (int i = 0; i < 10; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        Assert.NotNull(handle.Product);

        second.Dispose();
        Assert.Equal(0, handle.Holds);
        for (int i = 0; i < 10; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        Assert.Null(handle.Product);
    }

    /// A hold on nothing holds nothing, which is what a factory passes when the resource it
    /// wanted was not there.
    [Fact]
    public void AHoldOnNothingHoldsNothing()
    {
        ResourceHold hold = new ResourceHold(null);
        Assert.Null(hold.Handle);
        hold.Dispose();
    }

    /// The owner lives only for this frame, so what comes back is the whole of what kept the
    /// hold alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<object> HoldInAFrameThatEnds(ResourceHandle handle)
    {
        // A stand in for a product: an object holding a hold and nothing else, which is what a
        // material's texture slot amounts to.
        object owner = new ResourceHold(handle);
        return new WeakReference<object>(owner);
    }
}
