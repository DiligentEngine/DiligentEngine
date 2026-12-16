using System;
using Diligent.Animation;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Engine.Animation.Tests.Near;

namespace Diligent.Engine.Animation.Tests;

/// A skeletal animator's resource references: they round trip by id, resolve through the manager's
/// proxies, and the picks that land one at a time still start playback.
public sealed class SkeletalAnimationRefTests
{
    /// The animator's references, walked by its generated walk, which the player relies on: a
    /// prefab instance's meshes and root motion target are remapped to its own entities by it,
    /// and a scene holds the skeleton and the clip by it. A reflected walk found none of them in
    /// a NativeAOT player.
    [Fact]
    public void TheAnimatorsWalkRemapsItsEntitiesInPlaceAndCollectsItsResources()
    {
        Guid template = Guid.NewGuid();
        Guid live = Guid.NewGuid();
        Guid outside = Guid.NewGuid();
        Guid skeletonId = Guid.NewGuid();
        Guid clipId = Guid.NewGuid();

        using Scene scene = new Scene();
        SkeletalAnimationComponentManager animators =
            scene.AddSystem<SkeletalAnimationComponentManager>();
        EntityHandle rig = scene.CreateEntity("Rig");
        ref SkeletalAnimationComponent authoring = ref animators.Add(rig);
        authoring.Skeleton.SetId(skeletonId);
        authoring.Clip.SetId(clipId);
        authoring.MeshEntities = [new EntityRef(template), new EntityRef(outside)];
        authoring.RootMotionTarget = new EntityRef(template);

        Assert.True(Diligent.Core.Reflection.ReferenceWalk.Has<SkeletalAnimationComponent>());

        PrefabEntityRefs.Remap(animators, rig, new System.Collections.Generic.Dictionary<Guid, Guid>
        {
            [template] = live,
        });

        // Remapped where it lives, and a reference outside the prefab left alone.
        SkeletalAnimationComponent remapped = animators.Get(rig);
        Assert.Equal(live, remapped.MeshEntities![0].Id);
        Assert.Equal(outside, remapped.MeshEntities[1].Id);
        Assert.Equal(live, remapped.RootMotionTarget.Id);

        System.Collections.Generic.HashSet<Guid> held = [];
        animators.CollectResourceIds(held);
        Assert.Equal(2, held.Count);
        Assert.Contains(skeletonId, held);
        Assert.Contains(clipId, held);
    }

    [Fact]
    public void ASceneRoundTripResolvesTheSkeletonAndClipThroughProxies()
    {
        using AnimationResourceFixture fixture =
            new AnimationResourceFixture("scratch_engine_animref_db");
        Guid skeletonId = fixture.CookSkeleton("Skel");
        Guid clipId = fixture.CookClip("Walk");

        // Author a scene referencing both BY ID only.
        Core.IO.MemoryStream blob = new Core.IO.MemoryStream();
        using (Scene scene = new Scene())
        {
            SkeletalAnimationComponentManager authored =
                scene.AddSystem<SkeletalAnimationComponentManager>();
            EntityHandle entity = scene.CreateEntity("Rig");
            ref SkeletalAnimationComponent authoring = ref authored.Add(entity);
            authoring.Skeleton.SetId(skeletonId);
            authoring.Clip.SetId(clipId);
            authoring.Speed = 1.5f;
            authoring.StartTime = 0.25f;

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, scene);
            Assert.True(writer.IsOk);
        }

