using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.Render;
using Diligent.Render.Pipeline;
using Diligent.Scenes;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Scene.Tests;

/// Scene settings from a profile: while a block's source is a profile, an edit of a value field
/// lands in the profile (the block's own fields stay the scene's) and undoes; Copy Into Scene and a
/// source switch are one undo step each; Make Profile writes a profile asset from the block's
/// values and switches to it; a profile-mode edit is queued for the save flow and written to the
/// asset; the settings source reads a value where the block's values are now and writes it there; a
/// scene is framed by its bounds.
public class SettingsProfileTests
{
    [Fact]
    public void AValueEditLandsInTheProfileAndTheBlocksOwnFieldsInTheScene()
    {
        using ProfiledScene s = new ProfiledScene();
        List<Guid> edited = [];
        s.Edit.OnSettingsProfileEdited = (type, profile) => edited.Add(profile);

        Type env = typeof(EnvironmentSettings);
        s.Edit.SetSceneSettingProperty(env, "AmbientIntensity", 0.7f);
        Assert.True(Near(s.Profile.Values.AmbientIntensity, 0.7f));
        Assert.True(Near(s.Env.Environment.AmbientIntensity, 0.25f));
        Assert.Equal(s.Id, Assert.Single(edited));

        // An enum goes the same way (the Beef wrote its raw integer; the port writes the enum's own
        // value).
        s.Edit.SetSceneSettingProperty(env, "SkyMode", SkyMode.Analytic);
        Assert.Equal(SkyMode.Analytic, s.Profile.Values.SkyMode);

        s.Commands.Undo();
        s.Commands.Undo();
        Assert.True(Near(s.Profile.Values.AmbientIntensity, 0.9f));
        Assert.NotEqual(SkyMode.Analytic, s.Profile.Values.SkyMode);
        Assert.Equal(4, edited.Count);

        // The source is the scene's ([SceneOnly]): switching it edits the block, and after it an
        // edit lands in the scene's own values.
        s.Edit.SetSceneSettingProperty(env, "Source", SettingsSource.Scene);
        Assert.Equal(SettingsSource.Scene, s.Env.Environment.Source);
        s.Edit.SetSceneSettingProperty(env, "AmbientIntensity", 0.4f);
        Assert.True(Near(s.Env.Environment.AmbientIntensity, 0.4f));
        Assert.True(Near(s.Profile.Values.AmbientIntensity, 0.9f));
        Assert.Equal(4, edited.Count);
        s.Commands.Undo();
        s.Commands.Undo();
        Assert.Equal(SettingsSource.Profile, s.Env.Environment.Source);
        Assert.True(Near(s.Env.Environment.AmbientIntensity, 0.25f));
    }

    [Fact]
    public void CopyIntoSceneAndASourceSwitchAreOneUndoStepEach()
    {
        using ProfiledScene s = new ProfiledScene();
        s.Profile.Values.Turbidity = 6.0f;

        Type env = typeof(EnvironmentSettings);
        Assert.True(s.Edit.MutateSceneSettings(env,
            system => system.CopySettingsProfileIntoScene()));
        Assert.Equal(SettingsSource.Scene, s.Env.Environment.Source);
        Assert.True(Near(s.Env.Environment.AmbientIntensity, 0.9f));
        Assert.True(Near(s.Env.Environment.Turbidity, 6.0f));
        Assert.Equal(s.Id, s.Env.Environment.Profile.Id);
        s.Commands.Undo();
        Assert.Equal(SettingsSource.Profile, s.Env.Environment.Source);
        Assert.True(Near(s.Env.Environment.AmbientIntensity, 0.25f));

        Guid other = Guid.NewGuid();
        Assert.True(s.Edit.MutateSceneSettings(env, system => system.UseSettingsProfile(other)));
        Assert.Equal(other, s.Env.Environment.Profile.Id);
        s.Commands.Undo();
        Assert.Equal(s.Id, s.Env.Environment.Profile.Id);
    }

