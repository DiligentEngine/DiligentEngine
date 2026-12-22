using System;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Behavior.Tests;

/// A behaviour's Ref&lt;T&gt; property is bound by the engine, as a component's reference is: its
/// start finds the asset, and the asset stays loaded while the behaviour lives.
public sealed class BehaviorAssetTests
{
    [Fact]
    public void ABehaviorsAssetIsBoundBeforeItStartsAndAgainWhenItNamesAnother()
    {
        using Assets assets = new Assets("scratch_behavior_assets_entity");
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<AssetUser>("Game.AssetUser"), "user");
        play.AttachedTo(entity).SetOverride(BehaviorPropertyNames.HashOf("asset"),
            BehaviorValue.FromAsset(assets.First));
        SceneResolve(play, assets.Manager);
        play.Start();
        play.Step();

        AssetUser user = play.Instance<AssetUser>(entity);
        Assert.Equal("First", user.AtStart);
        Assert.True(user.Asset.Handle!.Holds > 0);

        // Written while it runs (a replicated value, a tool's): bound again.
        Assert.True(user.Properties.TryWrite("asset", BehaviorValue.FromAsset(assets.Second)));
        Assert.Equal("Second", user.Asset.Get!.ClassName);
        Assert.True(user.Properties.TryWrite("asset", BehaviorValue.FromAsset(Guid.Empty)));
        Assert.Null(user.Asset.Get);
        play.Stop();
    }

    [Fact]
    public void ALevelsAssetIsBoundBeforeItStarts()
    {
        using Assets assets = new Assets("scratch_behavior_assets_level");
        using BehaviorPlayScene play = new BehaviorPlayScene();
        LevelAssetUser.AtStart = string.Empty;
        play.SetLevel(play.Class<LevelAssetUser>("Game.LevelAssetUser"));
        play.Settings.SetOverride(BehaviorPropertyNames.HashOf("asset"),
            BehaviorValue.FromAsset(assets.First));
        SceneResolve(play, assets.Manager);
        play.Start();
        play.Step();

        // The author's value, bound before the start reads it.
        Assert.Equal("First", LevelAssetUser.AtStart);
        play.Stop();
    }

    /// Never resolved with a manager, a reference stays unbound and the behaviour still starts.
    [Fact]
    public void WithNoResourcesAnAssetStaysUnbound()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<AssetUser>("Game.AssetUser"), "user");
        Guid id = Guid.NewGuid();
        play.AttachedTo(entity).SetOverride(BehaviorPropertyNames.HashOf("asset"),
            BehaviorValue.FromAsset(id));
        play.Start();
        play.Step();

        Assert.Equal("none", play.Instance<AssetUser>(entity).AtStart);
        Assert.Equal(id, play.Instance<AssetUser>(entity).Asset.Id);
        play.Stop();
    }

    private static void SceneResolve(BehaviorPlayScene play, ResourceManager manager)
    {
        foreach (SceneSystem system in play.World.Systems)
        {
            system.ResolveResources(manager);
        }
    }

    internal sealed class AssetUser : EntityBehavior
    {
        [BehaviorProperty]
        public Ref<BehaviorClass> Asset;

        public string AtStart = string.Empty;

        public override void OnStart() => AtStart = Asset.Get?.ClassName ?? "none";
    }

    internal sealed class LevelAssetUser : SceneBehavior
    {
        public static string AtStart = string.Empty;

        [BehaviorProperty]
        private Ref<BehaviorClass> m_asset;

        public override void OnStart() => AtStart = m_asset.Get?.ClassName ?? "none";
    }

    /// Two assets in a database of their own.
    private sealed class Assets : IDisposable
    {
        private readonly string m_root;

        public Assets(string root)
        {
            m_root = root;
            _ = RemoveDirectoryRecursive(root);
            Assert.True(CreateDirectory(root));
            SerializableRegistry serializables = new SerializableRegistry();
            BehaviorResources.RegisterAll(serializables);
            ContentDatabase database = new ContentDatabase(new NativeFileSystem(root),
                (stream, mode) => new BinarySerializerContext(stream, mode), "asset",
                serializables);
            First = Store(database, "First");
            Second = Store(database, "Second");
            Manager = new ResourceManager(database);
            Manager.AddFactory(new BehaviorClassFactory());
        }

        public Guid First { get; }

        public Guid Second { get; }

        public ResourceManager Manager { get; }

        public void Dispose()
        {
            Manager.Dispose();
            _ = RemoveDirectoryRecursive(m_root);
        }

        private static Guid Store(ContentDatabase database, string name)
        {
            Instance? instance = database.RootGroup.CreateInstance(name,
                "Diligent.Behavior.Resource.BehaviorClassSource");
            Assert.NotNull(instance);
            Assert.True(instance.WriteObject(new BehaviorClassSource { ClassName = name }).IsOk);
            return instance.Id;
        }
    }
}
