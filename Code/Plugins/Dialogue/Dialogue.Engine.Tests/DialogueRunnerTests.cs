using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Xunit;

namespace Dialogue.Tests;

/// The runner playing conversations written as text and parsed here (the cook's parser compiles
/// them), against a stand-in host that records what the runner tells the game and holds the save
/// store. Lines, choices and branches; flags under the settings' prefix; waits, staging and
/// commands that wait or leave; jumps within a file and into another; resume after a load, and
/// after a patch to the conversation; a second play refused, a stop, a host that answers at once.
public class DialogueRunnerTests
{
    [Fact]
    public void LinesWaitForAdvanceAChoiceForAnAnswerAndItsFlagsGoInTheSaveStore()
    {
        Fixture f = new Fixture();
        f.Add(f.Gate, "conversation gate\n"
            + "@ keeper: Who goes there? Press {Interact}, {{or}} not.\n"
            + "choice\n"
            + "> A friend.\n"
            + "  set friendly\n"
            + "  @ keeper worried: A friend, then.\n"
            + "> Nobody.\n"
            + "  @ visitor: Nobody at all.\n"
            + "end\n"
            + "@ keeper: Go on.\n");
        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.True(f.Runner.IsPlaying);
        Assert.Equal(DialogueWait.Line, f.Runner.Waiting);
        Assert.Equal("keeper: Who goes there? Press E, {or} not.\n", f.Told());
        Assert.Equal("The Keeper", f.Host.LastLine!.ShownName);
        Assert.Equal("calm", f.Host.LastLine.Mood);
        Assert.Equal(MakeGuid(3), f.Host.LastLine.Portrait);
        Assert.Equal("gate.1", f.Host.LastLine.LineId);
        Assert.Equal(f.Gate, f.Host.LastLine.Dialogue);
        Assert.False(f.Runner.Choose(0), "no choice offered yet");

        Assert.True(f.Runner.Advance());
        Assert.Equal(1u, f.Host.LinesEnded);
        Assert.Equal(DialogueWait.Choice, f.Runner.Waiting);
        Assert.Equal("choice A friend. | Nobody.\n", f.Told());
        Assert.Equal(2, f.Host.LastChoice!.LineIds.Count);
        Assert.False(f.Runner.Advance(), "no line showing");
        Assert.False(f.Runner.Choose(2));

        Assert.True(f.Runner.Choose(0));
        Assert.Equal("keeper: A friend, then.\n", f.Told());
        Assert.Equal(MakeGuid(4), f.Host.LastLine.Portrait);
        Assert.True(f.Runner.Flag("friendly"));
        Assert.Equal("true", f.Host.Read("flag.friendly"));
        Assert.NotEqual(string.Empty, f.Host.Read(DialogueEvents.ResumeKey));

        Assert.True(f.Runner.Advance());
        Assert.Equal("keeper: Go on.\n", f.Told());
        Assert.True(f.Runner.Advance());
        Assert.Equal("ended gate\n", f.Told());
        Assert.False(f.Runner.IsPlaying);
        Assert.False(f.Host.LastEnded!.Stopped);
        Assert.False(f.Host.LastEnded.Left);
        Assert.Equal(string.Empty, f.Host.Read(DialogueEvents.ResumeKey));

        // Again, taking the second answer: its own statements.
        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.True(f.Runner.Advance());
        _ = f.Told();
        Assert.True(f.Runner.Choose(1));
        Assert.Equal("visitor: Nobody at all.\n", f.Told());
    }

