using System;
using System.Collections.Generic;
using Xunit;

namespace Dialogue.Tests;

/// A dialogue file's text into conversations: lines, choices and ifs compiled to jumps, the
/// built-in statements, declared commands matched by their forms, and every problem at its line.
public class DialogueParseTests
{
    [Fact]
    public void LinesWithASpeakerAndAMoodCommentsAndBlankLinesLeftOut()
    {
        DialogueParse parse = Parse("# the keeper at the gate\n"
            + "conversation gate_talk\n"
            + "\n"
            + "@ keeper worried: The gate has been quiet since dawn.\n"
            + "   @ visitor: Press {Interact} to knock. #1 on the list.\n"
            + "@ keeper: Time: half past. #line:keeper_time\n");
        DialogueConversation talk = Only(parse);
        Assert.Equal("gate_talk", talk.Id);
        Assert.Equal(string.Empty, talk.Level);
        Assert.Equal(4, talk.Steps.Count);
        Assert.Equal(DialogueStepKind.Line, talk.Steps[0].Kind);
        Assert.Equal("keeper", talk.Steps[0].Speaker);
        Assert.Equal("worried", talk.Steps[0].Mood);
        Assert.Equal("gate_talk.1", talk.Steps[0].LineId);
        Assert.Equal(4u, talk.Steps[0].SourceLine);
        Assert.Equal(string.Empty, talk.Steps[1].Mood);
        Assert.Equal("keeper_time", talk.Steps[2].LineId);
        Assert.Equal(DialogueStepKind.End, talk.Steps[3].Kind);
        Assert.Equal("The gate has been quiet since dawn.", Text(parse, "gate_talk.1"));
        Assert.Equal("Press {Interact} to knock. #1 on the list.", Text(parse, "gate_talk.2"));
        Assert.Equal("Time: half past.", Text(parse, "keeper_time"));
    }

    [Fact]
    public void AConversationNamesItsLevelAndAFileHoldsSeveral()
    {
        DialogueParse parse = Parse("conversation first in village\n"
            + "@ keeper: One.\n"
            + "conversation second\n"
            + "@ keeper: Two.\n");
        Assert.True(parse.Ok);
        Assert.Equal(2, parse.Conversations.Count);
        Assert.Equal("village", parse.Conversations[0].Level);
        Assert.Equal("second.1", parse.Conversations[1].Steps[0].LineId);

        // The level is a dialogue asset's name, one word; nothing else follows `in`.
        DialogueParse spaced = Parse("conversation square in Old Village\n"
            + "@ keeper: Here.\n"
            + "conversation alone in\n");
        Assert.True(HasProblem(spaced, 1, "the level a dialogue asset's name"));
        Assert.True(HasProblem(spaced, 3, "the level a dialogue asset's name"));
    }

    [Fact]
    public void AChoiceCompilesToItsAnswersTableThenEachAnswersStatements()
    {
        DialogueParse parse = Parse("conversation ask\n"
            + "choice\n"
            + "  > Who are you?\n"
            + "    @ keeper: The keeper.\n"
            + "  > Goodbye. #line:bye\n"
            + "end\n"
            + "@ keeper: Well then.\n");
        DialogueConversation ask = Only(parse);

        // Choice, Answer, Answer, [Line, Skip], [Skip], Line, End
        Assert.Equal(8, ask.Steps.Count);
        Assert.Equal(DialogueStepKind.Choice, ask.Steps[0].Kind);
        Assert.Equal(2u, ask.Steps[0].Count);
        Assert.Equal(DialogueStepKind.Answer, ask.Steps[1].Kind);
        Assert.Equal("ask.1", ask.Steps[1].LineId);
        Assert.Equal(3, ask.Steps[1].Next);
        Assert.Equal("bye", ask.Steps[2].LineId);
        Assert.Equal(5, ask.Steps[2].Next);
        Assert.Equal(DialogueStepKind.Line, ask.Steps[3].Kind);
        Assert.Equal("ask.2", ask.Steps[3].LineId);
        Assert.Equal(DialogueStepKind.Skip, ask.Steps[4].Kind);
        Assert.Equal(6, ask.Steps[4].Next);
        Assert.Equal(DialogueStepKind.Skip, ask.Steps[5].Kind);
        Assert.Equal(6, ask.Steps[5].Next);
        Assert.Equal(DialogueStepKind.Line, ask.Steps[6].Kind);
        Assert.Equal("Who are you?", Text(parse, "ask.1"));
        Assert.Equal("Goodbye.", Text(parse, "bye"));
    }

