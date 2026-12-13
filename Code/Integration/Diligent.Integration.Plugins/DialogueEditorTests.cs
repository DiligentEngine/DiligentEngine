using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.DefaultApp;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Pipeline.Core;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Shell;
using Dialogue;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Integration.Plugins;

/// The dialogue plugin's Editor part in an editor session. Opening a project that enables the
/// plugin adds the dialogue file's, the cast's and the dialogue assets' pages; a cast opens in its
/// page, its speakers a list by id beside the chosen one's rows, where a speaker is added, undone,
/// found and removed, a dialogue assets list opens in its, and a dialogue file opens in the text
/// page with its problems as the cook finds them and its conversations in the outline; closing the
/// project removes the pages again.
[Collection("ProcessPlugins")]
public class DialogueEditorTests
{
    [Fact]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A page reads its asset's fields by reflection; the editor is never trimmed.")]
    public void ADialogueFileTheCastAndTheDialogueAssetsOpenInTheirPagesWhichLeaveWithThePlugin()
    {
        PluginParts.Link();
        EditorAppSerializables.RegisterEditorProjectSettingsTypes();

        string dir = Diligent.Core.IO.Path.Join(System.IO.Directory.GetCurrentDirectory(),
            "scratch_plugins_dialogue_editor");
        _ = RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "Dialogue Pages").IsOk);
            using (EditorProject project = EditorProject.Open(dir)!)
            {
                Assert.NotNull(project);
                EnabledPlugin entry = new EnabledPlugin { Id = "dialogue" };
                project.Settings.Plugins.Add(entry);
                Assert.True(project.SaveSettings().IsOk);
            }

            using HostOnly host = new HostOnly();
            using DefaultApplication embedded = new DefaultApplication();

            // The host's order: configured, the context started, then the application.
            embedded.Configure(host);
            host.Subsystems.Startup();
            embedded.OnStartup(host);

            EditorContext context = new EditorContext();
            BuilderRegistry builders = new BuilderRegistry();
            using EditorCookService cook = new EditorCookService();
            ThumbnailService thumbnails = new ThumbnailService();

            // Pages with no window: enough to make and close them.
            AssetPageServicesSource pageServices = new AssetPageServicesSource();
            EditorSessionServices services = new EditorSessionServices
            {
                Context = context,
                Cook = cook,
                Builders = builders,
                Thumbnails = thumbnails,
                PageServices = pageServices,
            };

            using (EditorSession session = new EditorSession(services))
            {
                session.SetEmbedded(host, embedded);
                Assert.True(session.Open(dir));
                Assert.True((context.Plugins != null) && context.Plugins!.IsLoaded("dialogue"));
                Assert.NotNull(context.Pages.FindFactory(typeof(DialogueCastAsset)));
                Assert.NotNull(context.Pages.FindFactory(typeof(DialogueAssetListAsset)));

                Group root = context.Project!.SourceDb.RootGroup;
                Instance cast = root.CreateInstance("Cast",
                    typeof(DialogueCastAsset).FullName!)!;
                Instance list = root.CreateInstance("Staging",
                    typeof(DialogueAssetListAsset).FullName!)!;
                Assert.NotNull(cast);
                Assert.NotNull(list);
                {
                    DialogueCastAsset castAsset = new DialogueCastAsset();
                    castAsset.Speakers.Add(new DialogueSpeaker { Id = "keeper" });
                    Assert.True(cast.WriteObject(castAsset).IsOk);
                    Assert.True(list.WriteObject(new DialogueAssetListAsset()).IsOk);
                }

                EditorPage? castPage = context.OpenPage(cast);
                Assert.NotNull(castPage);
                Assert.Equal("Cast", castPage!.Title);

                // The dialogue's factory made it.
                DialogueCastPage? speakers = castPage as DialogueCastPage;
                Assert.NotNull(speakers);
                Assert.Equal("keeper", speakers!.List());
                Assert.Equal(0, speakers.Chosen);
                speakers.Add();
                Assert.Equal("keeper\nspeaker", speakers.List());
                Assert.Equal(1, speakers.Chosen);
                Assert.True(castPage.IsDirty);
                DialogueSpeaker added = ((DialogueCastAsset)speakers.AssetObject!).Speakers[1];
                Assert.True((added.Moods.Count == 1) && (added.Moods[0].Name == "neutral"),
                    "a default mood");
                castPage.Commands.Undo();
                Assert.Equal("keeper", speakers.List());
                Assert.Equal(0, speakers.Chosen);
                speakers.Add();
                speakers.Add();
                Assert.Equal("keeper\nspeaker\nspeaker_2", speakers.List());
                speakers.Search(" _2 ");
                Assert.Equal("speaker_2", speakers.List());
                speakers.Search(string.Empty);
                speakers.Choose(1);
                Assert.True(speakers.RemoveChosen());
                Assert.Equal("keeper\nspeaker_2", speakers.List());
                speakers.Choose(-1);
                Assert.False(speakers.RemoveChosen(), "none chosen");

                // The chosen speaker's rows edit it, one undo step, and the list shows its new
                // name.
                speakers.Choose(1);
                FieldPropertySource? rows = speakers.ItemRows as FieldPropertySource;
                Assert.NotNull(rows);
                rows!.BeginEdit("ShownName");
                rows.CommitEdit("ShownName", new PropertyWrite(new Variant("Aide")));
                Assert.Equal("Aide",
                    ((DialogueCastAsset)speakers.AssetObject!).Speakers[1].ShownName);
                Assert.Equal("keeper\nspeaker_2   Aide", speakers.List());
                castPage.Commands.Undo();
                Assert.Equal(string.Empty,
                    ((DialogueCastAsset)speakers.AssetObject!).Speakers[1].ShownName);
                Assert.Equal("keeper\nspeaker_2", speakers.List());

                EditorPage? listPage = context.OpenPage(list);
                Assert.NotNull(listPage);
                Assert.Equal("Staging", listPage!.Title);
                DialogueAssetsPage? entries = listPage as DialogueAssetsPage;
                Assert.True((entries != null) && (entries!.Chosen == -1),
                    "an empty list chooses none");
                entries!.Add();
                entries.Add();
                Assert.Equal("asset\nasset_2", entries.List());
                Assert.Equal(2, context.OpenPages.Count);

                // A dialogue file opens in the text page: its problems as the cook finds them, at
                // their lines, and its conversations in the outline. (With no window the page has
                // no code editor to type in; typing and its checks are the code pages' own.)
                Assert.NotNull(context.Pages.FindFactory(typeof(DialogueAsset)));
                Instance file = WriteDialogue(context, root, "Gate", "Dialogue/Gate.dialogue",
                    "conversation gate\n"
                    + "@ keeper: Who goes there?\n"
                    + "conversation lane\n"
                    + "@ stranger: Me.\n", cast.Id);

                DialogueTextPage? textPage = context.OpenPage(file) as DialogueTextPage;
                Assert.NotNull(textPage);
                Assert.True(textPage!.SourceRead);
                Assert.Equal("gate\nlane\n", textPage.Outline());
                Assert.Equal(1u, textPage.ConversationLine(0));
                Assert.Equal(3u, textPage.ConversationLine(1));
                Assert.Single(textPage.Found);

                // The fourth line, from 0.
                Assert.Equal(3u, textPage.Found[0].Line);
                Assert.Equal(CodeSeverity.Error, textPage.Found[0].Severity);
                Assert.Contains("no speaker `stranger`", textPage.Found[0].Message);
                Assert.Equal(3, context.OpenPages.Count);

                // Preview plays the text as it reads, here in a plain run and scene (the editor
                // plays it in the open scene page's Simulate); text with errors does not play.
                using RunBase run = new RunBase("preview");
                using Scene scene = new Scene("preview");
                scene.SetRun(run);
                Assert.False(textPage.PlayPreview(scene, run), "`stranger` is no speaker");
                Assert.False(textPage.IsPreviewing);

                Instance talk = WriteDialogue(context, root, "Talk", "Dialogue/Talk.dialogue",
                    "conversation talk\n"
                    + "set seen\n"
                    + "if seen\n"
                    + "  @ keeper: Seen.\n"
                    + "end\n"
                    + "choice\n"
                    + "> Yes.\n"
                    + "> No.\n"
                    + "end\n", cast.Id);

                DialogueTextPage? talkPage = context.OpenPage(talk) as DialogueTextPage;
                Assert.NotNull(talkPage);
                Assert.Equal("Not playing", talkPage!.PreviewState());
                Assert.True(talkPage.PlayPreview(scene, run));
                DialogueRunService? runner = talkPage.PreviewRunner;
                Assert.NotNull(runner);
                Assert.Equal(DialogueWait.Line, runner!.Waiting);
                Assert.True(runner.Flag("seen"),
                    "a flag of the preview's own: the run has no save");
                Assert.Equal("A line shows: Advance goes on", talkPage.PreviewState());
                Assert.True(runner.Advance());
                Assert.Equal(DialogueWait.Choice, runner.Waiting);
                Assert.Equal("A choice: take an answer", talkPage.PreviewState());
                Assert.True(runner.Choose(1));
                Assert.Equal("Ended", talkPage.PreviewState());
                talkPage.StopPreview();
                Assert.False(talkPage.IsPreviewing);
                Assert.Equal("Not playing", talkPage.PreviewState());

                // Played again: the text is built again for it (the last play took what the check
                // built).
                Assert.True(talkPage.PlayPreview(scene, run));
                Assert.Equal(DialogueWait.Line, talkPage.PreviewRunner!.Waiting);
                talkPage.StopPreview();

                // With no scene page open, Start tells and plays nothing.
                Assert.False(talkPage.StartPreview());
                Assert.False(talkPage.IsPreviewing);

                session.Close();
                Assert.Null(context.Plugins);
                Assert.Empty(context.OpenPages);
                Assert.Null(context.Pages.FindFactory(typeof(DialogueCastAsset)));
                Assert.Null(context.Pages.FindFactory(typeof(DialogueAssetListAsset)));
                Assert.Null(context.Pages.FindFactory(typeof(DialogueAsset)));
            }

            host.Subsystems.Shutdown();
            embedded.OnShutdown(host);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// A dialogue file written into the project's sources, with its asset naming `cast`.
    private static Instance WriteDialogue(EditorContext context, Group root, string name,
        string fileName, string source, Guid cast)
    {
        string path = context.Project!.SourceFile(fileName);
        _ = CreateDirectory(Diligent.Core.IO.Path.Parent(path).ToString());
        Assert.True(WriteFile(path, System.Text.Encoding.UTF8.GetBytes(source)).IsOk);
        Instance instance = root.CreateInstance(name, typeof(DialogueAsset).FullName!)!;
        Assert.NotNull(instance);
        DialogueAsset asset = new DialogueAsset { Cast = cast };
        asset.FileName.Set(fileName);
        Assert.True(instance.WriteObject(asset).IsOk);
        return instance;
    }

    /// An application host that is only its subsystems: no shell, no graphics, no window.
    private sealed class HostOnly : IApplicationHost, IDisposable
    {
        public SubsystemManager Subsystems { get; } = new SubsystemManager();

        public IShell? Shell => null;

        public GraphicsDevice? Graphics => null;

        public RenderWindow? MainRenderWindow => null;

        public RenderWindow? OpenWindow(WindowSettings windowSettings,
            RenderWindowDesc renderDesc) => null;

        public void CloseWindow(RenderWindow? window)
        {
        }

        public void RequestExit(int code = 0)
        {
        }

        public void Dispose() => Subsystems.Dispose();
    }
}