    [Fact]
    public void ABranchReadsAFlagSetFromOutsideOrByAConversation()
    {
        Fixture f = new Fixture();
        f.Add(f.Gate, "conversation gate\n"
            + "if met\n"
            + "  @ keeper: Back again.\n"
            + "else\n"
            + "  @ keeper: New here?\n"
            + "end\n"
            + "if not met\n"
            + "  set met\n"
            + "end\n");
        Assert.True(f.Runner.Play(f.Gate, string.Empty), "the first conversation");
        Assert.Equal("keeper: New here?\n", f.Told());
        Assert.True(f.Runner.Advance());
        Assert.Equal("ended gate\n", f.Told());
        Assert.True(f.Runner.Flag("met"));

        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.Equal("keeper: Back again.\n", f.Told());
        uint ended = f.Host.LinesEnded;
        f.Runner.Stop();
        Assert.Equal(ended + 1, f.Host.LinesEnded);
        Assert.Equal("ended gate\n", f.Told());
        Assert.True(f.Host.LastEnded!.Stopped);

        f.Runner.SetFlag("met", false);
        Assert.Equal("false", f.Host.Read("flag.met"));
        f.Settings.FlagPrefix = "story.";
        f.Runner.SetFlag("met", true);
        Assert.Equal("true", f.Host.Read("story.met"));
    }

    [Fact]
    public void AWaitCountsDownStagingWaitsWhenToldToAndAFadeAlways()
    {
        Fixture f = new Fixture();
        f.Add(f.Gate, "conversation gate\n"
            + "wait 1\n"
            + "sound creak\n"
            + "sequence opening and wait\n"
            + "fade out\n"
            + "@ keeper: Done.\n");
        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.Equal(DialogueWait.Time, f.Runner.Waiting);
        f.Runner.Update(0.6f);
        Assert.Equal(0.6f, f.Host.Clock, 1e-5f);
        Assert.Equal(string.Empty, f.Told());
        f.Runner.Update(0.6f);
        Assert.Equal("stage creak\nstage opening\n", f.Told());
        Assert.Equal(DialogueWait.Staging, f.Runner.Waiting);
        f.Runner.Update(1.0f);
        Assert.Equal(string.Empty, f.Told());
        f.Host.Staging.Clear();
        f.Runner.Update(0.1f);
        Assert.Equal("stage fade\n", f.Told());
        Assert.Equal(DialogueWait.Staging, f.Runner.Waiting);
        f.Host.Staging.Clear();
        f.Runner.Update(0.1f);
        Assert.Equal("keeper: Done.\n", f.Told());
    }

    [Fact]
    public void ACommandThatWaitsHoldsForDoneOneThatLeavesEndsWithItsPlaceKept()
    {
        Fixture f = new Fixture();
        f.Add(f.Gate, "conversation gate\n"
            + "note the gate\n"
            + "cue lights dim\n"
            + "@ keeper: Something stirs.\n"
            + "fight wolf\n"
            + "@ keeper: You won.\n");
        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.Equal("command note\ncommand cue\n", f.Told());
        Assert.True(f.Host.LastCommand!.Waits);
        DialogueArgument? found = f.Host.LastCommand.Find("event");
        Assert.NotNull(found);
        Assert.Equal("lights dim", found.Text);
        Assert.Equal(DialogueWait.Command, f.Runner.Waiting);
        Assert.False(f.Runner.Advance());
        Assert.True(f.Runner.Done());
        Assert.Equal("keeper: Something stirs.\n", f.Told());
        Assert.True(f.Runner.Advance());
        Assert.Equal("command fight\nended gate\n", f.Told());
        Assert.True(f.Host.LastCommand.Leaves);
        Assert.True(f.Host.LastEnded!.Left);
        Assert.False(f.Runner.IsPlaying);

        // The game comes back from the fight (a load between, say): the conversation goes on after
        // it.
        DialogueRunner again = new DialogueRunner(f.Settings, f.Host);
        f.Host.Runner = again;
        Assert.True(again.Resume());
        Assert.Equal("keeper: You won.\n", f.Told());
        Assert.True(again.Advance());
        Assert.Equal("ended gate\n", f.Told());
        Assert.False(again.Resume(), "nothing left to resume");
    }

