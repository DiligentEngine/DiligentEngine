using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Xunit;

namespace Diligent.Scenes.Tests;

/// The entity table: handles, generations, the persistent id map, names, the active flags and the
/// revision counter.
public class EntityTests
{
    [Fact]
    public void CreatingEntitiesGivesUniqueValidHandles()
    {
        using Scene scene = new Scene("world");
        Assert.Equal("world", scene.Name);
        Assert.Equal(0u, scene.EntityCount);

        EntityHandle a = scene.CreateEntity("a");
        EntityHandle b = scene.CreateEntity("b");

        Assert.True(scene.IsValid(a));
        Assert.True(scene.IsValid(b));
        Assert.NotEqual(a, b);
        Assert.Equal(2u, scene.EntityCount);
        Assert.Equal("a", scene.GetEntityName(a));
        Assert.Equal("b", scene.GetEntityName(b));
        Assert.True(scene.IsActive(a), "entities start active");
    }

    /// A handle nobody assigned is the invalid one, wherever it comes from: the constructor does not
    /// run for `default`, an array's elements or an unassigned field, and the scene's first entity
    /// sits at slot 0.
    [Fact]
    public void AZeroedHandleIsTheInvalidOneAndNoEntity()
    {
        using Scene scene = new Scene();
        EntityHandle first = scene.CreateEntity("first");
        Assert.Equal(0u, first.Index);
        Assert.True(first.IsAssigned);

        EntityHandle[] zeroed = [default, (new EntityHandle[1])[0], new HandleHolder().Entity];
        foreach (EntityHandle handle in zeroed)
        {
            Assert.Equal(EntityHandle.Invalid, handle);
            Assert.Equal(EntityHandle.InvalidIndex, handle.Index);
            Assert.False(handle.IsAssigned);
            Assert.False(scene.IsValid(handle));
            Assert.NotEqual(first, handle);
        }
    }

    /// A handle's hash takes its slot as well as its generation: the live entities of a scene share
    /// few generations, so a hash of the generation alone puts them all in a handful of buckets.
    [Fact]
    public void HandlesOfOneGenerationHashApart()
    {
        HashSet<int> hashes = [];
        for (uint i = 0; i < 64; i++)
        {
            _ = hashes.Add(new EntityHandle(i, 1).GetHashCode());
        }

        Assert.Equal(64, hashes.Count);
    }

    private sealed class HandleHolder
    {
#pragma warning disable CS0649 // never assigned, which is the point
        public EntityHandle Entity;
#pragma warning restore CS0649
    }

    [Fact]
    public void DestroyingAnEntityInvalidatesItsHandle()
    {
        using Scene scene = new Scene();
        EntityHandle entity = scene.CreateEntity();
        Assert.True(scene.IsValid(entity));

        scene.DestroyEntity(entity);
        Assert.False(scene.IsValid(entity));
        Assert.Equal(0u, scene.EntityCount);

        // A second destroy names something that is already gone, which is a no op rather than a
        // fault: a caller cannot always know.
        scene.DestroyEntity(entity);
        Assert.Equal(0u, scene.EntityCount);
    }

    /// Reusing a slot BUMPS its generation, which is the whole reason the generation exists: the
    /// old handle must read as dead rather than as the new occupant.
    [Fact]
    public void ReusingASlotBumpsTheGenerationSoAStaleHandleIsCaught()
    {
        using Scene scene = new Scene();
        EntityHandle first = scene.CreateEntity();
        uint reusedIndex = first.Index;
        scene.DestroyEntity(first);

        EntityHandle second = scene.CreateEntity();
        Assert.True(second.Index == reusedIndex, "the freed slot came back");
        Assert.NotEqual(second.Generation, first.Generation);
        Assert.True(scene.IsValid(second));
        Assert.False(scene.IsValid(first), "the old handle stays dead");
    }

    [Fact]
    public void AnUnassignedOrOutOfRangeHandleNeverValidates()
    {
        using Scene scene = new Scene();
        Assert.False(scene.IsValid(EntityHandle.Invalid));
        Assert.False(scene.IsValid(new EntityHandle(999, 1)));
        Assert.Equal(string.Empty, scene.GetEntityName(EntityHandle.Invalid));

        // Every mutator tolerates one, so a caller holding a handle it has not checked cannot
        // bring the scene down.
        scene.SetActive(EntityHandle.Invalid, false);
        scene.SetEntityName(EntityHandle.Invalid, "x");
    }

