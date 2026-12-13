using System;
using System.Collections.Generic;
using Xunit;

namespace Dialogue.Tests;

/// The cook's checks: speakers, moods and clips against the cast, assets by their names in the
/// dialogue assets with their types, flags against the project's other files, jumps within the file
/// or into another by its dialogue asset, and what nothing reaches. Ids are a file's own.
public class DialogueCheckTests
{
    [Fact]
    public void AFileThatNamesOnlyWhatTheProjectHasIsCleanItsAssetsResolved()
    {
        TestProject project = new TestProject();
        DialogueParse parse = project.Check("conversation gate\n"
            + "@ keeper worried: Who goes there?\n"
            + "@ visitor: Only me.\n"
            + "play keeper Wave and wait\n"
            + "sound door_creak at keeper\n"
            + "sequence gate_open and wait\n"
            + "show card title_card\n"
            + "greet visitor\n"
            + "if seen_gate\n"
            + "  set met\n"
            + "end\n"
            + "if has_lamp\n"
            + "end\n"
            + "if met_elsewhere\n"
            + "end\n"
            + "if met\n"
            + "end\n"
            + "jump farewell in farewells\n");
        RequireClean(parse);
        List<DialogueStep> steps = parse.Conversations[0].Steps;
        Assert.Equal(DialogueStepKind.Jump, steps[^2].Kind);
        Assert.Equal(project.Farewells, steps[^2].Asset);
        Assert.Equal(project.Wave, steps[2].Asset);
        Assert.Equal(project.Creak, steps[3].Asset);
        Assert.Equal(project.GateOpen, steps[4].Asset);
        Assert.Equal(project.Card, Assert.Single(steps[5].Arguments).Asset);
    }

    [Fact]
    public void WhatTheProjectDoesNotHaveEachAtItsLine()
    {
        TestProject project = new TestProject();

        // Line 1 is another file's id too, which is fine.
        DialogueParse parse = project.Check("conversation farewell\n"
            + "@ stranger: Hello.\n"                   // 2
            + "@ keeper angry: Leave.\n"               // 3
            + "play keeper Dance\n"                    // 4
            + "play stranger Wave\n"                   // 5
            + "sound missing\n"                        // 6
            + "sound gate_open\n"                      // 7: not a sound
            + "sequence lost\n"                        // 8: refers to nothing
            + "show card door_creak\n"                 // 9: not a texture
            + "greet stranger\n"                       // 10
            + "if never_set\n"                         // 11
            + "end\n"                                  // 12
            + "@ keeper: Taken. #line:taken\n"         // 13
            + "jump nowhere\n"                         // 14
            + "jump nowhere in farewells\n"            // 15
            + "jump farewell in door_creak\n"          // 16: not a dialogue file
            + "jump farewell in elsewhere\n");         // 17
        Assert.False(HasProblem(parse, 1, string.Empty));
        Assert.True(HasProblem(parse, 2, "no speaker `stranger`"));
        Assert.True(HasProblem(parse, 3, "no mood `angry` (has neutral, worried)"));
        Assert.True(HasProblem(parse, 4, "no clip `Dance` (has Wave, Nod)"));
        Assert.True(HasProblem(parse, 5, "no speaker `stranger`"));
        Assert.True(HasProblem(parse, 6, "no dialogue asset `missing`"));
        Assert.True(HasProblem(parse, 7,
            "`gate_open` is of type SequenceAsset, which is no sound"));
        Assert.True(HasProblem(parse, 8, "`lost` refers to no asset"));
        Assert.True(HasProblem(parse, 9,
            "is of type AudioClipAsset, which is no TextureAsset"));
        Assert.True(HasProblem(parse, 10, "no speaker `stranger`"));
        Assert.True(HasProblem(parse, 11, "`never_set` is read but nothing sets it"));
        Assert.False(HasProblem(parse, 13, string.Empty));
        Assert.True(HasProblem(parse, 14, "no conversation `nowhere` in this file"));
        Assert.True(HasProblem(parse, 15, "no conversation `nowhere` in `farewells`"));
        Assert.True(HasProblem(parse, 16,
            "`door_creak` is of type AudioClipAsset, which is no dialogue file"));
        Assert.True(HasProblem(parse, 17, "no dialogue asset `elsewhere`"));
        Assert.False(parse.Ok);
        for (int i = 1; i < parse.Problems.Count; i++)
        {
            Assert.True(parse.Problems[i - 1].Line <= parse.Problems[i].Line, "by line");
        }
    }

