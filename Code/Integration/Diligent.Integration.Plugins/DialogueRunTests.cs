using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Runtime;
using Diligent.Engine.GUI;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Engine.Sequencing;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sequencing;
using Diligent.Sequencing.Resource;
using Diligent.VFS;
using Dialogue;
using Xunit;

namespace Diligent.Integration.Plugins;

/// The dialogue runner a run holds, staging in the run's scene. A conversation fades out, plays a
/// sequence whose binding is named for a speaker and waits for it, fades in, and shows a line on
/// the run's bus. The fade is a claim on the scene's fade, held at full until the fade in lets it
/// go; the sequence moves the entity the cast names for the speaker, or the one the game bound to
/// it.
///
/// THE SCRIPT HALF IS GONE with the scripting: the Beef's `DialogueScriptTests` drove the same
/// runner from an AngelScript behaviour through the `Dialogue` script service, and there is no
/// script host to drive it. Its conversation text stays, since two of these cases play it.
[Collection("ProcessPlugins")]
public class DialogueRunTests
{
    /// A conversation that reads a flag, shows a line, walks the keeper, offers a choice and, on
    /// the second answer, a command that waits.
    private const string Talk = "conversation gate\n"
        + "if met\n"
        + "  @ keeper: Welcome back.\n"
        + "end\n"
        + "sequence walk\n"
        + "choice\n"
        + "> Stay.\n"
        + "> Go.\n"
        + "  cue lights out\n"
        + "end\n";

    [Fact]
    public void ARunsDialogueRunnerFadesPlaysASequenceBoundToTheCastsEntityAndWaitsForIt()
    {
        using Stage r = new Stage("scratch_plugins_dialogue_run_staged");
        EntityHandle keeper = r.World.CreateEntity("Keeper");
        EntityHandle cart = r.World.CreateEntity("Cart");
        Assert.True(r.Runner!.Play(r.Store.Gate, "gate"));

        r.Frame(0.5f);
        Assert.True(Near(r.Post.Fade.Amount, 0.5f));

        // The fade out ends; the sequence starts, held at full black.
        r.Frame(0.5f);
        Assert.True(Near(r.Post.Fade.Amount, 1.0f));
        Assert.Equal(DialogueWait.Staging, r.Runner.Waiting);
        for (int i = 0; i < 5; i++)
        {
            r.Frame(0.25f);
        }

        Assert.True(Near(r.X(keeper), 10.0f));
        Assert.True(Near(r.X(cart), 10.0f), "the prop by its name");
        Assert.True(Near(r.Post.Fade.Amount, 0.5f),
            "the sequence ended; half way into the fade in");
        Assert.Empty(r.Lines);

        for (int i = 0; i < 3; i++)
        {
            r.Frame(0.25f);
        }

        Assert.True(Near(r.Post.Fade.Amount, 0.0f), "faded in");
        Assert.False(r.Post.FadeClaims.Winning(out _), "the claim let go");

        // The line's notice is delivered.
        r.Frame(0.0f);
        Assert.Single(r.Lines);
        Assert.Equal("The Keeper: Done.", r.Lines[0]);
        Assert.Equal(DialogueWait.Line, r.Runner.Waiting);
    }

    [Fact]
    public void ASpeakerTheGameBindsPlaysAsThatEntityOverTheOneTheCastNames()
    {
        using Stage r = new Stage("scratch_plugins_dialogue_run_bound");
        EntityHandle keeper = r.World.CreateEntity("Keeper");
        EntityHandle standIn = r.World.CreateEntity("Stand-in");
        r.Runner!.Bind("keeper", standIn);
        Assert.True(r.Runner.Play(r.Store.Gate, "gate"));
        for (int i = 0; i < 16; i++)
        {
            r.Frame(0.25f);
        }

        Assert.True(Near(r.X(standIn), 10.0f));
        Assert.True(Near(r.X(keeper), 0.0f));
        Assert.Equal(DialogueWait.Line, r.Runner.Waiting);
    }