        // Load into a FRESH scene, then run the post load resolve.
        using Scene loaded = new Scene();
        _ = loaded.AddSystem<MeshComponentManager>();
        SkeletalAnimationComponentManager animators =
            loaded.AddSystem<SkeletalAnimationComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded);
        Assert.True(reader.IsOk);

        Assert.Equal(1u, animators.ComponentCount);
        EntityHandle rig = Sole(loaded);
        Assert.True(loaded.IsValid(rig));

        // The identities and the tunables survived, and nothing is bound until the resolve.
        Assert.Equal(skeletonId, animators.Get(rig).Skeleton.Id);
        Assert.Equal(clipId, animators.Get(rig).Clip.Id);
        Assert.Null(animators.Get(rig).Skeleton.Get);
        Assert.Null(animators.Get(rig).Clip.Get);
        Assert.True(IsNear(animators.Get(rig).Speed, 1.5f));
        Assert.True(IsNear(animators.Get(rig).StartTime, 0.25f));

        SceneResolve.ResolveSceneResources(loaded, fixture.Manager);

        Skeleton? skeleton = animators.Get(rig).Skeleton.Get;
        Assert.NotNull(skeleton);
        Assert.Equal(2, skeleton.BoneCount);
        Assert.Equal(1, skeleton.FindBone("child"));

        AnimationClip? clip = animators.Get(rig).Clip.Get;
        Assert.NotNull(clip);
        Assert.True(IsNear(clip.Duration, 2.0f));
        Assert.True(clip.IsLooping);

        // The close and reopen flow: after the load and the resolve, the FIRST tick builds the
        // player and starts the persisted clip.
        Assert.Null(animators.Get(rig).Player);
        loaded.Update(1.0f / 60.0f);
        Assert.NotNull(animators.Get(rig).Player);
        Assert.Same(clip, animators.Get(rig).Player!.CurrentClip);
    }

    /// A DIRECT object is the sample and spawn path: it wins, and it serializes nothing.
    [Fact]
    public void RuntimeObjectsStillAssign()
    {
        Skeleton skeleton = new Skeleton(2);
        AnimationResourceFixture.BuildChain(skeleton);
        AnimationClip clip = new AnimationClip("walk", 1.0f, false);

        SkeletalAnimationComponent animator = new SkeletalAnimationComponent();
        animator.Skeleton.SetDirect(skeleton);
        animator.Clip.SetDirect(clip);

        Assert.Same(skeleton, animator.Skeleton.Get);
        Assert.Same(clip, animator.Clip.Get);
        Assert.Equal(Guid.Empty, animator.Skeleton.Id);
        Assert.Equal(Guid.Empty, animator.Clip.Id);
    }

    /// The editor flow: references land ONE AT A TIME across frames. Playback has to start when
    /// the clip arrives after the player was already built for the skeleton, and to restart when
    /// the clip behind the reference changes.
    [Fact]
    public void SequentialPicksStartPlayback()
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<MeshComponentManager>();
        SkeletalAnimationComponentManager animators =
            scene.AddSystem<SkeletalAnimationComponentManager>();
        EntityHandle entity = scene.CreateEntity("Rig");

        Skeleton skeleton = new Skeleton(2);
        AnimationResourceFixture.BuildChain(skeleton);
        AnimationClip walk = new AnimationClip("walk", 1.0f, false);
        AnimationClip run = new AnimationClip("run", 0.5f, false);

        _ = animators.Add(entity);

        // Only the skeleton is picked: a player exists, but nothing plays.
        animators.Edit(entity).Skeleton.SetDirect(skeleton);
        scene.Update(1.0f / 60.0f);
        Assert.NotNull(animators.Get(entity).Player);
        Assert.Null(animators.Get(entity).Player!.CurrentClip);

        // The clip pick lands, and it starts on the EXISTING player.
        animators.Edit(entity).Clip.SetDirect(walk);
        scene.Update(1.0f / 60.0f);
        Assert.Same(walk, animators.Get(entity).Player!.CurrentClip);

        // A DIFFERENT clip replays, which is the same mechanism a hot reload's swap takes.
        animators.Edit(entity).Clip.SetDirect(run);
        scene.Update(1.0f / 60.0f);
        Assert.Same(run, animators.Get(entity).Player!.CurrentClip);
    }

    /// ONE animator drives every part of a multi part character, named by stable id, and the names
    /// survive a round trip.
    [Fact]
    public void OneAnimatorFeedsSeveralPartsAndTheRefsPersist()
    {
        Skeleton skeleton = new Skeleton(2);
        AnimationResourceFixture.BuildChain(skeleton);
        AnimationClip clip = new AnimationClip("walk", 1.0f, true);

        Core.IO.MemoryStream blob = new Core.IO.MemoryStream();
        using (Scene scene = new Scene())
        {
            MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
            SkeletalAnimationComponentManager animators =
                scene.AddSystem<SkeletalAnimationComponentManager>();

            EntityHandle rig = scene.CreateEntity("Rig");
            EntityHandle partA = scene.CreateEntity("PartA");
            EntityHandle partB = scene.CreateEntity("PartB");
            _ = meshes.Add(partA);
            _ = meshes.Add(partB);

            ref SkeletalAnimationComponent animator = ref animators.Add(rig);
            animator.Skeleton.SetDirect(skeleton);
            animator.Clip.SetDirect(clip);
            animator.MeshEntities!.Add(new EntityRef(scene.GetEntityId(partA)));
            animator.MeshEntities.Add(new EntityRef(scene.GetEntityId(partB)));

            scene.Update(1.0f / 60.0f);

            // Both parts are posed by the ONE player.
            Assert.True(scene.FindSkinningPalette(partA, out SkinningPalette fedA));
            Assert.True(scene.FindSkinningPalette(partB, out SkinningPalette fedB));
            Assert.Equal(2, fedA.BoneCount);

            // The same evaluation, rather than a player each.
            Assert.Equal(fedA.Current, fedB.Current);

            // The references are part of the persisted state, still naming the same entities.
            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, scene);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        _ = loaded.AddSystem<MeshComponentManager>();
        SkeletalAnimationComponentManager reloadedAnimators =
            loaded.AddSystem<SkeletalAnimationComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded);
        Assert.True(reader.IsOk);

        EntityHandle reloaded = Sole(loaded);
        Assert.True(loaded.IsValid(reloaded));
        Assert.Equal(2, reloadedAnimators.Get(reloaded).MeshEntities!.Count);
        Assert.Equal("PartA", loaded.GetEntityName(
            loaded.FindEntity(reloadedAnimators.Get(reloaded).MeshEntities![0].Id)));
        Assert.Equal("PartB", loaded.GetEntityName(
            loaded.FindEntity(reloadedAnimators.Get(reloaded).MeshEntities![1].Id)));
    }

    /// The player holds what it samples: a clip re-pointed at nothing (a pick of an asset still
    /// loading) leaves the player on the old clip, which stays loaded however long nothing else
    /// names it, and goes once the animator does.
    [Fact]
    public void ThePlayerHoldsTheClipItSamplesUntilTheAnimatorGoes()
    {
        using AnimationResourceFixture fixture =
            new AnimationResourceFixture("scratch_engine_animref_hold");
        Guid skeletonId = fixture.CookSkeleton("Skel");
        Guid clipId = fixture.CookClip("Walk");
        fixture.Manager.SetUnusedFrames(2);

        Scene scene = new Scene();
        _ = scene.AddSystem<MeshComponentManager>();
        SkeletalAnimationComponentManager animators =
            scene.AddSystem<SkeletalAnimationComponentManager>();
        EntityHandle entity = scene.CreateEntity("Rig");
        ref SkeletalAnimationComponent animator = ref animators.Add(entity);
        animator.Skeleton.SetId(skeletonId);
        animator.Clip.SetId(clipId);
        SceneResolve.ResolveSceneResources(scene, fixture.Manager);
        scene.Update(1.0f / 60.0f);
        AnimationClip? clip = animators.Get(entity).Clip.Get;
        Assert.NotNull(clip);
        Assert.Same(clip, animators.Get(entity).Player!.CurrentClip);
        ResourceHandle? clipHandle = fixture.Manager.FindHandle(clipId);
        Assert.NotNull(clipHandle);

        // Re-pointed at nothing: the player plays on with the old clip.
        animators.Edit(entity).Clip.SetId(Guid.NewGuid());
        animators.Edit(entity).Clip.Rebind(fixture.Manager);
        for (int i = 0; i < 6; i++)
        {
            scene.Update(1.0f / 60.0f);
            fixture.Manager.CollectGarbage();
        }

        // Held while the player samples it.
        Assert.Same(clip, clipHandle.Product);
        Assert.Same(clip, animators.Get(entity).Player!.CurrentClip);

        scene.Dispose();
        for (int i = 0; i < 4; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        // Released once the animator went.
        Assert.Null(clipHandle.Product);
    }

    /// The scene's one animator, by its entity: the Beef handed back a pointer into the pool,
    /// which a later Add would move.
    private static EntityHandle Sole(Scene scene)
    {
        EntityHandle found = EntityHandle.Invalid;
        scene.GetSystem<SkeletalAnimationComponentManager>()!
            .ForEach((ref SkeletalAnimationComponent component, EntityHandle owner) =>
                found = owner);
        return found;
    }
}
