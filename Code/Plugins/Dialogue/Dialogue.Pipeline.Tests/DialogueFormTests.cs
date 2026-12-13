using Xunit;

namespace Dialogue.Tests;

/// A declared command's form: its literal words, arguments and optional parts, every kind, a
/// default, how it waits, and what is not a form, refused with why.
public class DialogueFormTests
{
    [Fact]
    public void AFormsLiteralWordsArgumentsAndOptionalParts()
    {
        DialogueCommandForm move =
            Parsed("move <who:entity> to <target:entity> [running] [and wait]");
        Assert.Equal("move", move.Name);
        Assert.Equal(DialogueCommandWait.Never, move.Wait);
        Assert.Equal(2u, move.GroupCount);
        Assert.Equal(2u, move.WaitGroup);
        Assert.Equal(7, move.Parts.Count);
        Assert.True(move.Parts[0].Literal);
        Assert.False(move.Parts[1].Literal);
        Assert.Equal("who", move.Parts[1].Name);
        Assert.Equal(DialogueArgumentKind.Entity, move.Parts[1].Kind);
        Assert.Equal("to", move.Parts[2].Word);
        Assert.Equal("running", move.Parts[4].Word);
        Assert.Equal(1u, move.Parts[4].Group);
    }

    [Fact]
    public void EveryKindADefaultAndHowACommandWaits()
    {
        DialogueCommandForm camera = Parsed("camera <target:entity> [for <seconds:number=2>]");
        Assert.Equal(4, camera.Parts.Count);
        Assert.Equal(DialogueArgumentKind.Number, camera.Parts[3].Kind);
        Assert.True(camera.Parts[3].HasDefault);
        Assert.Equal("2", camera.Parts[3].DefaultValue);

        DialogueCommandForm shake = Parsed("shake <how:gentle|strong|violent>");
        Assert.Equal(3, shake.Parts[1].Choices.Count);
        Assert.Equal(DialogueArgumentKind.OneOf, shake.Parts[1].Kind);
        Assert.Equal("violent", shake.Parts[1].Choices[2]);

        DialogueCommandForm fight = Parsed("fight <foe:list(foes)> leaves");
        Assert.Equal(DialogueCommandWait.Leaves, fight.Wait);
        Assert.Equal(DialogueArgumentKind.List, fight.Parts[1].Kind);
        Assert.Equal("foes", fight.Parts[1].ListName);

        DialogueCommandForm show = Parsed("show card <card:asset(TextureAsset)> waits");
        Assert.Equal("show card", show.Name);
        Assert.Equal(DialogueCommandWait.Always, show.Wait);
        Assert.Equal(DialogueArgumentKind.Asset, show.Parts[2].Kind);
        Assert.Equal("TextureAsset", show.Parts[2].AssetType);

        DialogueCommandForm note = Parsed("note <who:speaker> <what:flag> <tag:word> <text:text>");
        Assert.Equal(DialogueArgumentKind.Speaker, note.Parts[1].Kind);
        Assert.Equal(DialogueArgumentKind.Flag, note.Parts[2].Kind);
        Assert.Equal(DialogueArgumentKind.Word, note.Parts[3].Kind);
        Assert.Equal(DialogueArgumentKind.Text, note.Parts[4].Kind);
    }

    [Fact]
    public void WhatIsNotAFormIsRefusedAndWhy()
    {
        string[] refused =
        [
            string.Empty,

            // No name first.
            "<who:entity> waves",

            // A group not closed.
            "wave [at <who:entity>",

            // A close with nothing open.
            "wave at <who:entity>]",

            // A group in a group.
            "wave [at [<who:entity>]]",

            // A group in a group, with every bracket matched but one.
            "wave [at [<who:entity>]",

            // An empty group.
            "wave []",

            // No kind.
            "wave <who>",

            // An unknown kind.
            "wave <who:person>",

            // An argument not closed.
            "wave <who:entity",

            // A name of two words.
            "wave <a b:entity>",

            // Two of one name.
            "wave <who:entity> <who:entity>",

            // An empty choice.
            "wave <how:slow|>",

            // A default outside an optional part.
            "wave <who:entity=Cat>",

            // A number's default not a number.
            "wave [for <s:number=soon>]",

            // Waits two ways.
            "wave [and wait] waits",

            "@ <who:speaker>",
        ];

        foreach (string text in refused)
        {
            _ = Refusal(text);
        }

        // A group opened inside another is refused for itself, not for a stray `]` after it.
        Assert.Contains("holds no other", Refusal("wave [at [<who:entity>]"),
            System.StringComparison.Ordinal);
        Assert.Contains("play", Refusal("play <who:entity> loudly"),
            System.StringComparison.Ordinal);
    }

    private static DialogueCommandForm Parsed(string text)
    {
        DialogueCommandForm form = new DialogueCommandForm();
        Assert.True(DialogueFormat.ParseCommandForm(text, form, out string error), error);
        return form;
    }

    private static string Refusal(string text)
    {
        DialogueCommandForm form = new DialogueCommandForm();
        Assert.False(DialogueFormat.ParseCommandForm(text, form, out string error), text);
        Assert.NotEqual(string.Empty, error);
        return error;
    }
}
