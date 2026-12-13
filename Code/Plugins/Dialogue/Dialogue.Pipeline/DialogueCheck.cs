using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Dialogue;

/// One of the project's dialogue assets: the name a conversation calls it by, and the asset.
[DisplayName("Dialogue Asset")]
[Serialized]
public sealed partial class DialogueAssetEntry
{
    [DisplayName("Name")]
    [Description("What a conversation calls the asset by: one word")]
    public string Name = string.Empty;

    [DisplayName("Asset")]
    public Guid Asset;

    public DialogueAssetEntry()
    {
    }

    public DialogueAssetEntry(string name, Guid asset)
    {
        Name = name;
        Asset = asset;
    }
}

/// The project's assets as the checks see them, by guid.
///
/// THE BEEF FILLED A CALLER'S STRING; these return one, since a C# string is a value and the
/// out parameter bought nothing here.
public interface IDialogueAssets
{
    /// The name of the asset `id`; empty when there is none.
    string NameOf(Guid id);

    /// The type of the asset `id` ("AudioClipAsset"); empty when there is none.
    ///
    /// NAMED AssetTypeOf, not the Beef's TypeOf: CA1716 refuses an interface member named for a
    /// reserved word, since a caller in another language cannot spell the override.
    string AssetTypeOf(Guid id);
}

/// The project's levels as the checks see them.
public interface IDialogueLevels
{
    /// The names of the entities in the scene `level`; null when it does not load.
    IReadOnlyList<string>? EntityNames(Guid level);
}

/// Another dialogue file's conversations, which a jump into it may name.
public sealed class DialogueFileConversations
{
    /// Its DialogueAsset.
    public Guid File;

    public List<string> Conversations { get; } = [];
}

/// What the checks read beyond the file itself. Everything it names is BORROWED.
public sealed class DialogueCheckInputs
{
    /// Null: the file names no cast.
    public IReadOnlyList<DialogueSpeaker>? Cast;

    /// Null: the file names no dialogue assets.
    public IReadOnlyList<DialogueAssetEntry>? DialogueAssets;

    /// This file's DialogueAsset; nil when it has none yet.
    public Guid Self;

    /// Null: the assets' names and types are not checked.
    public IDialogueAssets? Assets;

    /// The input maps' actions; null: the project has no input map.
    public IReadOnlyList<string>? Actions;

    /// Null: a level's entities are not checked.
    public IDialogueLevels? Levels;

    /// The declared commands the file was parsed with.
    public IReadOnlyList<DialogueCommandForm> Commands { get; set; } = [];

    /// Names, or prefixes ending in `*`.
    public IReadOnlyList<string> ProvidedFlags { get; set; } = [];

    /// The project's other dialogue files.
    public IReadOnlyList<DialogueFileConversations> OtherFiles { get; set; } = [];

    /// The flags the other files' `set` and `clear` write.
    public IReadOnlyList<string> OtherFlagsSet { get; set; } = [];
}

/// The cook's checks of a parsed dialogue file: what the parser cannot know, against the project.
/// Conversation and line ids are a file's own: a script plays a conversation through its file's
/// asset, so two files may use the same ids; a jump into another file names it by its dialogue
/// asset.
public static class DialogueChecks
{
    /// The asset types `sound` and `sequence` take.
    public static readonly string[] SoundAssetTypes = ["AudioClipAsset", "SoundCueAsset"];

    public static readonly string[] SequenceAssetTypes = ["SequenceAsset"];

    /// The asset types a conversation's level takes.
    public static readonly string[] LevelAssetTypes = ["SceneDocument"];

    /// The asset types `jump ... in` takes.
    public static readonly string[] DialogueFileAssetTypes = ["DialogueAsset"];

    /// Checks `parse` and adds every problem to it, by line; resolves the clips, sounds and
    /// sequences its steps name into their `Asset`.
    public static void CheckDialogue(DialogueParse parse, DialogueCheckInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(parse);

        Checker checker = new Checker(parse, inputs);
        checker.Run();
        parse.SortProblems();
    }

