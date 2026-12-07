using Diligent.Core;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// The TEXT encoding, which is what a source scene is actually stored in.
///
/// Binary and text are the same serialization path, so most behaviour is proven once in
/// binary. What has to be proven here is the half that differs: records live in their own
/// element scopes, and a record whose code is absent is captured as raw markup and written
/// back out as markup.
public class SceneTextRoundTripTests
{
    private static string WriteText(Scene scene)
    {
        XmlSerializer serializer = new XmlSerializer();
        SceneSerializer.SerializeScene(serializer, scene, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Text);
        Assert.True(serializer.IsOk);
        return serializer.GetOutput();
    }

    private static void ReadText(string text, Scene target)
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(text));
        XmlSerializer reader = new XmlSerializer(document);
        SceneSerializer.SerializeScene(reader, target, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Text);
    }

    [Fact]
    public void AWholeSceneSurvivesATextRoundTrip()
    {
        using Scene source = new Scene();
        source.SetName("world");
        HealthManager sourceManager = source.AddSystem<HealthManager>();
        WorldSystem sourceWorld = source.AddSystem<WorldSystem>();
        sourceWorld.Block.Gravity = -3.5f;

        EntityHandle player = source.CreateEntity("Player");
        EntityHandle weapon = source.CreateEntity("Weapon");
        source.SetParent(weapon, player);
        sourceManager.Add(player).Value = 55.0f;

        string text = WriteText(source);

        using Scene target = new Scene();
        HealthManager manager = target.AddSystem<HealthManager>();
        WorldSystem world = target.AddSystem<WorldSystem>();
        ReadText(text, target);

        Assert.Equal("world", target.Name);
        Assert.Equal(2u, target.EntityCount);
        Assert.True(target.FindEntityByPath("Player/Weapon").IsAssigned);
        Assert.Equal(55.0f, manager.Get(target.FindEntityByName("Player")).Value);
        Assert.Equal(-3.5f, world.Block.Gravity);
    }

    /// The record for an absent manager is captured as RAW MARKUP and written back
    /// untouched, then becomes a real component once its manager arrives. The text path
    /// has to re-parse the fragment, which the binary path does not, so it is worth its
    /// own walk.
    [Fact]
    public void AnAbsentManagersRecordSurvivesTheTextPathAndResolvesLater()
    {
        using Scene source = new Scene();
        HealthManager sourceManager = source.AddSystem<HealthManager>();
        EntityHandle entity = source.CreateEntity("Player");
        sourceManager.Add(entity).Value = 42.0f;

        string text = WriteText(source);

        // A build WITHOUT the manager: the record has nowhere to go.
        using Scene bare = new Scene();
        ReadText(text, bare);
        Assert.Equal(1, bare.UnresolvedComponents.Length);
        Assert.True(bare.UnresolvedComponents[0].Text, "captured as text");

        // The manager arrives, as a plugin loading would bring it.
        HealthManager manager = bare.AddSystem<HealthManager>();
        SceneResolve.ResolveUnresolvedComponents(bare, manager);

        Assert.True(bare.UnresolvedComponents.IsEmpty, "the record was consumed");
        Assert.Equal(1u, manager.Count);
        Assert.Equal(42.0f, manager.Get(bare.FindEntityByName("Player")).Value);
    }

    /// The same for a settings block, resolved through ResolveAllUnresolvedRecords rather
    /// than by naming the system.
    [Fact]
    public void AbsentSettingsSurviveTheTextPathAndResolveLater()
    {
        using Scene source = new Scene();
        _ = source.AddSystem<HealthManager>();
        WorldSystem sourceWorld = source.AddSystem<WorldSystem>();
        sourceWorld.Block.Gravity = -1.25f;
        sourceWorld.Block.Wind = new Float3(4, 5, 6);

        string text = WriteText(source);

        using Scene bare = new Scene();
        _ = bare.AddSystem<HealthManager>();
        ReadText(text, bare);
        Assert.Equal(1, bare.UnresolvedSettingsRecords.Length);

        WorldSystem world = bare.AddSystem<WorldSystem>();
        SceneResolve.ResolveAllUnresolvedRecords(bare);

        Assert.True(bare.UnresolvedSettingsRecords.IsEmpty);
        Assert.Equal(-1.25f, world.Block.Gravity);
        Assert.Equal(5.0f, world.Block.Wind.Y);
    }

    /// A record whose ENTITY is gone resolves to nothing rather than attaching itself to
    /// whatever now holds that slot.
    [Fact]
    public void ARecordWhoseEntityIsGoneIsDroppedOnResolve()
    {
        using Scene source = new Scene();
        HealthManager sourceManager = source.AddSystem<HealthManager>();
        sourceManager.Add(source.CreateEntity("Doomed")).Value = 9.0f;

        string text = WriteText(source);

        using Scene bare = new Scene();
        ReadText(text, bare);
        Assert.Equal(1, bare.UnresolvedComponents.Length);

        bare.DestroyEntity(bare.FindEntityByName("Doomed"));

        HealthManager manager = bare.AddSystem<HealthManager>();
        SceneResolve.ResolveUnresolvedComponents(bare, manager);

        Assert.True(bare.UnresolvedComponents.IsEmpty, "taken and discarded, not left to rot");
        Assert.Equal(0u, manager.Count);
    }
}