    [Fact]
    public void AnIfWithAndWithoutElseAndBlocksNestedInAnAnswer()
    {
        DialogueParse parse = Parse("conversation branch\n"
            + "if not met\n"
            + "  set met\n"
            + "else\n"
            + "  clear met\n"
            + "end\n"
            + "choice\n"
            + "> Ask\n"
            + "  if met\n"
            + "    @ keeper: Again?\n"
            + "  end\n"
            + "end\n");
        DialogueConversation branch = Only(parse);

        // 0 If, 1 Set, 2 Skip, 3 Clear, 4 Choice, 5 Answer, 6 If, 7 Line, 8 Skip, 9 End
        Assert.Equal(10, branch.Steps.Count);
        Assert.Equal(DialogueStepKind.If, branch.Steps[0].Kind);
        Assert.True(branch.Steps[0].Negate);
        Assert.Equal("met", branch.Steps[0].Flag);
        Assert.Equal(3, branch.Steps[0].Next);
        Assert.Equal(DialogueStepKind.Set, branch.Steps[1].Kind);
        Assert.Equal(DialogueStepKind.Skip, branch.Steps[2].Kind);
        Assert.Equal(4, branch.Steps[2].Next);
        Assert.Equal(DialogueStepKind.Clear, branch.Steps[3].Kind);
        Assert.Equal(6, branch.Steps[5].Next);
        Assert.Equal(DialogueStepKind.If, branch.Steps[6].Kind);
        Assert.False(branch.Steps[6].Negate);
        Assert.Equal(8, branch.Steps[6].Next);
        Assert.Equal(DialogueStepKind.Skip, branch.Steps[8].Kind);
        Assert.Equal(9, branch.Steps[8].Next);
    }

    [Fact]
    public void TheBuiltInStatements()
    {
        DialogueParse parse = Parse("conversation staged\n"
            + "wait 1.5\n"
            + "play keeper Wave Hello and wait\n"
            + "play keeper Nod\n"
            + "sound door_creak at keeper\n"
            + "sound wind\n"
            + "fade out\n"
            + "fade in for 0.5 #FFFFFF\n"
            + "sequence gate_open and wait\n"
            + "jump farewell\n"
            + "jump farewell in farewells\n");
        DialogueConversation staged = Only(parse);
        Assert.Equal(11, staged.Steps.Count);
        Assert.Equal(DialogueStepKind.Wait, staged.Steps[0].Kind);
        Assert.Equal(1.5f, staged.Steps[0].Seconds, 1e-5f);
        Assert.Equal(DialogueStepKind.Play, staged.Steps[1].Kind);
        Assert.Equal("keeper", staged.Steps[1].Speaker);
        Assert.Equal("Wave Hello", staged.Steps[1].Name);
        Assert.True(staged.Steps[1].Waits);
        Assert.False(staged.Steps[2].Waits);
        Assert.Equal(DialogueStepKind.Sound, staged.Steps[3].Kind);
        Assert.Equal("door_creak", staged.Steps[3].Name);
        Assert.Equal("keeper", staged.Steps[3].Speaker);
        Assert.Equal(string.Empty, staged.Steps[4].Speaker);
        Assert.Equal(DialogueStepKind.Fade, staged.Steps[5].Kind);
        Assert.False(staged.Steps[5].FadeIn);
        Assert.True(staged.Steps[5].Seconds < 0.0f, "the settings' length");
        Assert.False(staged.Steps[5].HasColor);
        Assert.True(staged.Steps[6].FadeIn);
        Assert.Equal(0.5f, staged.Steps[6].Seconds, 1e-5f);
        Assert.True(staged.Steps[6].HasColor);
        Assert.Equal(1.0f, staged.Steps[6].Color.Z, 1e-5f);
        Assert.Equal(1.0f, staged.Steps[6].Color.W, 1e-5f);
        Assert.Equal(DialogueStepKind.Sequence, staged.Steps[7].Kind);
        Assert.Equal("gate_open", staged.Steps[7].Name);
        Assert.True(staged.Steps[7].Waits);
        Assert.Equal(DialogueStepKind.Jump, staged.Steps[8].Kind);
        Assert.Equal("farewell", staged.Steps[8].Name);
        Assert.Equal(string.Empty, staged.Steps[8].File);
        Assert.Equal(DialogueStepKind.Jump, staged.Steps[9].Kind);
        Assert.Equal("farewell", staged.Steps[9].Name);
        Assert.Equal("farewells", staged.Steps[9].File);
    }

