using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.Core;
using Diligent.Render.Pipeline;
using Diligent.VFS;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Render.Tests;

/// The settings profile page: its preview takes the profile's values, on its built-in scene or on a
/// project scene that takes a profile, and the scene each profile is previewed on is remembered.
/// Then the page from the preview pages' markup over a profile in a project, with no host (so no
/// preview): its rows the values' (the scene's own fields left out), an edit one undo step, and
/// Discard Changes taking every edit back.
public class SettingsProfilePageTests
{
    [Fact]
    public void TheProfilePagesPreviewTakesTheProfilesValues()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("profile.preview");
        EnvironmentSystem env = scene.AddSystem<EnvironmentSystem>();
        PostProcessSystem post = scene.AddSystem<PostProcessSystem>();
        Guid kept = Guid.NewGuid();
        env.Environment.Profile.SetId(kept);

        EnvironmentProfileAsset environment = new EnvironmentProfileAsset();
        environment.Values.Turbidity = 7.0f;
        environment.Values.ShadowDistance = 45.0f;
        Assert.True(ProfilePreview.ApplyToScene(environment, scene, null));
        Assert.True(Near(env.Environment.Turbidity, 7.0f));
        Assert.True(Near(env.Environment.ShadowDistance, 45.0f));
        Assert.Equal(SettingsSource.Scene, env.Environment.Source);
        Assert.Equal(kept, env.Environment.Profile.Id);

        PostProcessProfileAsset look = new PostProcessProfileAsset();
        look.Values.ExposureEV = 1.25f;
        Assert.True(ProfilePreview.ApplyToScene(look, scene, null));
        Assert.True(Near(post.Post.ExposureEV, 1.25f));