    /// Whether `flag` is one of `provided`: named, or under a prefix written `prefix*`.
    public static bool IsProvidedFlag(string flag, IReadOnlyList<string> provided)
    {
        ArgumentNullException.ThrowIfNull(provided);

        foreach (string name in provided)
        {
            bool matched = name.EndsWith('*')
                ? flag.StartsWith(name[..^1], StringComparison.Ordinal)
                : (flag == name);
            if (matched)
            {
                return true;
            }
        }

        return false;
    }

    /// What a parsed file contributes to the others' checks: its conversations, and the flags it
    /// writes and reads (each once), appended to the lists.
    public static void CollectDialogueFacts(DialogueParse parse, List<string> conversations,
        List<string> flagsSet, List<string> flagsRead)
    {
        ArgumentNullException.ThrowIfNull(parse);
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(flagsSet);
        ArgumentNullException.ThrowIfNull(flagsRead);

        foreach (DialogueConversation conversation in parse.Conversations)
        {
            if (conversation.Id.Length != 0)
            {
                conversations.Add(conversation.Id);
            }

            foreach (DialogueStep step in conversation.Steps)
            {
                if (((step.Kind == DialogueStepKind.Set) || (step.Kind == DialogueStepKind.Clear))
                    && !Contains(flagsSet, step.Flag))
                {
                    flagsSet.Add(step.Flag);
                }
                else if ((step.Kind == DialogueStepKind.If) && !Contains(flagsRead, step.Flag))
                {
                    flagsRead.Add(step.Flag);
                }
            }
        }
    }

    private static bool Contains(IReadOnlyList<string> list, string value)
    {
        foreach (string item in list)
        {
            if (item == value)
            {
                return true;
            }
        }

        return false;
    }

    private static string Joined(IReadOnlyList<string> words)
    {
        StringBuilder text = new StringBuilder();
        foreach (string word in words)
        {
            if (text.Length != 0)
            {
                _ = text.Append(", ");
            }

            _ = text.Append(word);
        }

        return text.ToString();
    }

    private sealed class Checker
    {
        /// The caller's.
        private readonly DialogueParse m_parse;

        /// The caller's.
        private readonly DialogueCheckInputs m_inputs;

        private readonly List<string> m_conversations = [];
        private readonly List<string> m_flagsSet = [];
        private readonly List<string> m_flagsRead = [];

        /// The entities a warning has named in this conversation.
        private readonly List<string> m_entitiesTold = [];

        private bool m_noCastTold;
        private bool m_noAssetsTold;
        private bool m_noActionsTold;

        /// The conversation's level's entities, when it names one that loads (BORROWED).
        private IReadOnlyList<string>? m_entities;

        private string m_levelName = string.Empty;

        public Checker(DialogueParse parse, DialogueCheckInputs inputs)
        {
            ArgumentNullException.ThrowIfNull(inputs);

            m_parse = parse;
            m_inputs = inputs;
            CollectDialogueFacts(parse, m_conversations, m_flagsSet, m_flagsRead);
        }

        public void Run()
        {
            foreach (DialogueConversation conversation in m_parse.Conversations)
            {
                uint header = (conversation.Steps.Count == 0)
                    ? 0u
                    : conversation.Steps[^1].SourceLine;
                Level(conversation, header);
                m_entitiesTold.Clear();
                foreach (DialogueStep step in conversation.Steps)
                {
                    Step(step);
                }

                Reachability(conversation);
                m_entities = null;
            }
        }

        private void Problem(uint line, string message, bool warning = false) =>
            m_parse.Problems.Add(new DialogueProblem(line, message, warning));

