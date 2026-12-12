using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Dialogue;

/// What a step does. The runner walks a conversation's steps from the first; a step that waits (a
/// line, a choice, a wait, and what is told to wait) stops it until it is let go.
public enum DialogueStepKind : byte
{
    /// `Speaker` says the line `LineId` in `Mood`; waits for advance.
    Line,

    /// Offers the `Count` Answer steps that follow; waits for a choice.
    Choice,

    /// One answer, `LineId`; its statements start at `Next`.
    Answer,

    /// Goes on at `Next` (the end of a choice's answer, the end of an if's side).
    Skip,

    /// Goes on at `Next` unless `Flag` is set (is clear, with `Negate`).
    If,

    /// Sets `Flag`.
    Set,

    /// Clears `Flag`.
    Clear,

    /// Waits `Seconds`.
    Wait,

    /// `Speaker` plays the clip `Asset` (named `Name`) once; waits with `Waits`.
    Play,

    /// Plays the sound `Asset`, at `Speaker`'s entity when one is named.
    Sound,

    /// Fades in (`FadeIn`) or out over `Seconds` to `Color`.
    Fade,

    /// Plays the sequence `Asset`; waits with `Waits`.
    Sequence,

    /// Ends this conversation and plays the one named `Name`, in the dialogue file `Asset` (nil:
    /// this one).
    Jump,

    /// The declared command `Name` with its `Arguments`; waits with `Waits`, or leaves.
    Command,

    /// The conversation's end.
    End,
}

/// One argument of a declared command, converted to its kind by the cook.
[Serialized]
public sealed partial class DialogueArgument
{
    /// The form's name for it ("who").
    public string Name = string.Empty;

    /// As written (every kind keeps it).
    public string Text = string.Empty;

    public float Number;

    /// An asset kind's guid.
    public Guid Asset;

    /// An optional part (`[running]`) was written.
    public bool Present;
}

/// One compiled statement. Which fields mean anything depends on the kind (see each kind).
///
/// THE KIND IS CLAMPED ON READ, as the Beef's hand written body did: a step whose kind byte is not
/// one of ours reads as End, so a conversation from a newer cook stops rather than running a
/// statement nobody here understands.
[Serialized(1, true)]
public sealed partial class DialogueStep
{
    public DialogueStepKind Kind = DialogueStepKind.End;

    /// A cast id.
    public string Speaker = string.Empty;

    public string Mood = string.Empty;
    public string LineId = string.Empty;
    public string Flag = string.Empty;
    public bool Negate;

    /// A clip's, a conversation's or a command's name.
    public string Name = string.Empty;

    /// A jump's other dialogue file, by its name in the dialogue assets; empty: this one.
    public string File = string.Empty;

    public Guid Asset;

    /// A wait's, or a fade's length; below 0, the settings' default.
    public float Seconds = -1.0f;

    public bool Waits;
    public bool Leaves;
    public bool FadeIn;

    /// A fade names its colour; otherwise the settings'.
    public bool HasColor;
    public Float4 Color = new Float4(0.0f, 0.0f, 0.0f, 1.0f);

    /// Where a Skip, If or Answer goes on.
    public int Next = -1;

    /// A Choice's answers.
    public uint Count;

    /// The line of the source text it came from, for messages.
    public uint SourceLine;

    public List<DialogueArgument> Arguments = [];

    public DialogueStep()
    {
    }

    public DialogueStep(DialogueStepKind kind) => Kind = kind;

    public void AfterRead(uint readVersion)
    {
        _ = readVersion;
        if ((byte)Kind > (byte)DialogueStepKind.End)
        {
            Kind = DialogueStepKind.End;
        }
    }
}

/// A conversation: its id, the level its entity names are checked against (when it names one), and
/// its steps.
[Serialized]
public sealed partial class DialogueConversation
{
    public string Id = string.Empty;
    public string Level = string.Empty;
    public List<DialogueStep> Steps = [];
}

/// A line's or an answer's text by its id: apart from the steps, where a translation will go.
[Serialized]
public sealed partial class DialogueLineText
{
    public string Id = string.Empty;
    public string Text = string.Empty;

    public DialogueLineText()
    {
    }

    public DialogueLineText(string id, string text)
    {
        Id = id;
        Text = text;
    }
}

/// The runtime product: one dialogue file's conversations and texts, shared by every play.
public sealed class DialogueResource
{
    /// The cast its lines' speakers are from (a cooked DialogueCastSource).
    public Guid Cast;

    public List<DialogueConversation> Conversations { get; } = [];

    public List<DialogueLineText> Lines { get; } = [];

    /// The conversation `id`, or null.
    public DialogueConversation? Find(string id)
    {
        foreach (DialogueConversation conversation in Conversations)
        {
            if (conversation.Id == id)
            {
                return conversation;
            }
        }

        return null;
    }

    /// The text of the line or answer `id`; empty when it has none.
    public string Text(string id)
    {
        foreach (DialogueLineText line in Lines)
        {
            if (line.Id == id)
            {
                return line.Text;
            }
        }

        return string.Empty;
    }
}

/// The cooked form.
///
/// VERSION 1 is the port's own: the generator writes the body from these fields, where the Beef
/// wrote the keys by hand.
[Serialized(1)]
public sealed partial class DialogueSource
{
    public Guid Cast;
    public List<DialogueConversation> Conversations = [];
    public List<DialogueLineText> Lines = [];
}

/// Loads a cooked DialogueSource into a DialogueResource: its conversations and texts move in.
///
/// THE BEEF SWAPPED THE LISTS out of the stored record and deleted it; they are added to the
/// product's own here, which is the same move without an owner to transfer.
public sealed class DialogueFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<DialogueResource>();

    public Type CookedType => typeof(DialogueSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not DialogueSource source)
        {
            return null;
        }

        DialogueResource product = new DialogueResource
        {
            Cast = source.Cast,
        };

        product.Conversations.AddRange(source.Conversations);
        product.Lines.AddRange(source.Lines);
        return product;
    }
}