    [Fact]
    public void AJumpWithinTheFileAndIntoAnother()
    {
        Fixture f = new Fixture();
        Guid lane = MakeGuid(10);
        f.Add(f.Gate, "conversation gate\n"
            + "@ keeper: This way.\n"
            + "jump path\n"
            + "conversation path\n"
            + "@ keeper: Along the path.\n"
            + "jump gate in lane\n");

        // The same id as the first file's: ids are a file's own.
        f.Add(lane, "conversation gate\n"
            + "@ visitor: The lane's gate.\n");

        // The cook resolves `in lane` to the file's guid; here, by hand.
        f.Host.Files[f.Gate].Conversations[1].Steps[1].Asset = lane;

        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.True(f.Runner.Advance());
        Assert.Equal("keeper: This way.\nkeeper: Along the path.\n", f.Told());
        Assert.True(f.Runner.Advance());
        Assert.Equal("visitor: The lane's gate.\n", f.Told());
        Assert.Equal(lane, f.Host.LastLine!.Dialogue);
        Assert.True(f.Runner.Advance());
        Assert.Equal("ended gate\n", f.Told());
        Assert.Equal(lane, f.Host.LastEnded!.Dialogue);
    }

    [Fact]
    public void ResumeAfterALoadAndAfterAPatchToTheConversation()
    {
        Fixture f = new Fixture();
        f.Add(f.Gate, "conversation gate\n"
            + "@ keeper: One.\n"
            + "@ keeper: Two. #line:two\n"
            + "@ keeper: Three.\n");
        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.True(f.Runner.Advance());
        Assert.Equal("keeper: One.\nkeeper: Two.\n", f.Told());

        // Saved on the second line; loaded into a new run: the line shows again.
        DialogueRunner loaded = new DialogueRunner(f.Settings, f.Host);
        f.Host.Runner = loaded;
        Assert.True(loaded.Resume());
        Assert.Equal("keeper: Two.\n", f.Told());
        Assert.False(loaded.Resume(), "already playing");

        // A patch inserts a line above it: the step moved, the line is found by its id.
        f.Add(f.Gate, "conversation gate\n"
            + "@ keeper: Zero.\n"
            + "@ keeper: One.\n"
            + "@ keeper: Two. #line:two\n"
            + "@ keeper: Three.\n");
        DialogueRunner patched = new DialogueRunner(f.Settings, f.Host);
        f.Host.Runner = patched;
        Assert.True(patched.Resume());
        Assert.Equal("keeper: Two.\n", f.Told());

        // A patch that drops the line: the conversation starts again.
        f.Add(f.Gate, "conversation gate\n"
            + "@ keeper: Only this.\n");
        DialogueRunner dropped = new DialogueRunner(f.Settings, f.Host);
        f.Host.Runner = dropped;
        Assert.True(dropped.Resume());
        Assert.Equal("keeper: Only this.\n", f.Told());
    }

    [Fact]
    public void OneConversationAtATimeAHostMayAnswerALineAtOnce()
    {
        Fixture f = new Fixture();
        f.Add(f.Gate, "conversation gate\n"
            + "@ keeper: One.\n"
            + "@ keeper: Two.\n"
            + "conversation other\n"
            + "@ visitor: Other.\n");
        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.False(f.Runner.Play(f.Gate, "other"));
        Assert.False(f.Runner.Play(f.Gate, "missing"));
        f.Runner.Stop();
        _ = f.Told();
        Assert.False(f.Runner.Play(f.Gate, "missing"));
        Assert.False(f.Runner.Play(MakeGuid(99), "gate"));

        f.Host.AdvanceAtOnce = true;
        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.Equal("keeper: One.\nkeeper: Two.\nended gate\n", f.Told());
        Assert.False(f.Runner.IsPlaying);
    }