    /// A sequence's line track: the play shows each line through the run's runner and holds at
    /// its end until it is advanced.
    [Fact]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A sequence drives its targets by reflection by design; a suite is never trimmed.")]
    public void ASequencesLineTrackShowsItsLineThroughTheRunsRunnerAndHoldsUntilItIsAdvanced()
    {
        using Stage r = new Stage("scratch_plugins_dialogue_run_track");

        // A sequence of one line track, cooked and loaded as any sequence: two lines, the
        // second's text from the dialogue file.
        Instance instance = r.Store.Database.RootGroup.CreateInstance("cutscene",
            typeof(SequenceSource).FullName!)!;
        {
            SequenceSource source = new SequenceSource();
            DialogueLineTrack lines = new DialogueLineTrack();
            lines.Cast.SetId(r.Store.CastId);
            lines.Sections.Add(new DialogueLineSection
            {
                Start = 0.5f,
                Length = 1.0f,
                Speaker = "keeper",
                Text = "Look.",
            });

            DialogueLineSection second = new DialogueLineSection
            {
                Start = 2.0f,
                Length = 1.0f,
                Speaker = "keeper",
                LineId = "gate.1",
            };

            second.Dialogue.SetId(r.Store.Gate);
            lines.Sections.Add(second);
            source.Sequence.Tracks.Add(lines);
            source.Sequence.Duration = 4.0f;
            Assert.True(instance.WriteObject(source).IsOk);
        }

        Assert.True(SequenceTracks.IsRegistered(typeof(DialogueLineTrack)),
            "the sequence panel's Track menu offers it");

        SequenceSystem system = r.World.GetSystem<SequenceSystem>()!;
        SequenceResource? loaded = r.Store.Resources.Bind<SequenceResource>(instance.Id).Get;
        Assert.NotNull(loaded);
        Assert.Single(loaded!.Sequence.Tracks);
        uint play = system.Play(loaded, instance.Id);

        // Past the first line's end at 1.5: held there.
        for (int i = 0; i < 4; i++)
        {
            r.Frame(0.5f);
        }

        Assert.Single(r.Lines);
        Assert.Equal("The Keeper: Look.", r.Lines[0]);
        Assert.NotNull(system.Find(play));
        Assert.True(Near(system.Find(play)!.Time, 1.5f));
        Assert.True(system.Find(play)!.IsHeld);

        Assert.True(r.Runner!.Advance());
        for (int i = 0; i < 4; i++)
        {
            r.Frame(0.5f);
        }

        Assert.Equal(2, r.Lines.Count);
        Assert.Equal("The Keeper: Done.", r.Lines[1]);
        Assert.True(Near(system.Find(play)!.Time, 3.0f));
        Assert.True(r.Runner.Advance());
        for (int i = 0; i < 4; i++)
        {
            r.Frame(0.5f);
        }

        Assert.Null(system.Find(play));
    }

    /// The stock box on a real GUI: the line typed out, a press finishing it then advancing, an
    /// answer pressed, the box gone at the end.
    [Fact]
    public void TheStockBoxTypesALineTakesAPressToFinishItAndAnotherToAdvanceAndItsAnswers()
    {
        NativeFileSystem data = new NativeFileSystem(DataRoot.FindDataRoot());
        using GuiSubsystem gui = new GuiSubsystem(data);
        using SubsystemManager application = new SubsystemManager();
        application.RegisterSubsystem(gui);
        application.Startup();

        using Stage r = new Stage("scratch_plugins_dialogue_run_box", Talk);
        r.Run.RunHost.Subsystems = application;
        r.Settings.StockBox = true;
        r.Settings.TypingSpeed = 10;
        r.Runner!.SetFlag("met", true);
        DialogueStockBox stockBox = r.Runner.Box;

        Assert.True(r.Runner.Play(r.Store.Gate, "gate"));
        Assert.True(stockBox.IsShown);
        Assert.True(stockBox.IsStyled, "its sheet over the box alone");
        Assert.Same(stockBox.ScreenNode, gui.Screens!.Top);
        Assert.Equal("The Keeper", stockBox.ShownName);
        Assert.Equal(string.Empty, stockBox.ShownText);
        r.Frame(0.25f);
        Assert.Equal("We", stockBox.ShownText);
        Assert.True(stockBox.IsTyping);

        // Finishes the typing.
        stockBox.PressBox();
        r.Frame(0.0f);
        Assert.Equal("Welcome back.", stockBox.ShownText);
        Assert.Equal(DialogueWait.Line, r.Runner.Waiting);

        // Advances.
        stockBox.PressBox();
        r.Frame(0.0f);
        Assert.Equal(DialogueWait.Choice, r.Runner.Waiting);
        Assert.Equal(2, stockBox.AnswerCount);
        Assert.Equal("Go.", stockBox.AnswerText(1));
        Assert.Equal(string.Empty, stockBox.AnswerText(2));
        Assert.Equal(-1, stockBox.Update(0.0f, false).Choose);
        Assert.Equal(0, stockBox.Update(0.0f, true).Choose);
        stockBox.Focus(1);
        Assert.Equal(1, stockBox.Update(0.0f, true).Choose);

        // Go.
        stockBox.Press(1);
        r.Frame(0.0f);
        Assert.Equal(DialogueWait.Command, r.Runner.Waiting);
        Assert.True(r.Runner.Done());
        Assert.False(r.Runner.IsPlaying);
        Assert.False(stockBox.IsShown, "gone with the conversation");
        Assert.False(stockBox.IsStyled);
        Assert.Null(gui.Screens!.Top);
    }

