using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// The reflected remap of entity references inside a component.
///
/// This is what [SerializableComponent] bought the Beef: a component with a reference field
/// covered without per type code, because the attribute forced the field reflection that finds
/// it. .NET reflects what is loaded, so the walk is the same one without the attribute; what a
/// component that could not be reflected would do is spawn with its references still pointing at
/// the template, which is the silent kind of wrong.
public class PrefabEntityRefTests
{
    private static Guid Id(uint value) => new Guid(value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    /// A reference pointing INSIDE the prefab becomes the instance's own copy.
    [Fact]
    public void AReferenceIntoThePrefabIsRemappedToTheInstance()
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle entity = scene.CreateEntity("member");

        Guid sourceId = Id(1);
        Guid liveId = Id(2);
        manager.Add(entity).Target = new EntityRef(sourceId);

        Dictionary<Guid, Guid> map = new Dictionary<Guid, Guid> { [sourceId] = liveId };

        PrefabEntityRefs.Remap(manager, entity, map);

        Assert.Equal(liveId, manager.Get(entity).Target.Id);
    }

    /// A reference inside a struct member, or inside the rows of a list of structs, is found by
    /// walking into them: left alone, every instance would point at the template's entity. The
    /// row naming something outside the prefab is still kept.
    [Fact]
    public void AReferenceInsideStructsAndListsOfStructsIsRemapped()
    {
        using Scene scene = new Scene();
        CastManager manager = scene.AddSystem<CastManager>();
        EntityHandle entity = scene.CreateEntity("stage");

        Guid sourceId = Id(1);
        Guid liveId = Id(2);
        Guid outsider = Id(99);
        ref Cast cast = ref manager.Add(entity);
        cast.Lead.Entity = new EntityRef(sourceId);
        cast.Rows =
        [
            new CastRow(0, new EntityRef(sourceId)),
            new CastRow(1, new EntityRef(outsider)),
        ];

        Dictionary<Guid, Guid> map = new Dictionary<Guid, Guid> { [sourceId] = liveId };

        PrefabEntityRefs.Remap(manager, entity, map);

        ref readonly Cast remapped = ref manager.Get(entity);
        Assert.Equal(liveId, remapped.Lead.Entity.Id);
        Assert.NotNull(remapped.Rows);
        Assert.Equal(liveId, remapped.Rows[0].Entity.Id);
        Assert.Equal(0, remapped.Rows[0].Slot);
        Assert.Equal(outsider, remapped.Rows[1].Entity.Id);
    }

    /// A list of objects (a sequence's cast rows) is walked into each object, by its own type.
    [Fact]
    public void AReferenceInsideAListsObjectsIsRemapped()
    {
        using Scene scene = new Scene();
        CastManager manager = scene.AddSystem<CastManager>();
        EntityHandle entity = scene.CreateEntity("stage");

        Guid sourceId = Id(1);
        Guid liveId = Id(2);
        Guid outsider = Id(99);
        ref Cast cast = ref manager.Add(entity);
        cast.Members =
        [
            new CastMember(new EntityRef(sourceId)),
            new CastMember(new EntityRef(outsider)),
            null,
        ];

        Dictionary<Guid, Guid> map = new Dictionary<Guid, Guid> { [sourceId] = liveId };

        PrefabEntityRefs.Remap(manager, entity, map);

        ref readonly Cast remapped = ref manager.Get(entity);
        Assert.NotNull(remapped.Members);
        Assert.NotNull(remapped.Members[0]);
        Assert.Equal(liveId, remapped.Members[0]!.Entity.Id);
        Assert.NotNull(remapped.Members[1]);
        Assert.Equal(outsider, remapped.Members[1]!.Entity.Id);
    }

    /// A reference resolving OUTSIDE the prefab is left exactly as it was: it names
    /// something in the wider scene, and rewriting it would redirect it to whichever
    /// member happened to share a guid.
    [Fact]
    public void AReferenceOutsideThePrefabIsLeftAlone()
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle entity = scene.CreateEntity("member");

        Guid outsider = Id(99);
        manager.Add(entity).Target = new EntityRef(outsider);

        Dictionary<Guid, Guid> map = new Dictionary<Guid, Guid> { [Id(1)] = Id(2) };

        PrefabEntityRefs.Remap(manager, entity, map);

        Assert.Equal(outsider, manager.Get(entity).Target.Id);
    }

    /// An unset reference stays unset rather than picking up whatever a nil guid happens
    /// to map to.
    [Fact]
    public void AnUnsetReferenceStaysUnset()
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle entity = scene.CreateEntity("member");
        _ = manager.Add(entity);

        Dictionary<Guid, Guid> map = new Dictionary<Guid, Guid> { [Guid.Empty] = Id(7) };

        PrefabEntityRefs.Remap(manager, entity, map);

        Assert.True(manager.Get(entity).Target.IsNil);
    }

    /// A component that is absent, or an entity that is gone, is a no op rather than a
    /// read through a null pool address.
    [Fact]
    public void RemappingSomethingAbsentIsANoOp()
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle entity = scene.CreateEntity("no component");

        Dictionary<Guid, Guid> map = new Dictionary<Guid, Guid> { [Id(1)] = Id(2) };

        PrefabEntityRefs.Remap(manager, entity, map);
        PrefabEntityRefs.Remap(manager, EntityHandle.Invalid, map);
    }

    /// A tool that writes scenes overrides an instance's component with the prefab's own data,
    /// its EntityRefs in the prefab's id space. Applied, they must name THIS instance's members,
    /// as a spawned component's do: left as source ids they resolved to whatever else held that
    /// id (a road's asphalt, which then gave a pet's root motion its frame). A reference outside
    /// the prefab is left alone.
    [Fact]
    public void AnOverrideNamingAPrefabMemberBySourceIdPointsAtTheInstancesCopy()
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle member = scene.CreateEntity("member");
        EntityHandle other = scene.CreateEntity("other");

        Guid memberSource = Id(1);
        Guid otherSource = Id(2);
        PrefabInstanceState state = new PrefabInstanceState();
        state.SourceIds.Add(memberSource);
        state.LiveIds.Add(scene.GetEntityId(member));
        state.SourceIds.Add(otherSource);
        state.LiveIds.Add(scene.GetEntityId(other));

        // The override's data: a Health naming the prefab's `other` by its source id.
        EntityHandle scratch = scene.CreateEntity("scratch");
        manager.Add(scratch).Target = new EntityRef(otherSource);
        PendingPrefabInstance delta = new PendingPrefabInstance();
        PendingPrefabComponentOp op = new PendingPrefabComponentOp
        {
            SourceEntity = memberSource,
            TypeId = manager.SerializationTypeId,
            Op = PendingPrefabComponentOp.Kind.Add,
        };
        SceneStreamFormat.ComponentToBlob(manager, scratch, op.Blob);
        delta.ComponentOps.Add(op);

        PrefabDeltas.Apply(scene, state, delta);
        Assert.False(Unsafe.IsNullRef(in manager.Get(member)));
        Assert.Equal(scene.GetEntityId(other), manager.Get(member).Target.Id);

        // An editor written override names a live entity outside the prefab: untouched.
        Guid outsider = Id(99);
        manager.Edit(scratch).Target = new EntityRef(outsider);
        op.Blob.Clear();
        SceneStreamFormat.ComponentToBlob(manager, scratch, op.Blob);
        PrefabDeltas.Apply(scene, state, delta);
        Assert.Equal(outsider, manager.Get(member).Target.Id);
    }
}