    /// The persistent id is what SURVIVES a save: a handle is an index into this run, and an id is
    /// the same entity in the next one.
    [Fact]
    public void ThePersistentIdResolvesBackToItsHandle()
    {
        using Scene scene = new Scene();
        EntityHandle entity = scene.CreateEntity("named");

        Guid id = scene.GetEntityId(entity);
        Assert.NotEqual(Guid.Empty, id);
        Assert.Equal(entity, scene.FindEntity(id));

        // A stated id, as a loaded scene supplies, round trips the same way.
        Guid fixedId = new Guid(0x01234567, unchecked((short)0x89ab), unchecked((short)0xcdef), 0xfe, 0xdc, 0xba,
            0x98, 0x76, 0x54, 0x32, 0x10);
        EntityHandle loaded = scene.CreateEntity(fixedId, "loaded");
        Assert.Equal(fixedId, scene.GetEntityId(loaded));
        Assert.Equal(loaded, scene.FindEntity(fixedId));

        // After a destroy the map entry is PRUNED rather than answered with.
        scene.DestroyEntity(loaded);
        Assert.Equal(EntityHandle.Invalid, scene.FindEntity(fixedId));
    }

    [Fact]
    public void NameAndActiveAreMutableOnALiveEntity()
    {
        using Scene scene = new Scene();
        EntityHandle entity = scene.CreateEntity("orig");

        scene.SetActive(entity, false);
        Assert.False(scene.IsActive(entity));

        scene.SetEntityName(entity, "renamed");
        Assert.Equal("renamed", scene.GetEntityName(entity));
    }

    [Fact]
    public void ForEachEntityVisitsExactlyTheLiveOnes()
    {
        using Scene scene = new Scene();
        EntityHandle a = scene.CreateEntity();
        EntityHandle b = scene.CreateEntity();
        EntityHandle c = scene.CreateEntity();
        scene.DestroyEntity(b);

        int visited = 0;
        bool sawA = false;
        bool sawB = false;
        bool sawC = false;
        scene.ForEachEntity(handle =>
        {
            visited++;
            if (handle == a)
            {
                sawA = true;
            }

            if (handle == b)
            {
                sawB = true;
            }

            if (handle == c)
            {
                sawC = true;
            }
        });

        Assert.Equal(2, visited);
        Assert.True(sawA && sawC);
        Assert.False(sawB, "the destroyed slot is not visited");
    }

    [Fact]
    public void TheRevisionAdvancesOnAStructuralChange()
    {
        using Scene scene = new Scene();
        ulong before = scene.Revision;
        EntityHandle entity = scene.CreateEntity();
        Assert.True(scene.Revision > before);

        ulong afterCreate = scene.Revision;
        scene.DestroyEntity(entity);
        Assert.True(scene.Revision > afterCreate);
    }

    /// An observer, such as an editor's hierarchy, rebuilds off the revision, so every mutation
    /// that changes what it DISPLAYS has to advance it.
    ///
    /// A local transform deliberately does NOT: it would churn a rebuild on every frame of a gizmo
    /// drag, and moving something changes nothing about the tree's shape.
    [Fact]
    public void TheRevisionAdvancesOnRenameReparentAndActiveButNotOnAMove()
    {
        using Scene scene = new Scene();
        EntityHandle a = scene.CreateEntity("a");
        EntityHandle b = scene.CreateEntity("b");

        ulong revision = scene.Revision;
        scene.SetEntityName(a, "renamed");
        Assert.True(scene.Revision > revision);

        revision = scene.Revision;
        scene.SetParent(b, a);
        Assert.True(scene.Revision > revision);

        revision = scene.Revision;
        scene.SetActive(a, false);
        Assert.True(scene.Revision > revision);

        // Setting the state it already has changes nothing, so nothing is announced.
        revision = scene.Revision;
        scene.SetActive(a, false);
        Assert.Equal(revision, scene.Revision);

        revision = scene.Revision;
        Transform transform = new Transform
        {
            Position = new Float3(1, 2, 3),
        };
        scene.SetLocalTransform(a, transform);
        Assert.True(scene.Revision == revision, "a move is not a structural change");
    }

    [Fact]
    public void MoveBeforeReordersSiblingsAndRoots()
    {
        using Scene scene = new Scene();
        EntityHandle a = scene.CreateEntity("a");
        EntityHandle b = scene.CreateEntity("b");
        EntityHandle c = scene.CreateEntity("c");

        // The root list starts in creation order.
        Assert.Equal(a, scene.FirstRoot);
        Assert.Equal(b, scene.GetNextSibling(a));
        Assert.Equal(c, scene.GetNextSibling(b));

        // Before the head, which is the path that has to update the head pointer.
        ulong revision = scene.Revision;
        scene.MoveBefore(c, a);
        Assert.True(scene.Revision > revision);
        Assert.Equal(c, scene.FirstRoot);
        Assert.Equal(a, scene.GetNextSibling(c));
        Assert.Equal(b, scene.GetNextSibling(a));

        // Into the middle.
        scene.MoveBefore(c, b);
        Assert.Equal(a, scene.FirstRoot);
        Assert.Equal(c, scene.GetNextSibling(a));
        Assert.Equal(b, scene.GetNextSibling(c));

        // Already there: no churn, so an observer is not woken for nothing.
        revision = scene.Revision;
        scene.MoveBefore(c, b);
        Assert.Equal(revision, scene.Revision);

        // SetParent to invalid appends at the END of the root list, so it doubles as move to end.
        scene.SetParent(a, EntityHandle.Invalid);
        Assert.Equal(c, scene.FirstRoot);
        Assert.Equal(a, scene.GetNextSibling(b));

        // The same ordering works INSIDE a child list.
        EntityHandle parent = scene.CreateEntity("p");
        scene.SetParent(b, parent);
        scene.MoveBefore(a, b);
        Assert.Equal(parent, scene.GetParent(a));
        Assert.Equal(a, scene.GetFirstChild(parent));
        Assert.Equal(b, scene.GetNextSibling(a));

        // The cycle guard holds for a move as well as a reparent: putting the parent into its own
        // grandchild's list is refused, not half applied.
        scene.SetParent(c, b);
        revision = scene.Revision;
        scene.MoveBefore(parent, c);
        Assert.Equal(revision, scene.Revision);
        Assert.Equal(EntityHandle.Invalid, scene.GetParent(parent));
    }