    /// A preview shows the stock box though the project's settings leave it off, and takes its
    /// presses while it shows it.
    [Fact]
    public void APreviewShowsTheStockBoxWithTheSettingOff()
    {
        NativeFileSystem data = new NativeFileSystem(DataRoot.FindDataRoot());
        using GuiSubsystem gui = new GuiSubsystem(data);
        using SubsystemManager application = new SubsystemManager();
        application.RegisterSubsystem(gui);
        application.Startup();

        using Stage r = new Stage("scratch_plugins_dialogue_run_preview", Talk);
        r.Run.RunHost.Subsystems = application;
        r.Settings.StockBox = false;
        r.Settings.TypingSpeed = 0;
        r.Runner!.SetFlag("met", true);
        DialogueStockBox stockBox = r.Runner.Box;

        Assert.True(r.Runner.Play(r.Store.Gate, "gate"));
        Assert.False(stockBox.IsShown, "off in the settings");
        r.Runner.Stop();

        r.Runner.HostServices.ShowStockBox(true);
        Assert.True(r.Runner.Play(r.Store.Gate, "gate"));
        Assert.True(stockBox.IsShown, "a preview shows it");
        Assert.Equal("Welcome back.", stockBox.ShownText);
        stockBox.PressBox();
        r.Frame(0.0f);
        Assert.Equal(DialogueWait.Choice, r.Runner.Waiting);
        Assert.Equal(2, stockBox.AnswerCount);

        r.Runner.HostServices.ShowStockBox(false);
        stockBox.Press(1);
        r.Frame(0.0f);
        Assert.Equal(DialogueWait.Choice, r.Runner.Waiting);
        r.Runner.Stop();
    }

    /// A fade held when the runner goes (its run ending mid conversation) is let go with it.
    [Fact]
    public void AFadeHeldIsLetGoWithTheRunner()
    {
        using Stage r = new Stage("scratch_plugins_dialogue_run_fade");
        _ = r.World.CreateEntity("Keeper");
        Assert.True(r.Runner!.Play(r.Store.Gate, "gate"));
        r.Frame(1.0f);
        Assert.True(Near(r.Post.Fade.Amount, 1.0f));
        r.Run.RemoveService(typeof(DialogueRunService));
        r.Runner = null;
        Assert.False(r.Post.FadeClaims.Winning(out _), "released as the runner went");
    }

    private static bool Near(float a, float b) => MathF.Abs(a - b) < 1e-3f;

    /// A run (its behaviours' host finding the resources, its current scene, its save) with its
    /// runner, over a running scene that fades and plays sequences.
    private sealed class Stage : IDisposable
    {
        public Stage(string folder, string talk = DialogueStore.Staged)
        {
            Store = new DialogueStore(folder, talk);
            ResourceManager resources = Store.Resources;
            Run.RunHost.SetService(new ResourceSource(() => resources));
            World = new Scene("dialogue");
            Run.SetScene(World);
            SequenceDomain.AddSequenceSceneSystems(World);
            Post = World.AddSystem<PostProcessSystem>();
            Runner = Run.Add(new DialogueRunService(Settings, Run));
            _ = Run.Events.Subscribe(new StringHash(DialogueEvents.Line), payload =>
            {
                if (payload is DialogueLineNotice notice)
                {
                    Lines.Add($"{notice.ShownName}: {notice.Text}");
                }
            });

            World.Start();
            World.SetSimulationEnabled(true);
        }

        public DialogueStore Store { get; }

        public DialogueSettings Settings { get; } = new DialogueSettings();

        public ApplicationRun Run { get; } = new ApplicationRun();

        public Scene World { get; }

        public PostProcessSystem Post { get; }

        /// The run's: it holds it, as the plugin's contribution puts it there.
        public DialogueRunService? Runner { get; set; }

        public List<string> Lines { get; } = [];

        /// A frame: the bus, the runner, then the scene (its sequences).
        public void Frame(float seconds)
        {
            Run.Events.Drain();
            Runner!.Update(seconds);
            World.Update(seconds);
        }

        public float X(EntityHandle entity) => World.GetLocalTransform(entity).Position.X;

        /// The runner lets go of the scene's fade, then the scene goes before the run it reports
        /// into.
        public void Dispose()
        {
            if (Runner != null)
            {
                Run.RemoveService(typeof(DialogueRunService));
                Runner = null;
            }

            Run.SetScene(null);
            World.Dispose();
            Run.Dispose();
            Store.Dispose();
        }
    }
}
