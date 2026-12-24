using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Scenes.Tests;

/// A product type for the references below.
public sealed class HeldProduct
{
}

/// Builds a HeldProduct for any record.
public sealed class HeldProductFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<HeldProduct>();

    public Type CookedType => typeof(object);

    public object? Create(ResourceManager manager, Instance instance) => new HeldProduct();
}

/// A component holding a reference, as a real one does.
///
/// The Beef needed [Reflect(.NonStaticFields)] here, because its reflection was opt-in and the id
/// walk would otherwise have found no fields. The walk here is generated (ReferenceWalkGenerator)
/// for every type holding a Ref, in this project as in any other, so there is nothing to opt into.
public struct Skin
{
    public Ref<HeldProduct> Texture;
    public List<Ref<HeldProduct>>? Extras;

    public Skin()
    {
        Texture = new Ref<HeldProduct>(Guid.Empty);
        Extras = null;
    }
}

public class SkinManager : ComponentManager<Skin>
{
}

/// What a scene answers a resource manager's holder with: the ids its components reference, as they
/// are now (a reference re-pointed after binding included), for every live scene, and none once the
/// scene is gone.
public class SceneResourceIdsTests
{
    [Fact]
    public void ALiveScenesComponentsNameTheirResourcesUntilTheSceneGoes()
    {
        Guid first = Guid.NewGuid();
        Guid extra = Guid.NewGuid();
        Guid repointed = Guid.NewGuid();
        Scene scene = new Scene("held");
        SkinManager manager = scene.AddSystem<SkinManager>();
        EntityHandle entity = scene.CreateEntity("a");
        ref Skin skin = ref manager.Add(entity);
        skin.Texture = new Ref<HeldProduct>(first);
        skin.Extras = [new Ref<HeldProduct>(extra)];

        HashSet<Guid> held = [];
        Scene.CollectLiveResourceIds(held);
        Assert.True(held.Contains(first) && held.Contains(extra));

        // Re-pointed by any path: the next answer has the new id, not the old.
        skin.Texture.SetId(repointed);
        held.Clear();
        Scene.CollectLiveResourceIds(held);
        Assert.True(held.Contains(repointed) && !held.Contains(first));

        scene.Dispose();
        held.Clear();
        Scene.CollectLiveResourceIds(held);
        Assert.True(!held.Contains(repointed) && !held.Contains(extra),
            "a gone scene names nothing");
    }

    /// The live scenes as a manager's holder: what a loaded scene references stays loaded however
    /// long nothing else holds it, and is released once the scene is gone.
    [Fact]
    public void WhatALoadedSceneReferencesStaysUntilTheSceneGoes()
    {
        string dir = "scratch_scene_hold";
        _ = RemoveDirectoryRecursive(dir);
        _ = CreateDirectory(dir);
        try
        {
            NativeFileSystem mount = new NativeFileSystem(dir);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "asset");
            ResourceManager resources = new ResourceManager(database);
            resources.AddFactory(new HeldProductFactory());
            resources.SetUnusedFrames(2);
            _ = Scene.HoldResources(resources);
            Guid id = database.RootGroup.CreateInstance("skin", "Held")!.Id;

            Scene scene = new Scene("held");
            SkinManager manager = scene.AddSystem<SkinManager>();
            ref Skin skin = ref manager.Add(scene.CreateEntity("a"));
            skin.Texture = new Ref<HeldProduct>(id);
            skin.Texture.Bind(resources);
            ResourceHandle? handle = resources.FindHandle(id);
            Assert.NotNull(handle);
            object? product = handle.Product;
            Assert.NotNull(product);

            for (int i = 0; i < 5; i++)
            {
                resources.CollectGarbage();
            }

            Assert.True(ReferenceEquals(handle.Product, product),
                "held while the scene is loaded");

            // The holders are asked each time it comes due, so it goes within its frames.
            scene.Dispose();
            for (int i = 0; i < 2; i++)
            {
                resources.CollectGarbage();
            }

            Assert.Null(handle.Product);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }
}
