using System;
using System.Runtime.CompilerServices;
using Xunit;

namespace Diligent.Scenes.Tests;

/// The sparse set pool: add, get, has and remove by entity, dense iteration, the swap remove that
/// keeps it packed, generation staleness, and the manager driven lifecycle.
public class ComponentTests
{
    /// Teardown runs the destroy hook for whatever is STILL held.
    ///
    /// The hook is where a component's heap data is released, and a manager whose components were
    /// never removed would otherwise drop the lot.
    ///
    /// The Beef could only read the count BEFORE the scene went and leave the sweep itself to the
    /// leak checker, because the manager died with the scene. A C# manager outlives the scene that
    /// held it as long as the test names it, so the sweep is asserted here rather than inferred.
    [Fact]
    public void DestroyingTheManagerRunsTheHookForWhatIsLeft()
    {
        OwningManager manager;
        using (Scene scene = new Scene("teardown"))
        {
            manager = scene.AddSystem<OwningManager>();
            _ = manager.Add(scene.CreateEntity("a"));
            _ = manager.Add(scene.CreateEntity("b"));
            Assert.Equal(2, manager.Created);
            Assert.True(manager.Destroyed == 0, "nothing removed yet");
        }

        Assert.True(manager.Destroyed == 2, "and the sweep happens at teardown, not before");
    }

    /// A new component carries the DEFAULTS its fields declare.
    ///
    /// The pool used to zero the slot, which silently replaced every non zero default with nought:
    /// a scale of one became a scale of nothing, and a flag that starts set started clear.
    [Fact]
    public void ANewComponentStartsFromItsDeclaredDefaults()
    {
        using Scene scene = new Scene("defaults");
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle entity = scene.CreateEntity("subject");

        Assert.True(manager.Add(entity).Value == 100.0f, "not zeroed");
    }

    [Fact]
    public void AComponentIsAddedGotAndRemovedByEntity()
    {
        using HealthManager manager = new HealthManager();
        Assert.False(manager.Has(E(0)));

        manager.Add(E(0)).Value = 42.0f;

        Assert.True(manager.Has(E(0)));
        Assert.Equal(1u, manager.Count);
        Assert.Equal(42.0f, manager.Get(E(0)).Value);
        Assert.True(Absent(in manager.Get(E(1))), "a different entity has none");

        manager.RemoveComponent(E(0));
        Assert.False(manager.Has(E(0)));
        Assert.True(Absent(in manager.Get(E(0))));
        Assert.Equal(0u, manager.Count);
    }

    /// Removing from the MIDDLE swaps the last element into the hole, so the dense array stays
    /// contiguous. That contiguity is the point of the whole storage choice, and it is what a
    /// system iterating the pool relies on.
    [Fact]
    public void DenseStorageStaysPackedAcrossAMiddleRemove()
    {
        using HealthManager manager = new HealthManager();
        manager.Add(E(0)).Value = 10.0f;
        manager.Add(E(1)).Value = 20.0f;
        manager.Add(E(2)).Value = 30.0f;
        Assert.Equal(3, manager.Dense.Length);

        manager.RemoveComponent(E(1));

        Assert.Equal(2u, manager.Count);
        Assert.True(manager.Dense.Length == 2, "no hole was left behind");

        // Whatever the order became, both survivors are still reachable BY ENTITY, which is the
        // only way a caller ever asks.
        Assert.Equal(10.0f, manager.Get(E(0)).Value);
        Assert.Equal(30.0f, manager.Get(E(2)).Value);
        Assert.True(Absent(in manager.Get(E(1))));

        // And every dense slot's owner resolves back to that same slot.
        int seen = 0;
        manager.ForEach((in Health component, EntityHandle owner) =>
        {
            seen++;
            Assert.True(Unsafe.AreSame(in manager.Get(owner), in component));
        });
        Assert.Equal(2, seen);
    }

    /// A reused slot must not hand its new occupant's component to a handle from the old one. The
    /// owner stored per slot carries the WHOLE handle, so the generation catches it.
    [Fact]
    public void AReusedSlotDoesNotResolveAnOldHandle()
    {
        using HealthManager manager = new HealthManager();
        manager.Add(E(5, 1)).Value = 1.0f;
        manager.RemoveComponent(E(5, 1));

        // Slot five, taken by a new entity with its own component.
        manager.Add(E(5, 2)).Value = 2.0f;

        Assert.Equal(2.0f, manager.Get(E(5, 2)).Value);
        Assert.True(Absent(in manager.Get(E(5, 1))), "the stale handle reads as absent");
        Assert.False(manager.Has(E(5, 1)));
    }