    [Fact]
    public void ADeclaredCommandsArgumentsRunToTheNextLiteralWord()
    {
        DialogueParse parse = Parse("conversation walk\n"
            + "move Grey Cat to Player running and wait\n"
            + "move Player to Old Well 01\n"
            + "camera Old Well 01 for 2.5\n"
            + "camera Garden Gate\n"
            + "move Player to \"Path to Mill\"\n"
            + "move \"Path to Mill\" to Player\n");
        DialogueConversation walk = Only(parse);
        Assert.Equal(7, walk.Steps.Count);
        DialogueStep cat = walk.Steps[0];
        Assert.Equal(DialogueStepKind.Command, cat.Kind);
        Assert.Equal("move", cat.Name);
        Assert.Equal("Grey Cat", Argument(cat, "who").Text);
        Assert.Equal("Player", Argument(cat, "target").Text);
        Assert.True(Argument(cat, "running").Present);
        Assert.True(cat.Waits);
        DialogueStep well = walk.Steps[1];
        Assert.Equal("Old Well 01", Argument(well, "target").Text);
        Assert.False(Argument(well, "running").Present);
        Assert.False(well.Waits);
        Assert.Equal("Old Well 01", Argument(walk.Steps[2], "target").Text);
        Assert.Equal(2.5f, Argument(walk.Steps[2], "seconds").Number, 1e-5f);
        Assert.Equal(2.0f, Argument(walk.Steps[3], "seconds").Number, 1e-5f);
        Assert.False(Argument(walk.Steps[3], "seconds").Present);
        Assert.Equal("Path to Mill", Argument(walk.Steps[4], "target").Text);
        Assert.Equal("Path to Mill", Argument(walk.Steps[5], "who").Text);
    }

    [Fact]
    public void CommandsOfTwoWordsChoicesAndHowACommandWaitsOrLeaves()
    {
        DialogueParse parse = Parse("conversation reward\n"
            + "give item Brass Key\n"
            + "give item Apple 3\n"
            + "give coins silver 12\n"
            + "shake strong\n"
            + "cue lights dim\n"
            + "fight Grey Wolf\n");
        DialogueConversation reward = Only(parse);
        Assert.Equal(7, reward.Steps.Count);
        Assert.Equal("give item", reward.Steps[0].Name);
        Assert.Equal("Brass Key", Argument(reward.Steps[0], "item").Text);
        Assert.Equal(1.0f, Argument(reward.Steps[0], "count").Number, 1e-5f);

        // The fewest words that let the rest match: the optional count takes the 3.
        Assert.Equal("Apple", Argument(reward.Steps[1], "item").Text);
        Assert.Equal(3.0f, Argument(reward.Steps[1], "count").Number, 1e-5f);
        Assert.Equal("give coins", reward.Steps[2].Name);
        Assert.Equal("silver", Argument(reward.Steps[2], "purse").Text);
        Assert.Equal(12.0f, Argument(reward.Steps[2], "count").Number, 1e-5f);
        Assert.Equal("strong", Argument(reward.Steps[3], "how").Text);
        Assert.True(reward.Steps[4].Waits);
        Assert.Equal("lights dim", Argument(reward.Steps[4], "event").Text);
        Assert.True(reward.Steps[5].Leaves);
        Assert.False(reward.Steps[5].Waits);
    }

    [Fact]
    public void AQuotedWordIsNeverAFormsLiteralWord()
    {
        DialogueParse parse = Parse("conversation quoted\n"
            + "move Player \"to\" Old Well\n");
        Assert.False(parse.Ok);
        Assert.True(HasProblem(parse, 2, "the nearest is `move"));
    }

    [Fact]
    public void AJumpNamesAnotherFileByOneWord()
    {
        DialogueParse parse = Parse("conversation gate\n"
            + "jump farewell in far-wells\n");
        Assert.True(HasProblem(parse, 2,
            "names a dialogue file by its dialogue asset's name, a word"));
    }