    [Fact]
    public void EntitiesAreFoundByNameAndByPath()
    {
        using Scene scene = new Scene("world");
        EntityHandle player = scene.CreateEntity("Player");
        EntityHandle weapon = scene.CreateEntity("Weapon");
        EntityHandle muzzle = scene.CreateEntity("Muzzle");
        EntityHandle enemy = scene.CreateEntity("Enemy");
        scene.SetParent(weapon, player);
        scene.SetParent(muzzle, weapon);

        Assert.Equal(player, scene.FindEntityByName("Player"));
        Assert.Equal(muzzle, scene.FindEntityByName("Muzzle"));
        Assert.False(scene.FindEntityByName("Missing").IsAssigned);

        // Names are NOT unique, so the FIRST in slot order wins and the second is simply
        // unreachable this way. Identity is what the id is for.
        EntityHandle firstDuplicate = scene.CreateEntity("Dup");
        _ = scene.CreateEntity("Dup");
        Assert.Equal(firstDuplicate, scene.FindEntityByName("Dup"));

        Assert.Equal(player, scene.FindEntityByPath("Player"));
        Assert.Equal(weapon, scene.FindEntityByPath("Player/Weapon"));
        Assert.Equal(muzzle, scene.FindEntityByPath("Player/Weapon/Muzzle"));

        // Leading, trailing and doubled separators are tolerated: a path built by concatenation
        // grows them, and refusing would be pedantry.
        Assert.Equal(weapon, scene.FindEntityByPath("/Player//Weapon/"));

        // A miss at ANY depth is a miss. Enemy is a root, not under Player.
        Assert.False(scene.FindEntityByPath("Player/Muzzle").IsAssigned);
        Assert.False(scene.FindEntityByPath("Player/Weapon/Enemy").IsAssigned);
        Assert.False(scene.FindEntityByPath("").IsAssigned);
        Assert.Equal(enemy, scene.FindEntityByPath("Enemy"));

        // An invalid parent means the roots.
        Assert.Equal(player, scene.FindChildByName(EntityHandle.Invalid, "Player"));
        Assert.Equal(weapon, scene.FindChildByName(player, "Weapon"));
        Assert.False(scene.FindChildByName(player, "Muzzle").IsAssigned,
            "a grandchild is not a child");
    }

    /// An entity reference is reflected by its id, so tooling (an inspector taking it as a
    /// reference by that id) finds what it names.
    ///
    /// The Beef went on to READ the field's value through reflection. The generated catalog
    /// describes the type and does not yet carry accessors, so the read half waits on open
    /// question 6; the shape half, which is what the inspector picks the editor by, is here.
    [Fact]
    public void AnEntityReferenceIsReflectedByItsId()
    {
        TypeCatalog catalog = new TypeCatalog();
        SceneReflection.RegisterAll(catalog);

        TypeDescriptor? entityRef = catalog.FindByName("EntityRef", "Diligent.Scenes");
        Assert.NotNull(entityRef);

        MemberDescriptor id = Assert.Single(entityRef.Properties,
            member => member.Name == "Id");
        Assert.Equal("Guid", id.TypeName);
    }

    /// Each scene mints ids from a generator of its own, so two scenes (two people adding to one
    /// scene on two branches) do not mint the same id; seeded alike, they do.
    [Fact]
    public void TwoScenesMintDifferentIdsUnlessSeededAlike()
    {
        using Scene a = new Scene("a");
        using Scene b = new Scene("b");
        Assert.True(a.GetEntityId(a.CreateEntity()) != b.GetEntityId(b.CreateEntity()),
            "fresh scenes differ");

        using Scene c = new Scene("c");
        using Scene d = new Scene("d");
        c.SeedIds(42);
        d.SeedIds(42);
        Assert.True(c.GetEntityId(c.CreateEntity()) == d.GetEntityId(d.CreateEntity()),
            "seeded alike, alike");
        Assert.True(c.GetEntityId(c.CreateEntity()) == d.GetEntityId(d.CreateEntity()), "and on");
    }
}
