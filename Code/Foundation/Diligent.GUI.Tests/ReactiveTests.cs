using Xunit;

namespace Diligent.GUI.Tests;

/// The reactive layer: properties that record their readers, computed values that recompute
/// lazily, and effects that rerun when what they read changes, batched on a scheduler; no manual
/// subscriptions.
///
/// Where the Beef deleted an effect or a property, these dispose the effect or detach the
/// property's Observable. That is the same event by the only means C# has: see the note at the
/// top of Reactive.cs on which of the Beef's destructors had work that was not about memory.
public class ReactiveTests
{
    [Fact]
    public void AnEffectRerunsWhenAPropertyItReadChangesAndNotOtherwise()
    {
        Property<int> score = new Property<int>(1);
        Property<int> other = new Property<int>(0);
        int seen = 0;
        using Effect effect = new Effect(() => seen = score.Get());
        Assert.Equal(1, seen);
        Assert.Equal(1u, effect.RunCount);
        _ = score.Set(5);
        Assert.Equal(5, seen);
        Assert.Equal(2u, effect.RunCount);

        // The same value: nothing to do. And one never read.
        _ = score.Set(5);
        _ = other.Set(3);
        Assert.Equal(2u, effect.RunCount);
    }

    [Fact]
    public void DependenciesAreFoundAgainOnEveryRun()
    {
        Property<bool> useA = new Property<bool>(true);
        Property<int> a = new Property<int>(1);
        Property<int> b = new Property<int>(2);
        int seen = 0;
        using Effect effect = new Effect(() => seen = useA.Get() ? a.Get() : b.Get());
        Assert.Equal(1, seen);

        // Not read on this branch.
        _ = b.Set(20);
        Assert.Equal(1u, effect.RunCount);
        _ = useA.Set(false);
        Assert.Equal(20, seen);

        // No longer read.
        _ = a.Set(10);
        Assert.Equal(2u, effect.RunCount);
        _ = b.Set(30);
        Assert.Equal(30, seen);
    }

    [Fact]
    public void AComputedValueRecomputesLazilyOncePerChange()
    {
        Property<int> price = new Property<int>(3);
        Property<int> count = new Property<int>(2);
        int evaluations = 0;
        Computed<int> total = new Computed<int>(() =>
        {
            evaluations++;
            return price.Get() * count.Get();
        });

        // Nothing read it yet.
        Assert.Equal(0, evaluations);
        Assert.Equal(6, total.Get());
        Assert.Equal(6, total.Get());
        Assert.Equal(1, evaluations);
        _ = price.Set(4);
        _ = count.Set(3);
        Assert.True(total.IsStale);

        // Not until read.
        Assert.Equal(1, evaluations);
        Assert.Equal(12, total.Get());
        Assert.Equal(2, evaluations);

        // An effect reading the computed reruns through it.
        int shown = 0;
        using Effect effect = new Effect(() => shown = total.Get());
        _ = count.Set(1);
        Assert.Equal(4, shown);
        Assert.Equal(2u, effect.RunCount);
    }

    [Fact]
    public void ASchedulerBatchesChangesIntoOneRunPerEffect()
    {
        using EffectScheduler scheduler = new EffectScheduler();
        Property<int> a = new Property<int>(0);
        Property<int> b = new Property<int>(0);
        int runs = 0;
        using Effect effect = new Effect(
            () =>
            {
                _ = a.Get();
                _ = b.Get();
                runs++;
            },
            () => scheduler);

        // The first run is at creation.
        Assert.Equal(1, runs);
        _ = a.Set(1);
        _ = b.Set(2);
        _ = a.Set(3);
        Assert.Equal(1, runs);
        Assert.True(scheduler.HasPending);
        Assert.True(effect.IsQueued);
        Assert.Equal(1u, scheduler.Flush());
        Assert.Equal(2, runs);
        Assert.False(scheduler.HasPending);
    }

    [Fact]
    public void AnEffectDisposedWhileQueuedIsNotRunAndTeardownUnlinksBothWays()
    {
        using EffectScheduler scheduler = new EffectScheduler();
        Property<int> a = new Property<int>(0);

        Effect effect = new Effect(() => _ = a.Get(), () => scheduler);
        Assert.Equal(1, a.Changed.ObserverCount);
        _ = a.Set(1);
        Assert.True(scheduler.HasPending);
        effect.Dispose();

        Assert.False(scheduler.HasPending);
        Assert.Equal(0, a.Changed.ObserverCount);
        Assert.Equal(0u, scheduler.Flush());

        // A source detached leaves the effect with no source. The Beef deleted the property here,
        // which ran the unlink its destructor held; DetachAll is that unlink, asked for directly.
        Property<int> source = new Property<int>(7);
        int seen = 0;
        using Effect reader = new Effect(() => seen = source.Get());
        Assert.Equal(7, seen);
        Assert.Equal(1, reader.SourceCount);
        source.Changed.DetachAll();
        Assert.Equal(0, reader.SourceCount);
    }

    [Fact]
    public void AnEffectThatKeepsChangingWhatItReadsIsCutOff()
    {
        using EffectScheduler scheduler = new EffectScheduler();
        Property<int> a = new Property<int>(0);
        using Effect effect = new Effect(() => a.Set(a.Get() + 1), () => scheduler);
        _ = scheduler.Flush();

        // A few rounds, not forever.
        Assert.True(effect.RunCount <= 18u);
    }

    [Fact]
    public void AnUntrackedReadRecordsNothing()
    {
        Property<int> a = new Property<int>(1);
        int runs = 0;
        using Effect effect = new Effect(() =>
        {
            _ = Observer.Untracked(() => a.Get());
            runs++;
        });

        _ = a.Set(2);
        Assert.Equal(1, runs);
        Assert.Equal(0, effect.SourceCount);
    }

    /// No scheduler: the effect would otherwise run again inside its own run, recursing.
    [Fact]
    public void AnEffectThatChangesWhatItReadRerunsAfterItselfNeverInsideItself()
    {
        Property<int> a = new Property<int>(0);
        int depth = 0;
        int deepest = 0;
        using Effect settles = new Effect(() =>
        {
            depth++;
            deepest = System.Math.Max(deepest, depth);
            if (a.Get() < 3)
            {
                _ = a.Set(a.Peek() + 1);
            }

            depth--;
        });

        Assert.Equal(3, a.Peek());
        Assert.Equal(1, deepest);

        // 0, 1, 2, 3.
        Assert.Equal(4u, settles.RunCount);

        // One that never settles is cut off, still flat.
        Property<int> b = new Property<int>(0);
        deepest = 0;
        using Effect runaway = new Effect(() =>
        {
            depth++;
            deepest = System.Math.Max(deepest, depth);
            _ = b.Set(b.Get() + 1);
            depth--;
        });

        Assert.Equal(1, deepest);
        Assert.True(runaway.RunCount <= 16u);
    }

    /// Text has its own property. The Beef's owned its string and handed out a view of it; a C#
    /// string is immutable, so a reader keeps a value that cannot change underneath it.
    [Fact]
    public void AStringPropertyTellsItsReadersOfANewValueOnly()
    {
        StringProperty label = new StringProperty("Save");
        string shown = string.Empty;
        using Effect effect = new Effect(() => shown = label.Get());
        Assert.Equal("Save", shown);
        Assert.False(label.Set("Save"));
        Assert.Equal(1u, effect.RunCount);
        Assert.True(label.Set("Save as"));
        Assert.Equal("Save as", shown);
        Assert.Equal(2u, effect.RunCount);
    }
}