        /// The speaker `id`, or null with the problem said (once, when there is no cast).
        private DialogueSpeaker? Speaker(string id, uint line)
        {
            if (m_inputs.Cast == null)
            {
                if (!m_noCastTold)
                {
                    Problem(line, "the dialogue file names no cast");
                    m_noCastTold = true;
                }

                return null;
            }

            foreach (DialogueSpeaker speaker in m_inputs.Cast)
            {
                if (speaker.Id == id)
                {
                    return speaker;
                }
            }

            Problem(line, string.Create(CultureInfo.InvariantCulture,
                $"no speaker `{id}` in the cast"));
            return null;
        }

        /// The dialogue asset `name`, when it is of one of `types`; nil, with the problem said,
        /// otherwise.
        private Guid Asset(string name, IReadOnlyList<string> types, string what, uint line)
        {
            if (m_inputs.DialogueAssets == null)
            {
                if (!m_noAssetsTold)
                {
                    Problem(line, "the dialogue file names no dialogue assets");
                    m_noAssetsTold = true;
                }

                return Guid.Empty;
            }

            foreach (DialogueAssetEntry entry in m_inputs.DialogueAssets)
            {
                if (entry.Name != name)
                {
                    continue;
                }

                if (m_inputs.Assets == null)
                {
                    return entry.Asset;
                }

                string type = m_inputs.Assets.AssetTypeOf(entry.Asset);
                if (type.Length == 0)
                {
                    Problem(line, string.Create(CultureInfo.InvariantCulture,
                        $"the dialogue asset `{name}` refers to no asset"));
                    return Guid.Empty;
                }

                foreach (string accepted in types)
                {
                    if (type == accepted)
                    {
                        return entry.Asset;
                    }
                }

                Problem(line, string.Create(CultureInfo.InvariantCulture,
                    $"the dialogue asset `{name}` is of type {type}, which is no {what}"));
                return Guid.Empty;
            }

            Problem(line, string.Create(CultureInfo.InvariantCulture,
                $"no dialogue asset `{name}`"));
            return Guid.Empty;
        }

        /// The level a conversation names: its entities, which later steps check their names
        /// against.
        private void Level(DialogueConversation conversation, uint header)
        {
            m_entities = null;
            m_levelName = conversation.Level;
            if (conversation.Level.Length == 0)
            {
                return;
            }

            Guid level = Asset(conversation.Level, LevelAssetTypes, "level", header);
            if ((level != Guid.Empty) && (m_inputs.Levels != null))
            {
                m_entities = m_inputs.Levels.EntityNames(level);
            }
        }

        /// A warning when the conversation's level has no entity `name`: one spawned at play is not
        /// in the scene, so it may be there when the conversation plays.
        private void Entity(string name, string whose, uint line)
        {
            if ((m_entities == null) || (name.Length == 0) || Contains(m_entities, name)
                || Contains(m_entitiesTold, name))
            {
                return;
            }

            m_entitiesTold.Add(name);
            Problem(line, string.Create(CultureInfo.InvariantCulture,
                $"no entity `{name}` ({whose}) in the level `{m_levelName}`, unless it is spawned at play"),
                true);
        }

        /// The actions a line's or an answer's text names (`{Interact}`; `{{` is a brace).
        private void Actions(string id, uint line)
        {
            string text = string.Empty;
            foreach (DialogueLineText entry in m_parse.Lines)
            {
                if (entry.Id == id)
                {
                    text = entry.Text;
                    break;
                }
            }

            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '{')
                {
                    continue;
                }

                if ((i + 1 < text.Length) && (text[i + 1] == '{'))
                {
                    i++;
                    continue;
                }

                int close = text.IndexOf('}', i + 1);
                if (close < 0)
                {
                    Problem(line, "a `{` with no `}`: an action is `{Name}`, a brace `{{`");
                    return;
                }