    [Fact]
    public void ALineShownOnItsOwnEndsOnAdvanceAndGivesWayToAConversation()
    {
        Fixture f = new Fixture();
        f.Add(f.Gate, "conversation gate\n"
            + "@ visitor: A conversation.\n");
        uint line = f.Runner.ShowLine(f.Host.Cast, "keeper", string.Empty, "Press {Interact}.",
            "cutscene.1");
        Assert.NotEqual(0u, line);
        Assert.True(f.Runner.IsShowing(line));
        Assert.False(f.Runner.IsPlaying);
        Assert.Equal("keeper: Press E.\n", f.Told());
        Assert.Equal("The Keeper", f.Host.LastLine!.ShownName);
        Assert.Equal(string.Empty, f.Host.LastLine.Conversation);
        Assert.True(f.Runner.Advance());
        Assert.False(f.Runner.IsShowing(line));
        Assert.Equal("ended \n", f.Told());
        Assert.False(f.Runner.Advance());

        // A conversation takes over from a line still shown.
        uint second = f.Runner.ShowLine(f.Host.Cast, "keeper", string.Empty, "Wait.",
            string.Empty);
        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.False(f.Runner.IsShowing(second));
        Assert.Equal("keeper: Wait.\nended \nvisitor: A conversation.\n", f.Told());

        // While it plays, a sequence's line is refused.
        Assert.Equal(0u, f.Runner.ShowLine(f.Host.Cast, "keeper", string.Empty, "Refused.",
            string.Empty));

        // Long gone: nothing happens.
        f.Runner.EndLine(second);
        Assert.Equal(string.Empty, f.Told());
    }

    /// A file reloaded under a playing conversation (its old product gone) is the one the runner
    /// reads from then on.
    [Fact]
    public void AFileReplacedMidConversationIsReadAsItIsNow()
    {
        Fixture f = new Fixture();
        f.Add(f.Gate, "conversation gate\n"
            + "@ keeper: One.\n"
            + "@ keeper: Two.\n");
        Assert.True(f.Runner.Play(f.Gate, "gate"));
        Assert.Equal("keeper: One.\n", f.Told());
        f.Add(f.Gate, "conversation gate\n"
            + "@ keeper: One.\n"
            + "@ keeper: Two, reworded.\n");
        Assert.True(f.Runner.Advance());
        Assert.Equal("keeper: Two, reworded.\n", f.Told());
        f.Add(f.Gate, "conversation elsewhere\n"
            + "@ keeper: Gone.\n");
        Assert.True(f.Runner.Advance());
        Assert.Equal("ended gate\n", f.Told());
        Assert.False(f.Runner.IsPlaying);
    }

    private static Guid MakeGuid(byte seed) => new Guid(seed, seed, 0, 0, 0, 0, 0, 0, 0, 0, seed);

    private static DialogueResource Compile(string text, Guid cast)
    {
        string[] texts =
        [
            "cue <event:text> waits",
            "fight <foe:word> leaves",
            "note <what:text>",
        ];

        List<DialogueCommandForm> forms = [];
        foreach (string form in texts)
        {
            DialogueCommandForm parsed = new DialogueCommandForm();
            Assert.True(DialogueFormat.ParseCommandForm(form, parsed, out string error), error);
            forms.Add(parsed);
        }

        DialogueParse parse = new DialogueParse();
        DialogueFormat.ParseDialogue(text, forms, parse);
        foreach (DialogueProblem problem in parse.Problems)
        {
            Assert.True(problem.Warning, $"{problem.Line}: {problem.Message}");
        }

        DialogueResource resource = new DialogueResource
        {
            Cast = cast,
        };

        resource.Conversations.AddRange(parse.Conversations);
        resource.Lines.AddRange(parse.Lines);
        return resource;
    }

    /// The game around the runner: its files, its save store, its staging, and a log of what it was
    /// told, one entry each.
    private sealed class StandIn : IDialogueHost
    {
        public Guid CastId;
        public uint NextToken = 1;
        public bool AdvanceAtOnce;
        public DialogueRunner? Runner;
        public uint LinesEnded;
        public float Clock;

        public DialogueLineNotice? LastLine { get; private set; }

        public DialogueChoiceNotice? LastChoice { get; private set; }

        public DialogueCommandNotice? LastCommand { get; private set; }

        public DialogueEndedNotice? LastEnded { get; private set; }

        public Dictionary<Guid, DialogueResource> Files { get; } = [];

        public DialogueCastResource Cast { get; } = new DialogueCastResource();

        public Dictionary<string, string> Store { get; } = [];

        public List<string> Told { get; } = [];

        /// The tokens still going.
        public List<uint> Staging { get; } = [];