    [Fact]
    public void MakeProfileWritesTheValuesAndSwitchesAndAnEditReachesTheAsset()
    {
        RenderPipeline.RegisterAll();

        string dir = CorePath.Join(FileSystem.CurrentDirectory,
            "scratch_editor_settings_profiles");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            EditorContext context = new EditorContext();
            context.SetProject(project);
            RenderCreators.Register(context.Creators);

            // The join the app wires from its builders: the environment profile's asset.
            context.SourceAssetTypesOf = (product, outAssets) =>
            {
                if (product == typeof(EnvironmentProfile))
                {
                    outAssets.Add(typeof(EnvironmentProfileAsset));
                }
            };

            using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("Level");
            EnvironmentSystem env = scene.AddSystem<EnvironmentSystem>();
            env.Environment.AmbientIntensity = 0.3f;
            env.Environment.Turbidity = 5.0f;

            EditorCommandStack commands = new EditorCommandStack();
            SceneEditContext edit = new SceneEditContext(scene, commands);

            Instance? made = SettingsProfiles.Make(context, edit, typeof(EnvironmentSettings),
                "Level Environment");
            Assert.NotNull(made);
            Assert.Equal("Profiles/Level Environment", made.GetPath());

            Guid id = made.Id;
            {
                EnvironmentProfileAsset? asset = made.ReadObject() as EnvironmentProfileAsset;
                Assert.NotNull(asset);
                Assert.True(Near(asset.Values.AmbientIntensity, 0.3f));
                Assert.True(Near(asset.Values.Turbidity, 5.0f));
                Assert.Equal(SettingsSource.Scene, asset.Values.Source);
            }

            Assert.Equal(SettingsSource.Profile, env.Environment.Source);
            Assert.Equal(id, env.Environment.Profile.Id);
            commands.Undo();
            Assert.Equal(SettingsSource.Scene, env.Environment.Source);
            commands.Redo();

            // The profile loaded (here by hand; the editor binds the cooked product): an edit in
            // profile mode is queued and the save flow writes it to the asset.
            EnvironmentProfile product = new EnvironmentProfile();
            env.Environment.CopyTo(product.Values);
            env.Environment.Profile.SetDirect(product);
            edit.OnSettingsProfileEdited = (type, profile) =>
            {
                SceneSystem? system = edit.FindSystemBySettingsType(type);
                if (system != null)
                {
                    SettingsProfiles.QueueEdit(context, commands, system, profile);
                }
            };

            edit.SetSceneSettingProperty(typeof(EnvironmentSettings), "Turbidity", 8.0f);
            Assert.True(Near(product.Values.Turbidity, 8.0f));
            Assert.True(context.HasPendingAssetEdits(commands),
                "the edit is the page's whose history holds it");
            Assert.True(context.DrainAssetEdits(project.SourceDb, commands).IsOk);
            {
                EnvironmentProfileAsset? asset =
                    project.SourceDb.GetInstance(id)!.ReadObject() as EnvironmentProfileAsset;
                Assert.NotNull(asset);
                Assert.True(Near(asset.Values.Turbidity, 8.0f));
                Assert.True(Near(asset.Values.AmbientIntensity, 0.3f));
            }

            context.SetProject(null);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void TheSettingsSourceReadsAValueWhereTheBlocksValuesAreNowAndWritesItThere()
    {
        using ProfiledScene s = new ProfiledScene();
        s.Env.Environment.Turbidity = 3.0f;
        s.Profile.Values.Turbidity = 9.0f;

        List<Guid> edited = [];
        s.Edit.OnSettingsProfileEdited = (type, profile) => edited.Add(profile);

        SceneSettingsSource source = new SceneSettingsSource(s.Edit, typeof(EnvironmentSettings));

        // Using the profile: a value field reads the profile's; the source (scene only) the
        // block's.
        Assert.True(System.Math.Abs(source.GetValue("Turbidity", 0).AsFloat - 9.0) < 1e-5);
        Assert.Equal((long)SettingsSource.Profile, source.GetValue("Source", 0).AsInt);
        source.BeginEdit("Turbidity");
        source.CommitEdit("Turbidity", new PropertyWrite(new Variant(4.0)));
        Assert.True(Near(s.Profile.Values.Turbidity, 4.0f));
        Assert.True(Near(s.Env.Environment.Turbidity, 3.0f));
        Assert.Equal(s.Id, Assert.Single(edited));

        // The source switched: the next refresh follows the block's own values.
        s.Edit.SetSceneSettingProperty(typeof(EnvironmentSettings), "Source",
            SettingsSource.Scene);
        source.Refresh();
        Assert.True(System.Math.Abs(source.GetValue("Turbidity", 0).AsFloat - 3.0) < 1e-5);
        source.BeginEdit("Turbidity");
        source.CommitEdit("Turbidity", new PropertyWrite(new Variant(4.0)));
        Assert.True(Near(s.Env.Environment.Turbidity, 4.0f));
        Assert.True(Near(s.Profile.Values.Turbidity, 4.0f), "the profile's own edit only");
        Assert.Single(edited);
        source.Detach();
    }

    /// The preview frames a loaded scene by the bounds of everything in it, merged; a scene with
    /// nothing measured has none.
    [Fact]
    public void ASceneIsFramedByWhatItsSystemsMeasure()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("bounds");
        Assert.False(SceneLoading.SceneWorldBounds(scene, out _));

        BoxMeasure measure = scene.AddSystem<BoxMeasure>();
        measure.First = scene.CreateEntity("A");
        measure.Second = scene.CreateEntity("B");
        _ = scene.CreateEntity("Unmeasured");

        Assert.True(SceneLoading.SceneWorldBounds(scene, out AABB bounds));
        Assert.True(Near(bounds.Min.X, 0.0f));
        Assert.True(Near(bounds.Min.Y, -2.0f));
        Assert.True(Near(bounds.Min.Z, 0.0f));
        Assert.True(Near(bounds.Max.X, 5.0f));
        Assert.True(Near(bounds.Max.Y, 1.0f));
        Assert.True(Near(bounds.Max.Z, 3.0f));
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-5f;

    /// Measures two entities as fixed boxes: what the render and physics domains answer.
    private sealed class BoxMeasure : SceneSystem, ISceneEntityBounds
    {
        public EntityHandle First = EntityHandle.Invalid;
        public EntityHandle Second = EntityHandle.Invalid;

        public override ISceneEntityBounds AsEntityBounds => this;

        public bool EntityBounds(Diligent.Scenes.Scene scene, EntityHandle entity,
            out AABB outBounds)
        {
            outBounds = new AABB();
            if (entity == First)
            {
                outBounds = new AABB(new Float3(0.0f, 0.0f, 0.0f), new Float3(1.0f, 1.0f, 1.0f));
            }
            else if (entity == Second)
            {
                outBounds = new AABB(new Float3(4.0f, -2.0f, 0.0f), new Float3(5.0f, 0.0f, 3.0f));
            }
            else
            {
                return false;
            }

            return true;
        }
    }

    /// A scene whose environment uses `Profile`, a loaded product under `Id`.
    private sealed class ProfiledScene : IDisposable
    {
        internal ProfiledScene()
        {
            Scene = new Diligent.Scenes.Scene("Level");
            Env = Scene.AddSystem<EnvironmentSystem>();
            Env.Environment.AmbientIntensity = 0.25f;
            Profile.Values.AmbientIntensity = 0.9f;
            Env.Environment.Source = SettingsSource.Profile;
            Env.Environment.Profile.SetId(Id);
            Env.Environment.Profile.SetDirect(Profile);
            Edit = new SceneEditContext(Scene, Commands);
        }

        public Diligent.Scenes.Scene Scene { get; }

        public EnvironmentSystem Env { get; }

        public EnvironmentProfile Profile { get; } = new EnvironmentProfile();

        public EditorCommandStack Commands { get; } = new EditorCommandStack();

        public SceneEditContext Edit { get; }

        public Guid Id { get; } = Guid.NewGuid();

        public void Dispose() => Scene.Dispose();
    }
}