    [Fact]
    public void EveryProblemAtItsLine()
    {
        DialogueParse parse = Parse(
            "@ keeper: Before any conversation.\n"      // 1
            + "conversation trouble\n"                  // 2
            + "@ keeper Hello there\n"                  // 3: no colon
            + "@ keeper:\n"                             // 4: says nothing
            + "@ two words here: Hi\n"                  // 5: three words
            + "> An answer alone\n"                     // 6
            + "else\n"                                  // 7
            + "end\n"                                   // 8
            + "choice\n"                                // 9: no answers
            + "end\n"                                   // 10
            + "wait soon\n"                             // 11
            + "fade sideways\n"                         // 12
            + "fade in #12345\n"                        // 13
            + "shake wildly\n"                          // 14
            + "dance a jig\n"                           // 15
            + "move Player to \"Unclosed\n"             // 16
            + "if\n"                                    // 17
            + "end\n"                                   // 18
            + "choice\n"                                // 19: not closed
            + "> Leave\n"                               // 20
            + "conversation trouble\n"                  // 21: a second
            + "if met\n"                                // 22: not closed
            + "@ keeper: Hi. #line:same\n"              // 23
            + "@ keeper: Hi. #line:same\n");            // 24
        Assert.False(parse.Ok);
        Assert.True(HasProblem(parse, 1, "before any"));
        Assert.True(HasProblem(parse, 3, "a line is"));
        Assert.True(HasProblem(parse, 4, "says nothing"));
        Assert.True(HasProblem(parse, 5, "a line is"));
        Assert.True(HasProblem(parse, 6, "outside a choice"));
        Assert.True(HasProblem(parse, 7, "outside an `if`"));
        Assert.True(HasProblem(parse, 8, "nothing open"));
        Assert.True(HasProblem(parse, 9, "needs"));
        Assert.True(HasProblem(parse, 11, "`wait` is"));
        Assert.True(HasProblem(parse, 12, "`fade` is"));
        Assert.True(HasProblem(parse, 13, "colour"));
        Assert.True(HasProblem(parse, 14, "the nearest is `shake"));
        Assert.True(HasProblem(parse, 15, "`dance` is no statement"));
        Assert.True(HasProblem(parse, 16, "quote"));
        Assert.True(HasProblem(parse, 17, "`if [not] <flag>`"));
        Assert.True(HasProblem(parse, 19, "not closed by `end`"));
        Assert.True(HasProblem(parse, 21, "a second conversation"));
        Assert.True(HasProblem(parse, 22, "not closed by `end`"));
        Assert.True(HasProblem(parse, 24, "a second line"));
        for (int i = 1; i < parse.Problems.Count; i++)
        {
            Assert.True(parse.Problems[i - 1].Line <= parse.Problems[i].Line);
        }
    }

    [Fact]
    public void AnEmptyFileHasNothingAndNoProblem()
    {
        DialogueParse parse = Parse("# nothing yet\n\n");
        Assert.True(parse.Ok);
        Assert.Empty(parse.Conversations);
    }

    private static DialogueParse Parse(string text)
    {
        string[] texts =
        [
            "move <who:entity> to <target:entity> [running] [and wait]",
            "camera <target:entity> [for <seconds:number=2>]",
            "shake <how:gentle|strong|violent> [for <seconds:number=1>]",
            "fight <foe:list(foes)> leaves",
            "give item <item:list(items)> [<count:number=1>]",
            "give coins <purse:copper|silver|gold> <count:number>",
            "cue <event:text> waits",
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
        return parse;
    }

    /// The one conversation of a file that must parse cleanly.
    private static DialogueConversation Only(DialogueParse parse)
    {
        foreach (DialogueProblem problem in parse.Problems)
        {
            Assert.Fail($"{problem.Line}: {problem.Message}");
        }

        return Assert.Single(parse.Conversations);
    }

    private static DialogueArgument Argument(DialogueStep step, string name)
    {
        foreach (DialogueArgument argument in step.Arguments)
        {
            if (argument.Name == name)
            {
                return argument;
            }
        }

        Assert.Fail($"no argument {name}");
        return new DialogueArgument();
    }

    /// Whether a problem at `line` says something containing `words`.
    private static bool HasProblem(DialogueParse parse, uint line, string words)
    {
        foreach (DialogueProblem problem in parse.Problems)
        {
            if ((problem.Line == line) && problem.Message.Contains(words, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string Text(DialogueParse parse, string id)
    {
        foreach (DialogueLineText line in parse.Lines)
        {
            if (line.Id == id)
            {
                return line.Text;
            }
        }

        return string.Empty;
    }
}
