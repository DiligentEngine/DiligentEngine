using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.PropertyAnimation;
using Diligent.Resource;
using Diligent.Sequencing;
using Diligent.Sequencing.Resource;
using Diligent.VFS;
using Dialogue;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Integration.Plugins;

/// A content database holding a cooked conversation (`talk`, parsed with the command `cue`), its
/// cast (the keeper played by "Keeper") and a sequence that walks its binding "keeper", and
/// "Cart" (no speaker), to X 10 over a second, which the conversation's `sequence walk` plays.
///
/// ITS OWN SCRATCH FOLDER per instance, since xunit runs classes in parallel and two beds on one
/// directory would read each other's files.
public sealed class DialogueStore : IDisposable
{
    /// The conversation the staging cases play: a fade out, the walk, a fade in and a line.
    public const string Staged = "conversation gate\n"
        + "fade out for 1\n"
        + "sequence walk and wait\n"
        + "fade in for 1\n"
        + "@ keeper: Done.\n";

    private readonly string m_dir;
    private readonly SerializableRegistry m_types = new SerializableRegistry();
    private readonly NativeFileSystem m_mount;
    private readonly DialogueFactory m_dialogues = new DialogueFactory();
    private readonly DialogueCastFactory m_casts = new DialogueCastFactory();
    private readonly SequenceFactory m_sequences = new SequenceFactory();

    public DialogueStore(string folder, string talk = Staged)
    {
        m_dir = folder;

        DialogueResources.RegisterAll();
        DialogueResources.RegisterAll(m_types);
        SequenceResources.RegisterAll();
        SequenceResources.RegisterAll(m_types);

        // What the plugin's load registers: the line track kind.
        SequenceTracks.Register<DialogueLineTrack>();
        m_types.Register(TypeId.Of(typeof(DialogueLineTrack).FullName!),
            () => new DialogueLineTrack());

        _ = RemoveDirectoryRecursive(m_dir);
        _ = CreateDirectory(m_dir);
        m_mount = new NativeFileSystem(m_dir);
        SerializerFactory serializers = (stream, mode) =>
            new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(m_mount, serializers, "asset", m_types);
        Group root = Database.RootGroup;

        Instance walkInstance = root.CreateInstance("walk", typeof(SequenceSource).FullName!)!;
        Walk = walkInstance.Id;
        SequenceSource walk = new SequenceSource();
        walk.Sequence.Bindings.Add(new SequenceBinding("keeper"));
        walk.Sequence.Tracks.Add(Move(0));

        // A second part named for no speaker: the level entity of that name (a prop).
        walk.Sequence.Bindings.Add(new SequenceBinding("Cart"));
        walk.Sequence.Tracks.Add(Move(1));
        walk.Sequence.Duration = 1.0f;
        Assert.True(walkInstance.WriteObject(walk).IsOk);

        Instance castInstance = root.CreateInstance("cast",
            typeof(DialogueCastSource).FullName!)!;
        DialogueCastSource cast = new DialogueCastSource();
        cast.Speakers.Add(new DialogueSpeaker
        {
            Id = "keeper",
            ShownName = "The Keeper",
            Entity = "Keeper",
        });
        Assert.True(castInstance.WriteObject(cast).IsOk);
        CastId = castInstance.Id;

        DialogueCommandForm cue = new DialogueCommandForm();
        Assert.True(DialogueFormat.ParseCommandForm("cue <event:text> waits", cue,
            out string error), error);
        DialogueCommandForm[] forms = [cue];
        DialogueParse parse = new DialogueParse();
        DialogueFormat.ParseDialogue(talk, forms, parse);
        Assert.True(parse.Ok);

        // What the cook resolves through the dialogue assets.
        foreach (DialogueStep step in parse.Conversations[0].Steps)
        {
            if (step.Kind == DialogueStepKind.Sequence)
            {
                step.Asset = Walk;
            }
        }

        Instance gateInstance = root.CreateInstance("gate", typeof(DialogueSource).FullName!)!;
        Gate = gateInstance.Id;
        DialogueSource source = new DialogueSource
        {
            Cast = castInstance.Id,
        };

        source.Conversations.AddRange(parse.Conversations);
        source.Lines.AddRange(parse.Lines);
        Assert.True(gateInstance.WriteObject(source).IsOk);

        Resources = new ResourceManager(Database);
        Resources.AddFactory(m_dialogues);
        Resources.AddFactory(m_casts);
        Resources.AddFactory(m_sequences);
    }

    public ResourceManager Resources { get; }

    /// Where a case authors more (a sequence of its own).
    public ContentDatabase Database { get; }

    public Guid Gate { get; }

    public Guid CastId { get; }

    public Guid Walk { get; }

    public void Dispose()
    {
        Resources.Dispose();
        _ = RemoveDirectoryRecursive(m_dir);
    }

    /// X from 0 to 10 over one second, on `binding`.
    private static PropertySequenceTrack Move(int binding)
    {
        PropertySequenceTrack move = new PropertySequenceTrack { Binding = binding };
        move.Property.Target = TrackTargets.Transform;
        move.Property.PropertyPath = "Position";
        move.Property.Kind = TrackValueKind.Float3;
        move.Property.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        move.Property.Channels[0].AddKey(new CurveKey(1.0f, 10.0f));
        return move;
    }
}