        /// Puts `file` in as `id`, replacing what was there.
        public void Put(Guid id, DialogueResource file) => Files[id] = file;

        public DialogueResource? LoadDialogue(Guid id) =>
            Files.TryGetValue(id, out DialogueResource? file) ? file : null;

        public DialogueCastResource? LoadCast(Guid id) => (id == CastId) ? Cast : null;

        public bool ReadFlag(string key) => Read(key) == "true";

        public void WriteFlag(string key, bool value) => Write(key, value ? "true" : "false");

        public string ReadText(string key) => Read(key);

        public void WriteText(string key, string text) => Write(key, text);

        public string ActionLabel(string action) => (action == "Interact") ? "E" : string.Empty;

        public uint Stage(DialogueStep staged, DialogueCastResource? cast)
        {
            Told.Add(string.Create(CultureInfo.InvariantCulture,
                $"stage {((staged.Name.Length == 0) ? "fade" : staged.Name)}"));
            Staging.Add(NextToken);
            return NextToken++;
        }

        public bool IsStaging(uint token) => Staging.Contains(token);

        public void Update(float deltaTime) => Clock += deltaTime;

        public void OnLineEnded() => LinesEnded++;

        public void OnLine(DialogueLineNotice notice, DialogueSpeaker? speaker)
        {
            LastLine = notice;
            Told.Add(string.Create(CultureInfo.InvariantCulture,
                $"{notice.Speaker}: {notice.Text}"));
            if (AdvanceAtOnce)
            {
                _ = Runner!.Advance();
            }
        }

        public void OnChoice(DialogueChoiceNotice notice)
        {
            LastChoice = notice;
            StringBuilder joined = new StringBuilder();
            foreach (string answer in notice.Answers)
            {
                if (joined.Length != 0)
                {
                    _ = joined.Append(" | ");
                }

                _ = joined.Append(answer);
            }

            Told.Add(string.Create(CultureInfo.InvariantCulture, $"choice {joined}"));
        }

        public void OnCommand(DialogueCommandNotice notice)
        {
            LastCommand = notice;
            Told.Add(string.Create(CultureInfo.InvariantCulture, $"command {notice.Name}"));
        }

        public void OnEnded(DialogueEndedNotice notice)
        {
            LastEnded = notice;
            Told.Add(string.Create(CultureInfo.InvariantCulture, $"ended {notice.Conversation}"));
        }

        public string Read(string key) =>
            Store.TryGetValue(key, out string? value) ? value : string.Empty;

        public void Write(string key, string value)
        {
            if (value.Length == 0)
            {
                _ = Store.Remove(key);
                return;
            }

            Store[key] = value;
        }

        /// What it was told since the last call, one entry a line.
        public string TakeTold()
        {
            StringBuilder text = new StringBuilder();
            foreach (string entry in Told)
            {
                _ = text.Append(entry);
                _ = text.Append('\n');
            }

            Told.Clear();
            return text.ToString();
        }
    }

    private sealed class Fixture
    {
        public Fixture()
        {
            Runner = new DialogueRunner(Settings, Host);
            Host.Runner = Runner;
            Host.CastId = MakeGuid(2);
            DialogueSpeaker keeper = new DialogueSpeaker
            {
                Id = "keeper",
                ShownName = "The Keeper",
                Portrait = MakeGuid(3),
            };

            keeper.Moods.Add(new DialogueMood("calm", default));
            keeper.Moods.Add(new DialogueMood("worried", MakeGuid(4)));
            Host.Cast.Speakers.Add(keeper);
            Host.Cast.Speakers.Add(new DialogueSpeaker
            {
                Id = "visitor",
            });
        }

        public DialogueSettings Settings { get; } = new DialogueSettings();

        public StandIn Host { get; } = new StandIn();

        public DialogueRunner Runner { get; }

        public Guid Gate { get; } = MakeGuid(1);

        public void Add(Guid id, string text) => Host.Put(id, Compile(text, Host.CastId));

        /// What the host was told since the last call.
        public string Told() => Host.TakeTold();
    }
}