    [Fact]
    public void AJumpWithinTheFileOrIntoThisFileByItsOwnNameTakesNoAsset()
    {
        TestProject project = new TestProject();
        DialogueParse parse = project.Check("conversation gate\n"
            + "jump lane\n"
            + "conversation lane\n"
            + "jump gate in gate\n");
        RequireClean(parse);
        Assert.Equal(Guid.Empty, parse.Conversations[0].Steps[0].Asset);
        Assert.Equal("gate", parse.Conversations[1].Steps[0].File);
        Assert.Equal(Guid.Empty, parse.Conversations[1].Steps[0].Asset);
    }

    [Fact]
    public void WithNoDialogueAssetsTheFileIsToldOnce()
    {
        TestProject project = new TestProject();
        DialogueParse parse = project.Check("conversation bare\n"
            + "sound door_creak\n"
            + "sequence gate_open\n", withAssets: false);
        _ = Assert.Single(parse.Problems);
        Assert.True(HasProblem(parse, 2, "names no dialogue assets"));
    }

    [Fact]
    public void WithNoCastTheFileIsToldOnce()
    {
        TestProject project = new TestProject();
        DialogueParse parse = project.Check("conversation alone\n"
            + "@ keeper: One.\n"
            + "@ keeper: Two.\n", withCast: false);
        _ = Assert.Single(parse.Problems);
        Assert.True(HasProblem(parse, 2, "names no cast"));
    }

    [Fact]
    public void WhatNothingReachesIsAWarningNotAnError()
    {
        TestProject project = new TestProject();
        DialogueParse parse = project.Check("conversation early\n"
            + "@ keeper: Off you go.\n"
            + "jump farewell in farewells\n"
            + "@ keeper: Never said.\n");
        Assert.True(parse.Ok);
        Assert.True(HasProblem(parse, 4, "nothing reaches", true));
        Assert.False(HasProblem(parse, 2, "nothing reaches", true));
    }

    [Fact]
    public void WhatAFileGivesTheOthersChecksItsConversationsAndItsFlags()
    {
        DialogueParse parse = new DialogueParse();
        DialogueFormat.ParseDialogue("conversation gate\n"
            + "@ keeper: Placed by its line.\n"
            + "@ keeper: Named. #line:gate_named\n"
            + "set met\n"
            + "if met\n"
            + "end\n", [], parse);
        Assert.True(parse.Ok);
        List<string> conversations = [];
        List<string> flagsSet = [];
        List<string> flagsRead = [];
        DialogueChecks.CollectDialogueFacts(parse, conversations, flagsSet, flagsRead);
        Assert.Equal("gate", Assert.Single(conversations));
        Assert.Equal("met", Assert.Single(flagsSet));
        Assert.Equal("met", Assert.Single(flagsRead));
    }

    /// What a file tells the others' checks: its conversations, and each flag it writes (set or
    /// clear) and reads (if), once each, whatever the order or the repeats.
    [Fact]
    public void AFilesFactsAreItsConversationsAndTheFlagsItSetsAndReadsOnceEach()
    {
        DialogueParse parse = new DialogueParse();
        DialogueFormat.ParseDialogue("conversation gate\n"
            + "set met\n"
            + "if met\n"
            + "@ keeper: Again.\n"
            + "end\n"
            + "clear met\n"
            + "conversation farewell\n"
            + "if met\n"
            + "@ keeper: Bye.\n"
            + "end\n"
            + "if not asked\n"
            + "set asked\n"
            + "end\n", [], parse);
        Assert.True(parse.Ok);
        List<string> conversations = [];
        List<string> flagsSet = [];
        List<string> flagsRead = [];
        DialogueChecks.CollectDialogueFacts(parse, conversations, flagsSet, flagsRead);
        Assert.Equal(2, conversations.Count);
        Assert.Equal("gate", conversations[0]);
        Assert.Equal("farewell", conversations[1]);
        Assert.Equal(2, flagsSet.Count);
        Assert.Equal("met", flagsSet[0]);
        Assert.Equal("asked", flagsSet[1]);
        Assert.Equal(2, flagsRead.Count);
        Assert.Equal("met", flagsRead[0]);
        Assert.Equal("asked", flagsRead[1]);
    }

