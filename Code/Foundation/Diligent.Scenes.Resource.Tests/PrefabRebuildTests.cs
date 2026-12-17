using System;
using Diligent.Core;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// Reverting an instance, and carrying a template edit out to every instance of it.
///
/// The bargain a prefab makes: change the template and every instance follows, EXCEPT
/// where somebody deliberately changed an instance. These are the tests that the exception
/// holds, because a rebuild that quietly discarded a user's work would make the feature
/// unusable.
public class PrefabRebuildTests
{
    /// The seed every version of the template is authored with.
    private const ulong TemplateAuthoring = 0x7E3D;

    private static Guid PrefabId => new Guid(0xABCD, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    /// The template: a turret with a barrel and health on the root. <paramref name="health"/>
    /// sets what the template says, so a test can capture a SECOND, edited version of it.
    private static byte[] CapturePayload(float health = 200.0f, string rootName = "Turret")
    {
        using Scene template = new Scene();

        // Every version authored alike, as an edit of a template keeps its entities' ids.
        template.SeedIds(TemplateAuthoring);
        HealthManager manager = template.AddSystem<HealthManager>();
        EntityHandle root = template.CreateEntity(rootName);
        EntityHandle barrel = template.CreateEntity("Barrel");
        template.SetParent(barrel, root);
        manager.Add(root).Value = health;

        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        Assert.True(PrefabCapture.Capture(template, root, payload, SceneStreamEncoding.Binary)
            .IsOk);
        return payload.Bytes.ToArray();
    }

    private static Core.IO.MemoryStream StreamOver(byte[] bytes)
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        _ = stream.Write(bytes);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        return stream;
    }

    /// Reverting drops what was changed and keeps where it was PUT: an instance's placement
    /// and its position among its siblings are properties of the placing, not of the edit.
    [Fact]
    public void RevertingDropsOverridesAndKeepsThePlacement()
    {
        byte[] bytes = CapturePayload();

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle host = scene.CreateEntity("Host");
        EntityHandle spawned = PrefabSpawn.Spawn(scene, StreamOver(bytes), PrefabId, host);
        Guid rootId = scene.GetEntityId(spawned);

        Transform placed = new Transform { Position = new Float3(3, 4, 5) };
        scene.SetLocalTransform(spawned, placed);
        manager.Edit(spawned).Value = 1.0f;

        Assert.True(PrefabRebuild.Revert(scene, rootId, bytes));

        EntityHandle reverted = scene.FindEntity(rootId);
        Assert.True(reverted.IsAssigned, "it kept its id");
        Assert.Equal(200.0f, manager.Get(reverted).Value);
        Assert.Equal(3.0f, scene.GetLocalTransform(reverted).Position.X);
        Assert.Equal(host, scene.GetParent(reverted));
    }

    /// A template edit reaches an instance that was never customised.
    [Fact]
    public void ATemplateEditReachesAnUntouchedInstance()
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned =
            PrefabSpawn.Spawn(scene, StreamOver(CapturePayload()), PrefabId);
        Assert.Equal(200.0f, manager.Get(spawned).Value);

        // The template changes.
        byte[] edited = CapturePayload(500.0f);

        Assert.Equal(1u, PrefabRebuild.Rebuild(scene, PrefabId, edited));

        EntityHandle root = scene.FindEntityByName("Turret");
        Assert.True(root.IsAssigned);
        Assert.Equal(500.0f, manager.Get(root).Value);
    }

    /// And it does NOT reach what somebody deliberately changed. This is the whole bargain.
    [Fact]
    public void ATemplateEditDoesNotOverwriteAnOverride()
    {
        byte[] bytes = CapturePayload();

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle first = PrefabSpawn.Spawn(scene, StreamOver(bytes), PrefabId);
        EntityHandle second = PrefabSpawn.Spawn(scene, StreamOver(bytes), PrefabId);

        // One of them is customised.
        manager.Edit(first).Value = 42.0f;
        Guid firstId = scene.GetEntityId(first);
        Guid secondId = scene.GetEntityId(second);

        byte[] edited = CapturePayload(500.0f);

        Assert.Equal(2u, PrefabRebuild.Rebuild(scene, PrefabId, edited));

        Assert.Equal(42.0f, manager.Get(scene.FindEntity(firstId)).Value);
        Assert.Equal(500.0f, manager.Get(scene.FindEntity(secondId)).Value);
    }

    /// A rebuild keeps every instance's identity, so the rest of the scene does not have to
    /// be told that anything happened.
    [Fact]
    public void ARebuildKeepsTheInstancesIdentity()
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned =
            PrefabSpawn.Spawn(scene, StreamOver(CapturePayload()), PrefabId);
        Guid rootId = scene.GetEntityId(spawned);
        Guid barrelId = scene.GetEntityId(scene.GetFirstChild(spawned));

        _ = PrefabRebuild.Rebuild(scene, PrefabId, CapturePayload(500.0f));

        Assert.True(scene.FindEntity(rootId).IsAssigned, "the root kept its id");
        Assert.True(scene.FindEntity(barrelId).IsAssigned, "and so did the member");
    }

    /// A plain entity somebody parented under an instance SURVIVES a rebuild.
    ///
    /// It is not part of the template, and destroying a member destroys its whole subtree,
    /// so without rescuing it a template edit would silently eat the user's own content.
    [Fact]
    public void AUserEntityUnderAnInstanceSurvivesARebuild()
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned =
            PrefabSpawn.Spawn(scene, StreamOver(CapturePayload()), PrefabId);
        EntityHandle barrel = scene.GetFirstChild(spawned);

        // The user hangs something of their own off a member.
        EntityHandle attachment = scene.CreateEntity("Scope");
        scene.SetParent(attachment, barrel);
        Guid attachmentId = scene.GetEntityId(attachment);

        _ = PrefabRebuild.Rebuild(scene, PrefabId, CapturePayload(500.0f));

        EntityHandle survivor = scene.FindEntity(attachmentId);
        Assert.True(survivor.IsAssigned, "the user's entity was not eaten by the rebuild");
        Assert.Equal("Scope", scene.GetEntityName(survivor));

        // And it went back where it was, under the member rather than at the scene root.
        EntityHandle parent = scene.GetParent(survivor);
        Assert.True(parent.IsAssigned);
        Assert.Equal("Barrel", scene.GetEntityName(parent));
    }

    /// Rebuilding a prefab nothing instances is a no op rather than a walk over the scene.
    [Fact]
    public void RebuildingAnUninstancedPrefabChangesNothing()
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        _ = PrefabSpawn.Spawn(scene, StreamOver(CapturePayload()), PrefabId);

        Guid other = new Guid(0x1234, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

        Assert.Equal(0u, PrefabRebuild.Rebuild(scene, other, CapturePayload(500.0f)));
        Assert.True(scene.FindEntityByName("Turret").IsAssigned, "the scene is untouched");
    }

    /// Reverting something that is not an instance says so rather than doing damage.
    [Fact]
    public void RevertingSomethingThatIsNotAnInstanceIsRefused()
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle plain = scene.CreateEntity("Plain");

        Assert.False(PrefabRebuild.Revert(scene, scene.GetEntityId(plain), []));
        Assert.False(PrefabRebuild.Revert(scene, Guid.Empty, []));
        Assert.True(scene.FindEntityByName("Plain").IsAssigned);
    }
}
