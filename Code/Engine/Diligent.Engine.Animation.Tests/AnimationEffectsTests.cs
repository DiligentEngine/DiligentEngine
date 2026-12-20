using System;
using Diligent.Animation;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Engine.Animation.Tests.Near;

namespace Diligent.Engine.Animation.Tests;

/// Clip events that play effects as data: the event a clip passes spawns its prefab at the bone,
/// staying where it started or following the bone, through the animation subsystem.
public sealed class AnimationEffectsTests
{
    /// A hit spawns its spark where the hand stands, offset in the hand's space, at the scene's
    /// root: the hand moving on does not move it.
    [Fact]
    public void AClipEventSpawnsItsPrefabAtTheBone()
    {
        using Stage stage = new Stage("scratch_animation_effects_stay");
        AnimationEffect hit = stage.Effect("Hit", "Hand", follow: false);
        hit.Offset = new Float3(0, 0, 1);

        EntityHandle spark = stage.RunToTheHit();
        Assert.True(stage.Level.IsValid(spark));
        Assert.Equal(EntityHandle.Invalid, stage.Level.GetParent(spark));

        // The knight at 10, its root bone slid 2 along X, the hand 1 above: 12,1, and 1 along Z.
        Float3 at = stage.Level.GetLocalTransform(spark).Position;
        Assert.True(IsNear(at.X, 12.0f));
        Assert.True(IsNear(at.Y, 1.0f));
        Assert.True(IsNear(at.Z, 1.0f));
    }

    /// A following effect rides a pivot on the bone; the pivot goes once its effect has (the
    /// spark's transient ran out).
    [Fact]
    public void AFollowingEffectRidesTheBoneAndItsPivotGoesAfterIt()
    {
        using Stage stage = new Stage("scratch_animation_effects_follow");
        _ = stage.Effect("Hit", "Hand", follow: true);

        EntityHandle spark = stage.RunToTheHit();
        EntityHandle pivot = stage.Level.GetParent(spark);
        Assert.True(stage.Level.IsValid(pivot));
        Assert.Equal(stage.Root, stage.Level.GetParent(pivot));
        Assert.Equal("Hand", stage.Attachments.Get(pivot).Bone);
        Assert.Equal(1, stage.Effects.PivotCount);

        // The knight moves: the spark comes along.
        stage.Level.SetLocalTransform(stage.Root,
            new Transform(new Float3(20, 0, 0), Quaternion.Identity, new Float3(1, 1, 1)));
        stage.Level.Update(1.0f / 30.0f);
        Assert.True(IsNear(stage.Level.GetWorldPosition(spark).X, 22.0f));

        for (int i = 0; (i < 30) && (stage.Effects.PivotCount > 0); i++)
        {
            stage.Level.Update(1.0f / 30.0f);
        }

        Assert.False(stage.Level.IsValid(spark));
        Assert.False(stage.Level.IsValid(pivot));
        Assert.Equal(0, stage.Effects.PivotCount);
    }

    /// Another event spawns nothing; a bone the skeleton lacks plays the effect at the entity.
    [Fact]
    public void OnlyItsEventSpawnsItAndAMissingBonePlaysAtTheEntity()
    {
        using (Stage other = new Stage("scratch_animation_effects_other"))
        {
            _ = other.Effect("Swing", "Hand", follow: false);
            _ = other.RunToTheHit(expectSpawn: false);
        }

        using Stage missing = new Stage("scratch_animation_effects_missing");
        _ = missing.Effect("Hit", "Tail", follow: false);
        EntityHandle spark = missing.RunToTheHit();
        Assert.True(IsNear(missing.Level.GetLocalTransform(spark).Position.X, 10.0f));
    }

    /// A knight at 10 along X: an animator on its root playing a clip that slides the root bone 2
    /// along X and passes "Hit" at a tenth of a second; a hand bone 1 above it; the skinned body
    /// under the root. A content database holds the Spark prefab, transient for a tenth of a
    /// second, which the scene's spawn system loads.
    private sealed class Stage : IDisposable
    {
        private readonly string m_root;
        private readonly AnimationSubsystem m_subsystem = new AnimationSubsystem();