                string action = text.Substring(i + 1, close - i - 1);
                if (m_inputs.Actions == null)
                {
                    if (!m_noActionsTold)
                    {
                        Problem(line, string.Create(CultureInfo.InvariantCulture,
                            $"`{{{action}}}` names an action, but the project has no input map"));
                        m_noActionsTold = true;
                    }
                }
                else if (!Contains(m_inputs.Actions, action))
                {
                    Problem(line, string.Create(CultureInfo.InvariantCulture,
                        $"no action `{action}` in the project's input maps"));
                }

                i = close;
            }
        }

        private void Step(DialogueStep step)
        {
            switch (step.Kind)
            {
                case DialogueStepKind.Line:
                case DialogueStepKind.Answer:
                    if (step.Kind == DialogueStepKind.Line)
                    {
                        DialogueSpeaker? speaker = Speaker(step.Speaker, step.SourceLine);
                        if (speaker != null)
                        {
                            Entity(speaker.Entity, string.Create(CultureInfo.InvariantCulture,
                                $"the speaker `{speaker.Id}`'s"), step.SourceLine);
                            if ((step.Mood.Length != 0) && (speaker.FindMood(step.Mood) == null))
                            {
                                StringBuilder moods = new StringBuilder();
                                foreach (DialogueMood mood in speaker.Moods)
                                {
                                    if (moods.Length != 0)
                                    {
                                        _ = moods.Append(", ");
                                    }

                                    _ = moods.Append(mood.Name);
                                }

                                string has = (moods.Length == 0) ? "none" : moods.ToString();
                                Problem(step.SourceLine,
                                    string.Create(CultureInfo.InvariantCulture,
                                        $"`{step.Speaker}` has no mood `{step.Mood}` (has {has})"));
                            }
                        }
                    }

                    Actions(step.LineId, step.SourceLine);
                    break;

                case DialogueStepKind.Play:
                    DialogueSpeaker? playing = Speaker(step.Speaker, step.SourceLine);
                    if (playing != null)
                    {
                        Clip(playing, step);
                    }

                    break;

                case DialogueStepKind.Sound:
                    if (step.Speaker.Length != 0)
                    {
                        _ = Speaker(step.Speaker, step.SourceLine);
                    }

                    step.Asset = Asset(step.Name, SoundAssetTypes, "sound", step.SourceLine);
                    break;

                case DialogueStepKind.Sequence:
                    step.Asset = Asset(step.Name, SequenceAssetTypes, "sequence", step.SourceLine);
                    break;

                case DialogueStepKind.Jump:
                    Jump(step);
                    break;

                case DialogueStepKind.If:
                    if (!Contains(m_flagsSet, step.Flag)
                        && !Contains(m_inputs.OtherFlagsSet, step.Flag)
                        && !IsProvidedFlag(step.Flag, m_inputs.ProvidedFlags))
                    {
                        Problem(step.SourceLine, string.Create(CultureInfo.InvariantCulture,
                            $"the flag `{step.Flag}` is read but nothing sets it, and the settings do not list it as provided"));
                    }

                    break;

                case DialogueStepKind.Command:
                    Command(step);
                    break;

                default:
                    break;
            }
        }

        /// A jump within the file, or into the file its dialogue asset names (resolved into `Asset`;
        /// nil when the asset is this file).
        private void Jump(DialogueStep step)
        {
            IReadOnlyList<string>? conversations = m_conversations;
            if (step.File.Length != 0)
            {
                Guid file = Asset(step.File, DialogueFileAssetTypes, "dialogue file",
                    step.SourceLine);
                if (file == Guid.Empty)
                {
                    return;
                }

                if (file != m_inputs.Self)
                {
                    step.Asset = file;
                    conversations = null;
                    foreach (DialogueFileConversations other in m_inputs.OtherFiles)
                    {
                        if (other.File == file)
                        {
                            conversations = other.Conversations;
                            break;
                        }
                    }

                    if (conversations == null)
                    {
                        // A file that does not parse, which its own cook reports.
                        return;
                    }
                }
            }

            if (Contains(conversations, step.Name))
            {
                return;
            }

            Problem(step.SourceLine, (step.File.Length == 0)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"no conversation `{step.Name}` in this file to jump to")
                : string.Create(CultureInfo.InvariantCulture,
                    $"no conversation `{step.Name}` in `{step.File}` to jump to"));
        }

        private void Clip(DialogueSpeaker speaker, DialogueStep step)
        {
            if (m_inputs.Assets == null)
            {
                return;
            }

            List<string> names = [];
            foreach (Guid clip in speaker.Clips)
            {
                string name = m_inputs.Assets.NameOf(clip);
                if (name == step.Name)
                {
                    step.Asset = clip;
                    return;
                }

                if (name.Length != 0)
                {
                    names.Add(name);
                }
            }

            string has = (names.Count == 0) ? "none" : Joined(names);
            Problem(step.SourceLine, string.Create(CultureInfo.InvariantCulture,
                $"`{step.Speaker}` has no clip `{step.Name}` (has {has})"));
        }

        private void Command(DialogueStep step)
        {
            DialogueCommandForm? form = null;
            foreach (DialogueCommandForm candidate in m_inputs.Commands)
            {
                if (candidate.Name == step.Name)
                {
                    form = candidate;
                    break;
                }
            }

            if (form == null)
            {
                // The parser matched it, so the file was parsed with other commands.
                return;
            }

            foreach (DialogueArgument argument in step.Arguments)
            {
                if (!argument.Present)
                {
                    continue;
                }

                foreach (DialogueFormPart part in form.Parts)
                {
                    if (part.Literal || (part.Name != argument.Name))
                    {
                        continue;
                    }

                    if (part.Kind == DialogueArgumentKind.Speaker)
                    {
                        _ = Speaker(argument.Text, step.SourceLine);
                    }
                    else if (part.Kind == DialogueArgumentKind.Entity)
                    {
                        Entity(argument.Text, string.Create(CultureInfo.InvariantCulture,
                            $"`{step.Name}`'s {argument.Name}"), step.SourceLine);
                    }
                    else if (part.Kind == DialogueArgumentKind.Asset)
                    {
                        argument.Asset = Asset(argument.Text, [part.AssetType], part.AssetType,
                            step.SourceLine);
                    }
                }
            }
        }

        /// Statements nothing reaches: after a jump, or behind an answer's skip.
        private void Reachability(DialogueConversation conversation)
        {
            List<DialogueStep> steps = conversation.Steps;
            bool[] reached = new bool[steps.Count];
            List<int> pending = [0];

            void Visit(int at)
            {
                if ((at >= 0) && (at < steps.Count))
                {
                    pending.Add(at);
                }
            }

            while (pending.Count != 0)
            {
                int at = pending[^1];
                pending.RemoveAt(pending.Count - 1);
                if ((at >= steps.Count) || reached[at])
                {
                    continue;
                }

                reached[at] = true;
                DialogueStep step = steps[at];
                switch (step.Kind)
                {
                    case DialogueStepKind.Skip:
                    case DialogueStepKind.Answer:
                        Visit(step.Next);
                        break;

                    case DialogueStepKind.If:
                        Visit(step.Next);
                        Visit(at + 1);
                        break;

                    case DialogueStepKind.Choice:
                        for (int a = 1; a <= step.Count; a++)
                        {
                            Visit(at + a);
                        }

                        break;

                    case DialogueStepKind.Jump:
                    case DialogueStepKind.End:
                        break;

                    default:
                        Visit(at + 1);
                        break;
                }
            }

            uint told = 0;
            for (int i = 0; i < steps.Count; i++)
            {
                DialogueStepKind kind = steps[i].Kind;
                if (reached[i] || (kind == DialogueStepKind.Skip) || (kind == DialogueStepKind.End)
                    || (kind == DialogueStepKind.Answer) || (steps[i].SourceLine == told))
                {
                    continue;
                }

                told = steps[i].SourceLine;
                Problem(told, "nothing reaches this statement", true);
            }
        }
    }
}