    /// Creation is immediate but INITIALISATION is deferred, so a component can see its siblings
    /// by the time it runs. A component added and removed before that point is never initialised
    /// at all.
    [Fact]
    public void CreationIsImmediateAndInitialisationIsDeferred()
    {
        using HealthManager manager = new HealthManager();
        _ = manager.Add(E(0));
        _ = manager.Add(E(1));
        Assert.Equal(2, manager.Created);
        Assert.True(manager.Initialized == 0, "not yet");

        manager.InitializePendingComponents();
        Assert.Equal(2, manager.Initialized);

        _ = manager.Add(E(2));
        manager.RemoveComponent(E(2));
        manager.InitializePendingComponents();
        Assert.True(manager.Initialized == 2, "one that went away is never initialised");
        Assert.Equal(1, manager.Destroyed);

        // The base hook the scene calls when an entity dies takes the component with it.
        manager.OnEntityDestroyed(E(0));
        Assert.False(manager.Has(E(0)));
        Assert.Equal(2, manager.Destroyed);
    }

    [Fact]
    public void TheComponentTypeIsDistinctPerManager()
    {
        using HealthManager health = new HealthManager();
        using ComponentManager<Mana> mana = new ComponentManager<Mana>();

        Assert.Equal(typeof(Health), health.ComponentType);
        Assert.NotEqual(health.ComponentType, mana.ComponentType);
    }

    /// Resolving through the MANAGER on every access is what makes a component handle safe.
    ///
    /// A cached component reference is not: the pool swap removes and reallocates, so one either
    /// goes stale or, worse, comes to name a DIFFERENT entity's component. This walks both of
    /// those.
    [Fact]
    public void ReResolvingSurvivesASwapRemoveAndPoolGrowth()
    {
        using Scene scene = new Scene("resolve");
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle e0 = scene.CreateEntity("e0");
        EntityHandle e1 = scene.CreateEntity("e1");
        EntityHandle e2 = scene.CreateEntity("e2");
        manager.Add(e0).Value = 10.0f;
        manager.Add(e1).Value = 20.0f;
        manager.Add(e2).Value = 30.0f;

        // The manager is found by the component's TYPE, which is the token a caller has.
        ComponentManagerBase? found = scene.FindManagerByComponentType(typeof(Health));
        Assert.Same(manager, found);
        Assert.True(scene.FindManagerByComponentType(typeof(int)) == null, "no manager, no answer");

        // The reference a caching handle would have kept.
        ref Health stale = ref manager.Edit(e2);
        Assert.False(Absent(in stale));
        Assert.Equal(30.0f, stale.Value);

        // Removing ANOTHER entity's component moves e2's within the pool.
        manager.RemoveComponent(e1);

        ref Health afterRemove = ref manager.Edit(e2);
        Assert.False(Absent(in afterRemove));
        Assert.True(afterRemove.Value == 30.0f, "re-resolving still finds the real one");
        Assert.False(Unsafe.AreSame(ref afterRemove, ref stale),
            "and it moved, so the cached one was wrong");

        // Growth reallocates the pool, which moves everything.
        for (int i = 0; i < 32; i++)
        {
            manager.Add(scene.CreateEntity("filler")).Value = 1.0f;
        }

        ref Health afterGrowth = ref manager.Edit(e2);
        Assert.False(Absent(in afterGrowth));
        Assert.Equal(30.0f, afterGrowth.Value);

        // And once the component is gone, re-resolving is a clean null ref rather than a reference
        // to whatever now occupies that slot.
        manager.RemoveComponent(e2);
        Assert.True(Absent(in manager.Get(e2)));
    }

    /// A destroy hook that removes and adds components of its own manager, as a behaviour's
    /// onDestroy may, leaves the pool whole. The hook was told in place and the removal then
    /// swapped at the index it found before the hook moved the pool.
    [Fact]
    public void ADestroyHookThatChurnsItsOwnManagerLeavesThePoolWhole()
    {
        using ChurningManager manager = new ChurningManager();
        manager.Add(E(0)).Value = 1.0f;
        manager.Add(E(1)).Value = 2.0f;
        manager.Add(E(2)).Value = 3.0f;

        // The last one, which the first remove swaps into the hole.
        manager.AlsoRemove = E(2);
        manager.AddOnDestroy = E(3);
        manager.RemoveComponent(E(0));

        Assert.Equal(2, manager.ToldCount);
        Assert.True(manager.Told[0] == 1.0f, "the removed value, not what took its place");
        Assert.Equal(3.0f, manager.Told[1]);
        Assert.False(manager.FoundSelf, "gone from the pool before the hook");
        Assert.Equal(2u, manager.Count);
        Assert.False(manager.Has(E(0)));
        Assert.False(manager.Has(E(2)));
        Assert.False(Absent(in manager.Get(E(1))));
        Assert.Equal(2.0f, manager.Get(E(1)).Value);
        Assert.False(Absent(in manager.Get(E(3))));
        Assert.Equal(99.0f, manager.Get(E(3)).Value);
    }

