using System;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;

namespace Dialogue.Tests;

/// The compiled dialogue file and the cast: each reads back as written, a resource finds a
/// conversation and a line's text by id, a cast a speaker and a mood, and a speaker's fields are
/// reflected for the inspector.
public class DialogueModelTests
{
    private static void RoundTrip(ISerializable written, ISerializable read)
    {
        MemoryStream stream = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
        written.Serialize(writer);
        Assert.True(writer.IsOk);

        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));

        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        read.Serialize(reader);
        Assert.True(reader.IsOk);
    }

    private static Guid MakeGuid(byte seed) =>
        new Guid(seed, seed, 0, 0, 0, 0, 0, 0, 0, 0, seed);

    [Fact]
    public void ACompiledDialogueFileReadsBackAsItWasWritten()
    {
        DialogueSource written = new DialogueSource
        {
            Cast = MakeGuid(41),
        };

        DialogueConversation talk = new DialogueConversation
        {
            Id = "gate_talk",
            Level = "Levels/Village",
        };

        written.Conversations.Add(talk);

        DialogueStep line = new DialogueStep(DialogueStepKind.Line)
        {
            Speaker = "keeper",
            Mood = "worried",
            LineId = "gate_talk.1",
            SourceLine = 2,
        };

        talk.Steps.Add(line);

        DialogueStep test = new DialogueStep(DialogueStepKind.If)
        {
            Flag = "met_keeper",
            Negate = true,
            Next = 4,
        };

        talk.Steps.Add(test);

        DialogueStep fade = new DialogueStep(DialogueStepKind.Fade)
        {
            Seconds = 1.5f,
            HasColor = true,
            Color = new Float4(1.0f, 1.0f, 1.0f, 1.0f),
        };

        talk.Steps.Add(fade);

        DialogueStep command = new DialogueStep(DialogueStepKind.Command)
        {
            Name = "move",
            Waits = true,
        };

        command.Arguments.Add(new DialogueArgument
        {
            Name = "who",
            Text = "Grey Cat",
        });

        command.Arguments.Add(new DialogueArgument
        {
            Name = "running",
            Present = true,
        });

        talk.Steps.Add(command);
        talk.Steps.Add(new DialogueStep(DialogueStepKind.End));
        written.Lines.Add(new DialogueLineText("gate_talk.1",
            "The gate has been quiet since dawn."));

        DialogueSource read = new DialogueSource();
        RoundTrip(written, read);
        Assert.Equal(written.Cast, read.Cast);
        DialogueConversation back = Assert.Single(read.Conversations);
        Assert.Equal("gate_talk", back.Id);
        Assert.Equal("Levels/Village", back.Level);
        Assert.Equal(5, back.Steps.Count);
        Assert.Equal(DialogueStepKind.Line, back.Steps[0].Kind);
        Assert.Equal("keeper", back.Steps[0].Speaker);
        Assert.Equal("worried", back.Steps[0].Mood);
        Assert.Equal(2u, back.Steps[0].SourceLine);
        Assert.True(back.Steps[1].Negate);
        Assert.Equal(4, back.Steps[1].Next);
        Assert.Equal(1.5f, back.Steps[2].Seconds, 1e-5f);
        Assert.True(back.Steps[2].HasColor);
        Assert.Equal(1.0f, back.Steps[2].Color.X);
        Assert.True(back.Steps[3].Waits);
        Assert.Equal(2, back.Steps[3].Arguments.Count);
        Assert.Equal("Grey Cat", back.Steps[3].Arguments[0].Text);
        Assert.True(back.Steps[3].Arguments[1].Present);
        Assert.Equal(DialogueStepKind.End, back.Steps[4].Kind);
        Assert.Equal("The gate has been quiet since dawn.", Assert.Single(read.Lines).Text);
    }

    [Fact]
    public void AStepWithAKindFromNowhereReadsAsTheEnd()
    {
        // THE PORT'S OWN CASE for the clamp the Beef's hand written body did inline: the kind is a
        // byte on the wire, so a file from a newer cook stops rather than running a statement this
        // engine does not know.
        DialogueSource written = new DialogueSource();
        DialogueConversation talk = new DialogueConversation
        {
            Id = "talk",
        };

        written.Conversations.Add(talk);
        talk.Steps.Add(new DialogueStep((DialogueStepKind)200));

        DialogueSource read = new DialogueSource();
        RoundTrip(written, read);
        Assert.Equal(DialogueStepKind.End,
            Assert.Single(Assert.Single(read.Conversations).Steps).Kind);
    }

    [Fact]
    public void AResourceFindsAConversationAndALinesTextById()
    {
        DialogueResource resource = new DialogueResource();
        DialogueConversation first = new DialogueConversation
        {
            Id = "first",
        };

        resource.Conversations.Add(first);

        DialogueConversation second = new DialogueConversation
        {
            Id = "second",
        };

        resource.Conversations.Add(second);
        resource.Lines.Add(new DialogueLineText("first.1", "Hello."));
        Assert.Same(second, resource.Find("second"));
        Assert.Null(resource.Find("third"));
        Assert.Equal("Hello.", resource.Text("first.1"));
        Assert.Equal(string.Empty, resource.Text("first.2"));
    }

    [Fact]
    public void ACastReadsBackAsItWasWrittenAndFindsASpeakerAndAMood()
    {
        DialogueCastSource written = new DialogueCastSource();
        DialogueSpeaker keeper = new DialogueSpeaker
        {
            Id = "keeper",
            ShownName = "The Keeper",
            PlateColor = new Float4(0.2f, 0.4f, 0.6f, 1.0f),
            Entity = "Keeper",
        };

        written.Speakers.Add(keeper);
        keeper.Moods.Add(new DialogueMood("neutral", default));
        keeper.Moods.Add(new DialogueMood("worried", MakeGuid(7)));
        keeper.Clips.Add(MakeGuid(8));

        DialogueSpeaker narrator = new DialogueSpeaker
        {
            Id = "narrator",
            Plate = false,
        };

        written.Speakers.Add(narrator);

        DialogueCastSource read = new DialogueCastSource();
        RoundTrip(written, read);
        Assert.Equal(2, read.Speakers.Count);
        DialogueSpeaker back = read.Speakers[0];
        Assert.Equal("The Keeper", back.ShownName);
        Assert.Equal(0.4f, back.PlateColor.Y, 1e-5f);
        Assert.Equal(2, back.Moods.Count);
        Assert.Equal(MakeGuid(7), back.Moods[1].Portrait);
        Assert.Equal(MakeGuid(8), Assert.Single(back.Clips));
        Assert.Equal("Keeper", back.Entity);
        Assert.False(read.Speakers[1].Plate);

        DialogueCastResource cast = new DialogueCastResource();
        cast.Speakers.AddRange(read.Speakers);
        DialogueSpeaker? found = cast.Find("keeper");
        Assert.NotNull(found);
        Assert.NotNull(found.FindMood("worried"));
        Assert.Null(found.FindMood("angry"));
        Assert.Null(cast.Find("stranger"));
    }

    [Fact]
    public void ASpeakersFieldsAreReflectedForTheInspector()
    {
        string[] names =
        [
            "Id", "ShownName", "Plate", "PlateColor", "Moods", "Portrait", "Clips", "Talk",
            "Voice", "Entity",
        ];

        foreach (string name in names)
        {
            Assert.NotNull(typeof(DialogueSpeaker).GetField(name));
        }

        Assert.NotNull(typeof(DialogueMood).GetField("Portrait"));
    }
}
