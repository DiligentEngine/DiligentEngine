using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// A field naming a scene (SceneRef): a reference to tooling, set by id and never bound, kept with
/// its component, and reported to a pruned export by the component's manager.
public class SceneRefTests
{
    [Fact]
    public void ASceneRefIsAReferenceToASceneThatNothingBinds()
    {
        using SceneResourceFixture fixture = new SceneResourceFixture("scratch_scene_ref_shape");
        Type type = typeof(SceneRef);

        Assert.True(ReferenceShape.Is(type));
        Assert.True(ReferenceShape.IsIdReference(type));
        Assert.False(ReferenceShape.IsBound(type));
        Assert.Equal(typeof(SceneDocument), ReferenceShape.Target(type));

        // Assigned as a picker or an agent assigns a reference, with a manager at hand: the id is
        // taken and nothing is bound. The BOX is what Assign writes, where the Beef wrote through
        // the value's address, so the caller unboxes it back.
        Guid level = Guid.NewGuid();
        object boxed = new SceneRef();
        Assert.True(ReferenceShape.Assign(boxed, level, fixture.Manager).IsOk);

        SceneRef exit = (SceneRef)boxed;
        Assert.Equal(level, exit.Id);
        Assert.True(exit.IsSet);
        Assert.Null(fixture.Manager.FindHandle(level));
        Assert.Equal(level, ReferenceShape.Id(boxed).Value);
    }

    [Fact]
    public void AComponentKeepsItsSceneRefAndItsManagerReportsItForAnExport()
    {
        Guid level = Guid.NewGuid();
        using Scene source = new Scene("hall");
        LevelExitManager exits = source.AddSystem<LevelExitManager>();
        EntityHandle door = source.CreateEntity("Door");
        exits.Add(door).Next = new SceneRef(level);
        _ = exits.Add(source.CreateEntity("Wall")); // names none

        List<Guid> unbound = [];
        exits.CollectUnboundReferences(unbound);
        Assert.Single(unbound);
        Assert.Equal(level, unbound[0]);

        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        SceneSerializer.SerializeScene(writer, source, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        using Scene loaded = new Scene("hall");
        LevelExitManager loadedExits = loaded.AddSystem<LevelExitManager>();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);

        ref readonly LevelExit back = ref loadedExits.Get(loaded.FindEntityByName("Door"));
        Assert.False(System.Runtime.CompilerServices.Unsafe.IsNullRef(in back));
        Assert.Equal(level, back.Next.Id);
    }
}