        public Stage(string root)
        {
            m_root = root;
            _ = RemoveDirectoryRecursive(m_root);
            _ = CreateDirectory(m_root);
            SceneResources.RegisterAll(Serializables);
            Mount = new NativeFileSystem(m_root);
            Database = new ContentDatabase(Mount,
                (stream, mode) => new BinarySerializerContext(stream, mode), "asset",
                Serializables);
            Resources = new ResourceManager(Database);
            Resources.AddFactory(new PrefabFactory());
            Spark = StoreSpark();

            Skeleton.Bones[0].Index = 0;
            Skeleton.Bones[0].ParentIndex = -1;
            Skeleton.Bones[0].Name = "Root";
            Skeleton.Bones[1].Index = 1;
            Skeleton.Bones[1].ParentIndex = 0;
            Skeleton.Bones[1].Name = "Hand";
            Skeleton.Bones[1].LocalBindPose.Position = new Float3(0, 1, 0);
            Skeleton.BuildNameMap();
            Skeleton.FindRootBones();
            Skeleton.BuildChildIndices();
            Skeleton.ComputeInverseBindPoses();
            Clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(2, 0, 0));
            Clip.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(2, 0, 0));
            Clip.AddEvent(0.1f, "Hit");

            _ = Level.AddSystem<MeshComponentManager>();
            AnimationScene.AddAnimationSceneManagers(Level);
            PrefabSpawnScene.AddPrefabSpawnSceneManagers(Level);
            Level.GetSystem<PrefabSpawnSystem>()!.SetSource(Resources);
            Root = Level.CreateEntity("Knight");
            Level.SetLocalTransform(Root,
                new Transform(new Float3(10, 0, 0), Quaternion.Identity, new Float3(1, 1, 1)));
            EntityHandle body = Level.CreateEntity("Body");
            Level.SetParent(body, Root);
            ref SkeletalAnimationComponent animator =
                ref Level.GetSystem<SkeletalAnimationComponentManager>()!.Add(Root);
            animator.Skeleton.SetDirect(Skeleton);
            animator.Clip.SetDirect(Clip);
            animator.MeshEntities!.Add(new EntityRef(Level.GetEntityId(body)));
            _ = Effects.Add(Root);
            Level.UpdateTransforms();
            m_subsystem.OnSystemsReady(Level);
        }

        public SerializableRegistry Serializables { get; } = new SerializableRegistry();

        public NativeFileSystem Mount { get; }

        public ContentDatabase Database { get; }

        public ResourceManager Resources { get; }

        public Guid Spark { get; }

        public Skeleton Skeleton { get; } = new Skeleton(2);

        public AnimationClip Clip { get; } = new AnimationClip("Attack", 1.0f, true);

        public Scene Level { get; } = new Scene("effects");

        public EntityHandle Root { get; }

        public BoneAttachmentComponentManager Attachments =>
            Level.GetSystem<BoneAttachmentComponentManager>()!;

        public AnimationEffectsComponentManager Effects =>
            Level.GetSystem<AnimationEffectsComponentManager>()!;

        /// Adds a row playing the Spark on the knight.
        public AnimationEffect Effect(string name, string bone, bool follow)
        {
            AnimationEffect effect = new AnimationEffect
            {
                Event = name,
                Bone = bone,
                Follow = follow,
            };
            effect.Prefab.SetId(Spark);
            effect.Prefab.Bind(Resources);
            Effects.Edit(Root).Effects!.Add(effect);
            return effect;
        }

        /// Steps the scene and the subsystem past the clip's Hit; the Spark it spawned, or (when
        /// none is expected) checks there is none.
        public EntityHandle RunToTheHit(bool expectSpawn = true)
        {
            EntityHandle spark = EntityHandle.Invalid;
            for (int i = 0; (i < 6) && !spark.IsAssigned; i++)
            {
                Level.Update(1.0f / 30.0f);
                m_subsystem.Update(0.0f);
                spark = Level.FindEntityByName("Spark");
            }

            Assert.Equal(expectSpawn, spark.IsAssigned && Level.IsValid(spark));
            return spark;
        }

        /// The scene first (its animator borrows the skeleton and the clip), then the products,
        /// then the database's folder.
        public void Dispose()
        {
            m_subsystem.OnDestroying(Level);
            Level.Dispose();
            Resources.Dispose();
            _ = RemoveDirectoryRecursive(m_root);
        }

        private Guid StoreSpark()
        {
            using Scene template = new Scene("Spark");
            TransientComponentManager transients = template.AddSystem<TransientComponentManager>();
            EntityHandle spark = template.CreateEntity("Spark");
            transients.Add(spark).Seconds = 0.1f;
            Instance? instance = Database.RootGroup.CreateInstance("Spark",
                "Diligent.Scenes.Resource.PrefabDocument");
            Assert.NotNull(instance);
            Assert.True(SceneStorage.SavePrefab(template, instance).IsOk, "the prefab stored");
            return instance.Id;
        }
    }
}