    [Fact]
    public void AProvidedFlagByNameOrByPrefix()
    {
        string[] provided = ["seen_*", "has_lamp"];
        Assert.True(DialogueChecks.IsProvidedFlag("seen_gate", provided));
        Assert.True(DialogueChecks.IsProvidedFlag("seen_", provided));
        Assert.True(DialogueChecks.IsProvidedFlag("has_lamp", provided));
        Assert.False(DialogueChecks.IsProvidedFlag("has_lamps", provided));
        Assert.False(DialogueChecks.IsProvidedFlag("unseen", provided));
    }

    [Fact]
    public void TheActionsALineNamesAreTheInputMaps()
    {
        TestProject project = new TestProject();
        DialogueParse parse = project.Check("conversation hint\n"
            + "@ keeper: Press {Interact} to open, {{or not}}.\n"     // 2: clean
            + "@ keeper: Press {Jump}.\n"                             // 3
            + "choice\n"
            + "> {Move} away\n"                                       // 5: clean
            + "> {Fly} away\n"                                        // 6
            + "end\n"
            + "@ keeper: An open {brace.\n");                         // 8
        Assert.False(HasProblem(parse, 2, string.Empty));
        Assert.True(HasProblem(parse, 3, "no action `Jump`"));
        Assert.False(HasProblem(parse, 5, string.Empty));
        Assert.True(HasProblem(parse, 6, "no action `Fly`"));
        Assert.True(HasProblem(parse, 8, "a `{` with no `}`"));

        DialogueParse bare = project.Check("conversation bare\n"
            + "@ keeper: Press {Interact}.\n"
            + "@ keeper: Press {Move}.\n", withActions: false);
        _ = Assert.Single(bare.Problems);
        Assert.True(HasProblem(bare, 2,
            "`{Interact}` names an action, but the project has no input map"));
    }

    [Fact]
    public void AConversationsLevelItsEntitiesNamedAMissingOneAWarning()
    {
        TestProject project = new TestProject();
        DialogueParse parse = project.Check("conversation square in village\n"
            + "@ keeper: Here.\n"              // the keeper's entity is there
            + "walk Keeper to Well\n"          // both there
            + "walk Keeper to Old Mill\n"      // 4: not there
            + "walk Old Mill to Keeper\n");    // 5: told once
        Assert.True(parse.Ok);
        Assert.True(HasProblem(parse, 4,
            "no entity `Old Mill` (`walk`'s target) in the level `village`", true));
        Assert.False(HasProblem(parse, 5, "Old Mill", true));

        project.Cast[0].Entity = "Gatekeeper";
        DialogueParse moved = project.Check("conversation square in village\n"
            + "@ keeper: Here.\n");
        Assert.True(HasProblem(moved, 2,
            "no entity `Gatekeeper` (the speaker `keeper`'s)", true));

        DialogueParse wrong = project.Check("conversation square in door_creak\n"
            + "@ keeper: Here.\n");
        Assert.True(HasProblem(wrong, 1,
            "`door_creak` is of type AudioClipAsset, which is no level"));
    }

    private static Guid MakeGuid(byte seed) => new Guid(seed, seed, 0, 0, 0, 0, 0, 0, 0, 0, seed);

