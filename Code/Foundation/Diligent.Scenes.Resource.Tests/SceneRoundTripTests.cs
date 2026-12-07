using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// A scene written and read back.
///
/// The one property that matters: what comes back IS what went out. A serializer is the
/// only code in an engine whose bugs are permanent, because a bad write is discovered when
/// the save is already the only copy.
public class SceneRoundTripTests
{
    /// Builds a scene worth saving: a hierarchy in a deliberate sibling order, components
    /// on some of it, and a settings block.
    private static void Populate(Scene scene)
    {
        scene.SetName("world");
        HealthManager manager = scene.AddSystem<HealthManager>();
        WorldSystem world = scene.AddSystem<WorldSystem>();
        world.Block.Gravity = -3.5f;
        world.Block.Wind = new Float3(1, 2, 3);

        EntityHandle player = scene.CreateEntity("Player");
        EntityHandle weapon = scene.CreateEntity("Weapon");
        EntityHandle muzzle = scene.CreateEntity("Muzzle");
        EntityHandle enemy = scene.CreateEntity("Enemy");
        scene.SetParent(weapon, player);
        scene.SetParent(muzzle, weapon);

        Transform transform = new Transform
        {
            Position = new Float3(1, 2, 3),
            Scale = new Float3(2, 2, 2),
        };
        scene.SetLocalTransform(player, transform);
        scene.SetActive(enemy, false);

        manager.Add(player).Value = 55.0f;
        manager.Add(enemy).Armour = 7;
    }