    /// A removed component is listed as removed until ClearMarked, and nothing is listed with
    /// marking off.
    [Fact]
    public void ARemovedComponentIsListedAsRemovedUntilClearMarked()
    {
        using HealthManager manager = new HealthManager();
        _ = manager.Add(E(0));
        _ = manager.Add(E(1));
        manager.Remove(E(0));
        Assert.True(manager.Removed().IsEmpty, "off: no list");
        manager.SetMarking(true);
        manager.Remove(E(1));
        Assert.Equal(1, manager.Removed().Length);
        Assert.Equal(E(1), manager.Removed()[0]);

        // Back again: in both lists, the consumer drops then adds.
        _ = manager.Add(E(1));
        Assert.True(Listed(manager.Marked(), E(1)));
        Assert.Equal(1, manager.Removed().Length);
        manager.ClearMarked();
        Assert.True(manager.Removed().IsEmpty);
    }

    /// Marking is off by default; on, every write form lists the component once until cleared, and
    /// the reads and the unmarked forms list nothing.
    [Fact]
    public void MarkingIsOffByDefaultAndThenEveryWriteFormListsTheComponentOnce()
    {
        using HealthManager manager = new HealthManager();
        _ = manager.Add(E(0));
        _ = manager.Add(E(1));
        _ = manager.Add(E(2));
        manager.Edit(E(0)).Value = 3.0f;
        Assert.True(manager.Marked().IsEmpty, "off: no list kept");
        Assert.False(manager.IsMarking);

        manager.SetMarking(true);
        Assert.True(manager.Marked().IsEmpty);
        _ = manager.Get(E(0)).Value;
        manager.ForEach((in Health component, EntityHandle owner) => { });
        Span<Health> unmarked = manager.DenseUnmarked;
        for (int i = 0; i < unmarked.Length; i++)
        {
            unmarked[i].Value += 0.0f;
        }

        manager.ForEachUnmarked((ref Health component, EntityHandle owner) => { });
        manager.EditUnmarked(E(2)).Value = 7.0f;
        Assert.Equal(7.0f, manager.Get(E(2)).Value);
        Assert.True(Absent(in manager.EditUnmarked(E(9))), "absent, as Edit gives it");
        object? box = manager.GetComponentBoxed(E(1));
        Assert.True(manager.Marked().IsEmpty, "reads and the unmarked forms do not mark");

        manager.Edit(E(0)).Value = 4.0f;
        manager.Edit(E(0)).Value = 5.0f;
        Assert.True((manager.Marked().Length == 1) && (manager.Marked()[0] == E(0)),
            "marked twice, listed once");

        // The boxed write is the generic face of Edit, so it marks as Edit does. Writing back what
        // the read gave changes nothing, which is what the Beef's address form did.
        Assert.NotNull(box);
        Assert.True(manager.SetComponentBoxed(E(1), box));
        Assert.True(Listed(manager.Marked(), E(1)));
        manager.ClearMarked();
        Assert.True(manager.Marked().IsEmpty);

        manager.ForEachEdit((ref Health component, EntityHandle owner) => { });
        Assert.Equal(3, manager.Marked().Length);
        manager.ClearMarked();

        // A writer with no typed access.
        manager.Mark(E(2));
        Assert.True(Listed(manager.Marked(), E(2)));
        manager.ClearMarked();

        // Added: its caller fills it in after the hook.
        _ = manager.Add(E(3));
        Assert.True(Listed(manager.Marked(), E(3)));
        manager.ClearMarked();
        Assert.True(manager.MarkLeaving(E(3)));

        // Given back in the same step: no hook tells of it.
        _ = manager.Add(E(3));
        Assert.True(Listed(manager.Marked(), E(3)));

        manager.SetMarking(false);
        Assert.True(manager.Marked().IsEmpty, "turned off: the list goes");
        manager.Edit(E(0)).Value = 1.0f;
        Assert.True(manager.Marked().IsEmpty);
    }