    private static bool HasProblem(DialogueParse parse, uint line, string words,
        bool warning = false)
    {
        foreach (DialogueProblem problem in parse.Problems)
        {
            if ((problem.Line == line) && (problem.Warning == warning)
                && problem.Message.Contains(words, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void RequireClean(DialogueParse parse)
    {
        foreach (DialogueProblem problem in parse.Problems)
        {
            Assert.Fail($"{problem.Line}: {problem.Message}");
        }
    }

    /// A project's assets: a name and a type for each, by guid.
    private sealed class TableAssets : IDialogueAssets
    {
        private readonly List<(Guid Id, string Name, string Type)> m_entries = [];

        public Guid Add(string name, string type, byte seed)
        {
            Guid id = MakeGuid(seed);
            m_entries.Add((id, name, type));
            return id;
        }

        public string NameOf(Guid id)
        {
            foreach ((Guid Id, string Name, string Type) entry in m_entries)
            {
                if (entry.Id == id)
                {
                    return entry.Name;
                }
            }

            return string.Empty;
        }

        public string AssetTypeOf(Guid id)
        {
            foreach ((Guid Id, string Name, string Type) entry in m_entries)
            {
                if (entry.Id == id)
                {
                    return entry.Type;
                }
            }

            return string.Empty;
        }
    }

    /// A project's levels: the entity names of each.
    private sealed class TableLevels : IDialogueLevels
    {
        public Guid Level;

        public List<string> Names { get; } = [];

        public IReadOnlyList<string>? EntityNames(Guid id) => (id == Level) ? Names : null;
    }

    private sealed class TestProject
    {
        private readonly TableAssets m_assets = new TableAssets();
        private readonly TableLevels m_levels = new TableLevels();
        private readonly List<DialogueAssetEntry> m_dialogueAssets = [];
        private readonly List<string> m_actions = [];
        private readonly List<DialogueCommandForm> m_commands = [];
        private readonly List<string> m_provided = [];
        private readonly List<DialogueFileConversations> m_otherFiles = [];
        private readonly List<string> m_otherFlagsSet = [];
        private readonly Guid m_self;

        public TestProject()
        {
            Wave = m_assets.Add("Wave", "AnimationClipAsset", 1);
            Guid nod = m_assets.Add("Nod", "AnimationClipAsset", 2);
            Creak = m_assets.Add("Door Creak", "AudioClipAsset", 3);
            GateOpen = m_assets.Add("Gate Open", "SequenceAsset", 4);
            Card = m_assets.Add("Title", "TextureAsset", 5);
            m_dialogueAssets.Add(new DialogueAssetEntry("door_creak", Creak));
            m_dialogueAssets.Add(new DialogueAssetEntry("gate_open", GateOpen));
            m_dialogueAssets.Add(new DialogueAssetEntry("title_card", Card));

            // Refers to nothing.
            m_dialogueAssets.Add(new DialogueAssetEntry("lost", MakeGuid(99)));
            m_levels.Level = m_assets.Add("Village", "SceneDocument", 6);
            m_levels.Names.Add("Keeper");
            m_levels.Names.Add("Well");
            m_dialogueAssets.Add(new DialogueAssetEntry("village", m_levels.Level));
            m_self = m_assets.Add("Gate", "DialogueAsset", 7);
            Farewells = m_assets.Add("Farewells", "DialogueAsset", 8);
            m_dialogueAssets.Add(new DialogueAssetEntry("gate", m_self));
            m_dialogueAssets.Add(new DialogueAssetEntry("farewells", Farewells));
            m_actions.Add("Interact");
            m_actions.Add("Move");

            DialogueSpeaker keeper = new DialogueSpeaker
            {
                Id = "keeper",
                Entity = "Keeper",
            };

            keeper.Moods.Add(new DialogueMood("neutral", default));
            keeper.Moods.Add(new DialogueMood("worried", default));
            keeper.Clips.Add(Wave);
            keeper.Clips.Add(nod);
            Cast.Add(keeper);
            Cast.Add(new DialogueSpeaker
            {
                Id = "visitor",
            });

            string[] forms =
            [
                "show card <card:asset(TextureAsset)>",
                "greet <who:speaker>",
                "walk <who:entity> to <target:entity>",
            ];

            foreach (string text in forms)
            {
                DialogueCommandForm form = new DialogueCommandForm();
                Assert.True(DialogueFormat.ParseCommandForm(text, form, out string error), error);
                m_commands.Add(form);
            }

            m_provided.Add("seen_*");
            m_provided.Add("has_lamp");
            DialogueFileConversations other = new DialogueFileConversations
            {
                File = Farewells,
            };

            other.Conversations.Add("farewell");

            // A file's ids are its own.
            other.Conversations.Add("gate");
            m_otherFiles.Add(other);
            m_otherFlagsSet.Add("met_elsewhere");
        }

        public Guid Wave { get; }

        public Guid Creak { get; }

        public Guid GateOpen { get; }

        public Guid Card { get; }

        public Guid Farewells { get; }

        public List<DialogueSpeaker> Cast { get; } = [];

        public DialogueParse Check(string text, bool withCast = true, bool withAssets = true,
            bool withActions = true)
        {
            DialogueParse parse = new DialogueParse();
            DialogueFormat.ParseDialogue(text, m_commands, parse);
            DialogueCheckInputs inputs = new DialogueCheckInputs
            {
                Cast = withCast ? Cast : null,
                DialogueAssets = withAssets ? m_dialogueAssets : null,
                Commands = m_commands,
                ProvidedFlags = m_provided,
                Self = m_self,
                OtherFiles = m_otherFiles,
                OtherFlagsSet = m_otherFlagsSet,
                Assets = m_assets,
                Actions = withActions ? m_actions : null,
                Levels = m_levels,
            };

            DialogueChecks.CheckDialogue(parse, inputs);
            return parse;
        }
    }
}