        using Diligent.Scenes.Scene empty = new Diligent.Scenes.Scene("empty");
        Assert.False(ProfilePreview.ApplyToScene(look, empty, null), "no block to take them");
    }

    /// A preview scene's block sourced from a profile shows the edited profile's values: the preview
    /// switches it to its own fields first, so the values written there are in effect.
    [Fact]
    public void APreviewSceneWhoseBlockUsesAProfileShowsTheEditedValues()
    {
        using Diligent.Scenes.Scene scene =
            new Diligent.Scenes.Scene("profile.preview.sourced");
        EnvironmentSystem env = scene.AddSystem<EnvironmentSystem>();
        env.UseSettingsProfile(Guid.NewGuid());
        Assert.Equal(SettingsSource.Profile, env.Environment.Source);

        EnvironmentProfileAsset environment = new EnvironmentProfileAsset();
        environment.Values.Turbidity = 6.5f;
        Assert.True(ProfilePreview.PreviewInScene(environment, scene, null));
        Assert.Equal(SettingsSource.Scene, env.Environment.Source);
        Assert.True(Near(env.Effective.Turbidity, 6.5f));
    }

    /// The scene each profile is previewed on is remembered per profile, and survives the store's
    /// file.
    [Fact]
    public void TheProfilesPreviewSceneIsRememberedPerProfile()
    {
        RenderEditorSerializables.Register();
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();
        Guid level = Guid.NewGuid();

        SettingsStore store = new SettingsStore();
        Assert.Null(store.Find<ProfilePreviewSettings>());

        ProfilePreviewSettings section = store.Section<ProfilePreviewSettings>();
        section.Set(first, level);
        section.Set(second, level);

        // Back to the built-in scene, updated in place.
        section.Set(second, Guid.Empty);
        Assert.Equal(2, section.Prefs.Count);
        Assert.Equal(level, section.SceneFor(first));
        Assert.Equal(Guid.Empty, section.SceneFor(second));
        Assert.Equal(Guid.Empty, section.SceneFor(Guid.NewGuid()));

        MemoryStream buffer = new MemoryStream();
        Assert.True(store.Save(buffer, XmlSerializerFactory()).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, XmlSerializerFactory()).IsOk);

        ProfilePreviewSettings? read = loaded.Find<ProfilePreviewSettings>();
        Assert.NotNull(read);
        Assert.Equal(2, read.Prefs.Count);
        Assert.Equal(level, read.SceneFor(first));
        Assert.Equal(Guid.Empty, read.SceneFor(second));
    }

    [Fact]
    public void ItsRowsAreTheValuesTheScenesOwnFieldsLeftOut()
    {
        using Bed bed = new Bed("scratch_profile_page_rows");

        // Found along the base chain.
        Assert.NotNull(bed.Context.Pages.FindFactory(typeof(EnvironmentProfileAsset)));

        SettingsProfilePage page = bed.Open();
        Assert.False(page.LoadFailed);

        IPropertySource? rows = page.Rows;
        Assert.NotNull(rows);
        Assert.Equal(1, rows.ObjectCount);
        Assert.True(HasRow(rows, "Turbidity"));
        Assert.False(HasRow(rows, "Source"), "a scene's, not a profile's");
        Assert.False(HasRow(rows, "Profile"));
        Assert.True(System.Math.Abs(FloatOf(rows, "Turbidity") - 3.0) < 1e-5);
        Assert.Equal(Guid.Empty, page.PreviewSceneId);

        // Notices, the values, facts (no field rows).
        Assert.Equal(3, page.Sections.SectionCount);

        // The bar names the kind by the asset type's display name, each profile declaring its own.
        Assert.Equal("Environment Profile", DisplayNameOf(typeof(EnvironmentProfileAsset)));
        Assert.Equal("Post Process Profile", DisplayNameOf(typeof(PostProcessProfileAsset)));
        page.OnClose();
    }

    [Fact]
    public void AnEditIsOneUndoStepDiscardChangesTakesEveryEditBack()
    {
        using Bed bed = new Bed("scratch_profile_page_edits");
        SettingsProfilePage page = bed.Open();
        IPropertySource rows = page.Rows!;

        page.EditValue("Turbidity", new PropertyWrite(new Variant(5.0)));
        Assert.True(page.IsDirty);
        Assert.True(System.Math.Abs(FloatOf(rows, "Turbidity") - 5.0) < 1e-5);
        page.Commands.Undo();
        Assert.True(System.Math.Abs(FloatOf(rows, "Turbidity") - 3.0) < 1e-5);

        page.EditValue("Turbidity", new PropertyWrite(new Variant(6.0)));
        page.EditValue("Turbidity", new PropertyWrite(new Variant(7.0)));
        Assert.True(page.DiscardChanges());
        Assert.False(page.IsDirty);
        Assert.True(System.Math.Abs(FloatOf(rows, "Turbidity") - 3.0) < 1e-5);
        page.OnClose();
    }

    /// A Render Quality opens on the same page: its rows are the level's fields, an edit is one undo
    /// step, and the preview is drawn at the level rather than a scene's block taking it.
    [Fact]
    public void ARenderQualitysRowsAreTheLevelsAndItsPreviewIsDrawnAtIt()
    {
        using Bed bed = new Bed("scratch_profile_page_quality");
        Instance? phone = bed.Project.SourceDb.RootGroup.CreateInstance("Phone",
            typeof(RenderQualityAsset).FullName!);
        Assert.NotNull(phone);

        RenderQualityAsset level = new RenderQualityAsset();
        level.Values.Label = "Low";
        level.Values.MsaaSamples = 1;
        Assert.True(phone.WriteObject(level).IsOk);

        // The page factory takes it: profiles and quality levels share a base the registry matches.
        Assert.True(typeof(RenderQualityAsset).IsSubclassOf(typeof(PreviewedSettingsAsset)));
        Assert.True(typeof(EnvironmentProfileAsset).IsSubclassOf(typeof(PreviewedSettingsAsset)));
        Assert.NotNull(bed.Context.Pages.FindFactory(typeof(RenderQualityAsset)));

        SettingsProfilePage page = bed.Open(phone);
        Assert.False(page.LoadFailed);
        Assert.True(page.PreviewsQualityLevel);

        IPropertySource? rows = page.Rows;
        Assert.NotNull(rows);
        Assert.True(HasRow(rows, "Label"));
        Assert.True(HasRow(rows, "MsaaSamples"));
        Assert.True(HasRow(rows, "AmbientOcclusion"));
        Assert.True(HasRow(rows, "EnvironmentResolution"));
        Assert.Equal(1, IntOf(rows, "MsaaSamples"));

        // An edit is one undo step.
        page.EditValue("MsaaSamples", new PropertyWrite(new Variant((long)4)));
        Assert.Equal(4, IntOf(rows, "MsaaSamples"));
        Assert.True(page.IsDirty);
        page.Commands.Undo();
        Assert.Equal(1, IntOf(rows, "MsaaSamples"));
        page.OnClose();

        SettingsProfilePage profile = bed.Open();
        Assert.False(profile.PreviewsQualityLevel, "a profile previews in its scene's block");
        profile.OnClose();
    }

    /// A scene's save wrote the profile: the page reads it again, its undo let go.
    [Fact]
    public void AScenesSaveWritingTheProfileHasThePageReadItAgain()
    {
        using Bed bed = new Bed("scratch_profile_page_outside");
        SettingsProfilePage page = bed.Open();
        page.EditValue("Turbidity", new PropertyWrite(new Variant(5.0)));

        EnvironmentProfileAsset written = new EnvironmentProfileAsset();
        written.Values.Turbidity = 9.0f;
        Assert.True(bed.Dusk.WriteObject(written).IsOk);

        page.OnAssetExternallyModified();
        Assert.True(System.Math.Abs(FloatOf(page.Rows!, "Turbidity") - 9.0) < 1e-5);
        Assert.False(page.IsDirty);
        Assert.False(page.Commands.CanUndo);
        page.OnClose();
    }

    /// A gesture's previews reach the preview as they go, and so does its cancel.
    [Fact]
    public void AGesturesPreviewsReachThePreviewAsTheyGoAndItsCancel()
    {
        using Bed bed = new Bed("scratch_profile_page_gesture");
        SettingsProfilePage page = bed.Open();
        IPropertySource rows = page.Rows!;
        int before = page.PreviewsApplied;

        // As a slider's drag: written in place as it goes, the preview given each value.
        rows.BeginEdit("Turbidity");
        rows.PreviewEdit("Turbidity", new PropertyWrite(new Variant(4.0)));
        Assert.Equal(before + 1, page.PreviewsApplied);
        Assert.True(System.Math.Abs(FloatOf(rows, "Turbidity") - 4.0) < 1e-5);
        rows.PreviewEdit("Turbidity", new PropertyWrite(new Variant(5.0)));
        Assert.Equal(before + 2, page.PreviewsApplied);
        Assert.False(page.Commands.CanUndo, "no step while it goes");

        rows.CancelEdit("Turbidity");
        Assert.Equal(before + 3, page.PreviewsApplied);
        Assert.True(System.Math.Abs(FloatOf(rows, "Turbidity") - 3.0) < 1e-5);
        page.OnClose();
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-5f;

    /// The display name an asset type declares.
    private static string DisplayNameOf(Type type)
    {
        DisplayNameAttribute? named = System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<DisplayNameAttribute>(type);
        Assert.NotNull(named);
        return named.Name;
    }

    private static bool HasRow(IPropertySource rows, string name)
    {
        List<PropertyInfo> top = [];
        rows.GetProperties(string.Empty, top);
        foreach (PropertyInfo info in top)
        {
            if (info.Name == name)
            {
                return true;
            }
        }

        return false;
    }

    private static double FloatOf(IPropertySource rows, string path) =>
        rows.GetValue(path, 0).AsFloat;

    private static long IntOf(IPropertySource rows, string path) =>
        rows.GetValue(path, 0).AsInt;

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A project holding an environment profile ("Dusk") and its editor settings.
    ///
    /// EACH CASE TAKES ITS OWN FOLDER, where the Beef's suite shared one name: xunit runs the cases
    /// of a class in parallel, and two beds in one folder would be one project.
    private sealed class Bed : IDisposable
    {
        private readonly SettingsStore m_store = new SettingsStore();

        internal Bed(string folder)
        {
            // The asset's types and the preferences' section.
            SettingsProfileEditor.Register(Context, Services);

            Dir = CorePath.Join(FileSystem.CurrentDirectory, folder);
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);
            Context.ProjectEditorSettings = m_store;

            Instance? dusk = Project.SourceDb.RootGroup.CreateInstance("Dusk",
                typeof(EnvironmentProfileAsset).FullName!);
            Assert.NotNull(dusk);
            Dusk = dusk;

            EnvironmentProfileAsset asset = new EnvironmentProfileAsset();
            asset.Values.Turbidity = 3.0f;
            Assert.True(Dusk.WriteObject(asset).IsOk);
        }

        internal string Dir { get; }

        internal EditorProject Project { get; }

        /// What the registered factories make pages with: the markup.
        internal AssetPageServicesSource Services { get; } =
            new AssetPageServicesSource(() => new AssetPageServices { LoadMarkup = LoadMarkup });

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Dusk { get; }

        /// The page over `instance`, the profile by default; the caller closes it.
        internal SettingsProfilePage Open(Instance? instance = null) =>
            new SettingsProfilePage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance ?? Dusk);

        public void Dispose()
        {
            Context.ProjectEditorSettings = null;
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