    /// A removed component leaves the list, and the one swapped into its slot keeps its own mark.
    [Fact]
    public void ARemovedComponentLeavesTheListAndTheOneSwappedInKeepsItsOwnMark()
    {
        using HealthManager manager = new HealthManager();
        manager.SetMarking(true);
        _ = manager.Add(E(0));
        _ = manager.Add(E(1));
        _ = manager.Add(E(2));
        manager.ClearMarked();

        // Marked, then removed: E(2) swaps into its slot.
        manager.Edit(E(0)).Value = 1.0f;
        manager.Remove(E(0));
        Assert.True(manager.Marked().IsEmpty);
        Assert.False(Absent(in manager.Get(E(2))));

        // The last one marked, then another removed before it.
        manager.Edit(E(2)).Value = 2.0f;
        manager.Remove(E(1));
        Assert.True((manager.Marked().Length == 1) && (manager.Marked()[0] == E(2)));

        // Still listed: no second entry.
        manager.Edit(E(2)).Value = 3.0f;
        Assert.Equal(1, manager.Marked().Length);

        manager.ClearMarked();
        manager.Edit(E(2)).Value = 4.0f;
        manager.Remove(E(2));

        // Back, and marked as added: listed once.
        _ = manager.Add(E(2));
        Assert.Equal(1, manager.Marked().Length);
    }

    /// In Debug, a component written round Edit is caught by the consumer's check: it reports the
    /// bypass and passes by a marked component.
    [Fact]
    public void InDebugAComponentWrittenRoundEditIsCaughtByTheConsumersCheck()
    {
        using HealthManager manager = new HealthManager();
        manager.SetMarking(true);
        _ = manager.Add(E(0));
        _ = manager.Add(E(1));
        manager.ClearMarked();

        // What the consumer holds: every component's value as last synced.
        float[] held = [new Health().Value, new Health().Value];
        int mismatches = 0;
        manager.SetMarkCheck((ref Health component, EntityHandle owner) =>
        {
            bool same = component.Value == held[(int)owner.Index];
            mismatches += same ? 0 : 1;
            return same;
        });
        _ = manager.Marked();
        Assert.Equal(0, mismatches);

        // Marked: not the check's business.
        manager.Edit(E(0)).Value = 7.0f;

        // The bypass: E(1), added second, nothing removed.
        manager.DenseUnmarked[1].Value = 8.0f;
        _ = manager.Marked();
        if (ComponentManager<Health>.ChecksMarks)
        {
            Assert.True(mismatches == 1, "E(1) reported, E(0) passed by as marked");
        }
        else
        {
            Assert.True(mismatches == 0, "the check runs in Debug builds only");
        }
    }

    private static EntityHandle E(uint index, uint generation = 1) =>
        new EntityHandle(index, generation);

    /// Absence is a NULL REF, which is the pattern the framework itself uses for this
    /// (CollectionsMarshal.GetValueRefOrNullRef). The Beef compared a `T*` with null.
    private static bool Absent<T>(in T slot)
        where T : struct => Unsafe.IsNullRef(in slot);

    private static bool Listed(ReadOnlySpan<EntityHandle> marked, EntityHandle entity)
    {
        foreach (EntityHandle listed in marked)
        {
            if (listed == entity)
            {
                return true;
            }
        }

        return false;
    }
}

/// Its destroy hook removes another entity's component and adds one, as a behaviour's onDestroy
/// might, and records the value it was handed.
public class ChurningManager : ComponentManager<Health>
{
    /// The Beef held these inline rather than in an owned list, because its teardown sweep told
    /// the hook again after this class's own fields had been freed. Dispose runs with the object
    /// whole, so that hazard is gone and the array is only the shape the test reads.
    private readonly float[] m_told = new float[4];

    public EntityHandle AlsoRemove { get; set; } = EntityHandle.Invalid;

    public EntityHandle AddOnDestroy { get; set; } = EntityHandle.Invalid;

    public ReadOnlySpan<float> Told => m_told;

    public int ToldCount { get; private set; }

    public bool FoundSelf { get; private set; }

    protected override void OnComponentDestroyed(ref Health component, EntityHandle entity)
    {
        if (ToldCount < m_told.Length)
        {
            m_told[ToldCount++] = component.Value;
        }

        FoundSelf = FoundSelf || Has(entity);
        if (AlsoRemove.IsAssigned)
        {
            EntityHandle other = AlsoRemove;
            AlsoRemove = EntityHandle.Invalid;
            RemoveComponent(other);
        }

        if (AddOnDestroy.IsAssigned)
        {
            Add(AddOnDestroy).Value = 99.0f;
            AddOnDestroy = EntityHandle.Invalid;
        }
    }
}