    private static void RoundTrip(Scene source, Scene target, SceneStreamEncoding encoding)
    {
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        SceneSerializer.SerializeScene(writer, source, ScenePrefabMode.Referenced, true, encoding);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, target, ScenePrefabMode.Referenced, true, encoding);
    }

    [Fact]
    public void AWholeSceneSurvivesABinaryRoundTrip()
    {
        using Scene source = new Scene();
        Populate(source);

        using Scene target = new Scene();
        HealthManager manager = target.AddSystem<HealthManager>();
        WorldSystem world = target.AddSystem<WorldSystem>();

        RoundTrip(source, target, SceneStreamEncoding.Binary);

        Assert.Equal("world", target.Name);
        Assert.Equal(4u, target.EntityCount);

        // Identity survives: an entity is found by the SAME guid it was saved under.
        foreach (string name in new[] { "Player", "Weapon", "Muzzle", "Enemy" })
        {
            EntityHandle original = source.FindEntityByName(name);
            EntityHandle restored = target.FindEntity(source.GetEntityId(original));
            Assert.True(restored.IsAssigned, $"{name} came back under its own id");
            Assert.Equal(name, target.GetEntityName(restored));
        }

        // The hierarchy, by path, which only resolves if parents relinked correctly.
        Assert.True(target.FindEntityByPath("Player/Weapon/Muzzle").IsAssigned);

        EntityHandle player = target.FindEntityByName("Player");
        Transform transform = target.GetLocalTransform(player);
        Assert.Equal(1.0f, transform.Position.X);
        Assert.Equal(2.0f, transform.Scale.Y);

        EntityHandle enemy = target.FindEntityByName("Enemy");
        Assert.False(target.IsActive(enemy), "the active flag round trips");

        // Components came back on the RIGHT entities, with their values.
        Assert.Equal(2u, manager.Count);
        Assert.Equal(55.0f, manager.Get(player).Value);
        Assert.Equal(7, manager.Get(enemy).Armour);
        Assert.True(Unsafe.IsNullRef(ref manager.Get(target.FindEntityByName("Weapon"))));

        Assert.Equal(-3.5f, world.Block.Gravity);
        Assert.Equal(3.0f, world.Block.Wind.Z);
    }

    /// Sibling ORDER round trips, which pool order would not: the hierarchy is something a
    /// person arranges, and a save that reshuffled it every time would be useless.
    [Fact]
    public void SiblingOrderRoundTrips()
    {
        using Scene source = new Scene();
        _ = source.AddSystem<HealthManager>();
        EntityHandle a = source.CreateEntity("a");
        EntityHandle b = source.CreateEntity("b");
        EntityHandle c = source.CreateEntity("c");

        // Deliberately not creation order.
        source.MoveBefore(c, a);
        source.MoveBefore(b, a);

        using Scene target = new Scene();
        _ = target.AddSystem<HealthManager>();
        RoundTrip(source, target, SceneStreamEncoding.Binary);

        EntityHandle first = target.FirstRoot;
        EntityHandle second = target.GetNextSibling(first);
        EntityHandle third = target.GetNextSibling(second);
        Assert.Equal("c", target.GetEntityName(first));
        Assert.Equal("b", target.GetEntityName(second));
        Assert.Equal("a", target.GetEntityName(third));
    }

    /// A component whose manager is ABSENT is kept verbatim rather than dropped, and
    /// written straight back out. Losing a plugin's data because its plugin was not loaded
    /// is the one failure a save must never have.
    [Fact]
    public void AComponentWithNoManagerIsPreservedAndWrittenBack()
    {
        using Scene source = new Scene();
        Populate(source);

        // A target with NO health manager: the records have nowhere to go.
        using Scene bare = new Scene();
        _ = bare.AddSystem<WorldSystem>();
        RoundTrip(source, bare, SceneStreamEncoding.Binary);

        Assert.Equal(2, bare.UnresolvedComponents.Length);
        Assert.Equal("test.Health", bare.UnresolvedComponents[0].TypeId);
        Assert.NotEmpty(bare.UnresolvedComponents[0].Payload);

        // Saving that scene and loading it into one that DOES have the manager restores
        // them as real components: the data survived a full trip through a build that
        // could not understand it.
        using Scene restored = new Scene();
        HealthManager manager = restored.AddSystem<HealthManager>();
        _ = restored.AddSystem<WorldSystem>();
        RoundTrip(bare, restored, SceneStreamEncoding.Binary);

        Assert.True(restored.UnresolvedComponents.IsEmpty);
        Assert.Equal(2u, manager.Count);
        Assert.Equal(55.0f, manager.Get(restored.FindEntityByName("Player")).Value);
    }

    /// A component read into place (a load, an undo's paste) is marked; a save reads and marks
    /// nothing.
    [Fact]
    public void AComponentReadIntoPlaceIsMarkedAndASaveMarksNothing()
    {
        EntityHandle entity = new EntityHandle(0, 1);
        using HealthManager written = new HealthManager();
        written.Add(entity).Value = 12.0f;
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        written.WriteComponent(new BinarySerializer(buffer, SerializeMode.Write), entity);

        using HealthManager read = new HealthManager();
        _ = read.Add(entity);
        read.SetMarking(true);
        read.ClearMarked();
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        read.ReadComponent(new BinarySerializer(buffer, SerializeMode.Read), entity);

        Assert.Equal(12.0f, read.Get(entity).Value);
        Assert.Equal(1, read.Marked().Length);
        Assert.Equal(entity, read.Marked()[0]);

        read.ClearMarked();
        read.WriteComponent(
            new BinarySerializer(new Core.IO.MemoryStream(), SerializeMode.Write), entity);
        Assert.True(read.Marked().IsEmpty);
    }

    /// The same bargain for a system's settings block.
    [Fact]
    public void SettingsOfAnAbsentSystemArePreservedAndWrittenBack()
    {
        using Scene source = new Scene();
        Populate(source);

        using Scene bare = new Scene();
        _ = bare.AddSystem<HealthManager>();
        RoundTrip(source, bare, SceneStreamEncoding.Binary);

        Assert.Equal(1, bare.UnresolvedSettingsRecords.Length);
        Assert.Equal("test.World", bare.UnresolvedSettingsRecords[0].SystemId);

        using Scene restored = new Scene();
        _ = restored.AddSystem<HealthManager>();
        WorldSystem world = restored.AddSystem<WorldSystem>();
        RoundTrip(bare, restored, SceneStreamEncoding.Binary);

        Assert.True(restored.UnresolvedSettingsRecords.IsEmpty);
        Assert.Equal(-3.5f, world.Block.Gravity);
    }

    /// A stream that is not ours stops at the header rather than being parsed as though it
    /// were. The next thing read would be a count, and a garbage count allocates.
    [Fact]
    public void AForeignStreamIsRefusedAtTheHeader()
    {
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        uint notOurMagic = 0x12345678;
        Serializing.SerializeValue(writer, "magic", ref notOurMagic);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene target = new Scene();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, target);

        Assert.Equal(0u, target.EntityCount);
        Assert.False(reader.IsPayloadOk, "and the payload is marked failed");
    }

    /// An own-active child under a saved-inactive parent comes back DARK, with its own flag
    /// intact.
    ///
    /// The load order is what makes this worth pinning: the entities block sets the active
    /// flags and the parents are relinked afterwards, so the reparent has to settle the
    /// effective state or the child runs for a frame it was never meant to.
    [Fact]
    public void AChildUnderASavedInactiveParentLoadsDark()
    {
        using Scene source = new Scene();
        _ = source.AddSystem<HealthManager>();
        EntityHandle parent = source.CreateEntity("parent");
        EntityHandle child = source.CreateEntity("child");
        source.SetParent(child, parent);
        source.SetActive(parent, false); // the child's own flag stays set

        Guid parentId = source.GetEntityId(parent);
        Guid childId = source.GetEntityId(child);

        using Scene target = new Scene();
        _ = target.AddSystem<HealthManager>();
        RoundTrip(source, target, SceneStreamEncoding.Binary);

        EntityHandle restoredParent = target.FindEntity(parentId);
        EntityHandle restoredChild = target.FindEntity(childId);
        Assert.True(restoredParent.IsAssigned);
        Assert.True(restoredChild.IsAssigned);

        Assert.False(target.IsActive(restoredParent));
        Assert.True(target.IsActive(restoredChild), "its own flag round trips");
        Assert.False(target.IsEffectivelyActive(restoredParent));
        Assert.False(target.IsEffectivelyActive(restoredChild), "dark from frame one");

        // And activating the parent at runtime brings the subtree up.
        target.SetActive(restoredParent, true);
        Assert.True(target.IsEffectivelyActive(restoredChild));
    }
}
