using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Run;
using Diligent.Scenes;

namespace Dialogue;

/// A line for the game to show. On the run's bus as DialogueLine, which a behaviour's handler for
/// that event hears.
///
/// THE SCRIPT WEAK SLOT IS GONE with the scripting, and so is the bus's ownership of the payload:
/// a notice is a plain object the collector frees once nothing refers to it, so a handler that
/// keeps one keeps it alive rather than reading a freed notice.
public sealed class DialogueLineNotice
{
    /// The dialogue file.
    public Guid Dialogue;

    public string Conversation = string.Empty;

    /// A cast id.
    public string Speaker = string.Empty;

    /// The cast's name for them; empty shows none.
    public string ShownName = string.Empty;

    public string Mood = string.Empty;

    /// The mood's, else the speaker's; nil for none.
    public Guid Portrait;

    /// Its `{Action}`s filled in.
    public string Text = string.Empty;

    public string LineId = string.Empty;
}

/// The answers for the game to offer; the runner's Choose takes one. On the run's bus as
/// DialogueChoice.
public sealed class DialogueChoiceNotice
{
    public Guid Dialogue;
    public string Conversation = string.Empty;

    /// Their texts, `{Action}`s filled in.
    public List<string> Answers { get; } = [];

    public List<string> LineIds { get; } = [];

    public int AnswerCount => Answers.Count;

    /// Answer `index`'s text; empty past the last.
    public string Answer(int index) =>
        ((index >= 0) && (index < Answers.Count)) ? Answers[index] : string.Empty;

    public string AnswerLineId(int index) =>
        ((index >= 0) && (index < LineIds.Count)) ? LineIds[index] : string.Empty;
}

/// A declared command for the game to carry out. On the run's bus as DialogueCommand; a handler
/// reads its arguments by their names in the command's form.
public sealed class DialogueCommandNotice
{
    public Guid Dialogue;
    public string Conversation = string.Empty;
    public string Name = string.Empty;

    /// The conversation waits for the runner's Done.
    public bool Waits;

    /// The conversation has ended with its place saved.
    public bool Leaves;

    /// Where an entity argument is looked for (the run's scene), weakly.
    public WeakReference<Scene>? Scene;

    public List<DialogueArgument> Arguments { get; } = [];

    /// The argument `name`, or null.
    public DialogueArgument? Find(string name)
    {
        foreach (DialogueArgument argument in Arguments)
        {
            if (argument.Name == name)
            {
                return argument;
            }
        }

        return null;
    }

    /// Whether the argument `name` was written (an optional part, `[running]`).
    public bool Has(string name) => Find(name)?.Present ?? false;

    /// The argument `name` as written; empty when absent.
    public string Text(string name) => Find(name)?.Text ?? string.Empty;

    public float Number(string name) => Find(name)?.Number ?? 0.0f;

    /// An asset argument's asset; nil when absent.
    public Guid Asset(string name) => Find(name)?.Asset ?? Guid.Empty;

    /// An entity argument's entity in the run's scene, by its name; invalid when there is none.
    public EntityHandle Entity(string name)
    {
        DialogueArgument? argument = Find(name);
        if ((argument == null) || (Scene == null) || !Scene.TryGetTarget(out Scene? scene))
        {
            return EntityHandle.Invalid;
        }

        return scene.FindEntityByName(argument.Text);
    }
}

/// The conversation ended: reached its end, was stopped, or left for a command. On the run's bus
/// as DialogueEnded.
public sealed class DialogueEndedNotice
{
    public Guid Dialogue;
    public string Conversation = string.Empty;

    /// By the runner's Stop.
    public bool Stopped;

    /// By a command that leaves; the runner's Resume goes on from there.
    public bool Left;
}

/// The names the notices go out under on the run's bus (a behaviour's handler of that name hears
/// them), and the save store's key for the resume record.
public static class DialogueEvents
{
    public const string Line = "DialogueLine";
    public const string Choice = "DialogueChoice";
    public const string Command = "DialogueCommand";
    public const string Ended = "DialogueEnded";
    public const string ResumeKey = "dialogue.resume";
}

/// What a runner needs from the game around it.
///
/// WHERE THE BEEF FILLED A CALLER'S STRING, these answer one: a C# string is a value, so the
/// out parameter bought nothing.
public interface IDialogueHost
{
    /// The dialogue file `id`, loaded (BORROWED, the host's, current until the runner's next call
    /// into the host); null when there is none. The runner asks again each time it steps, so a
    /// file reloaded under it is the one it reads.
    DialogueResource? LoadDialogue(Guid id);

    /// The cast `id`, loaded (BORROWED, as LoadDialogue's); null when there is none.
    DialogueCastResource? LoadCast(Guid id);

    /// The save store's boolean `key` (false when absent), and writing it.
    bool ReadFlag(string key);

    void WriteFlag(string key, bool value);

    /// The save store's text `key` (empty when absent), and writing it (empty removes it).
    string ReadText(string key);

    void WriteText(string key, string text);

    /// What the input action `action` is bound to, as a line shows it; empty keeps `{action}`.
    string ActionLabel(string action);

    /// Starts a staging step (Play, Sound, Fade, Sequence) with the cast `cast` (null: none); a
    /// token to ask after while the conversation waits for it, 0 for nothing to wait on.
    ///
    /// THE PARAMETERS ARE `value` AND `staged` where the Beef wrote `on` and `step`: CA1716
    /// refuses a parameter of an interface member named for a reserved word, since a caller in
    /// another language cannot spell the override.
    uint Stage(DialogueStep staged, DialogueCastResource? cast);

    /// Whether the staging `token` is still going.
    bool IsStaging(uint token);

    /// The runner's clock, every frame whether or not a conversation plays (a fade goes on after
    /// the conversation that began it).
    void Update(float deltaTime)
    {
    }

    /// What the runner tells the game. `speaker` is the line's speaker's entry in the cast
    /// (BORROWED, for the call); null when the cast has none.
    void OnLine(DialogueLineNotice notice, DialogueSpeaker? speaker);

    /// The line shown has been advanced past, or the conversation ended on it.
    void OnLineEnded()
    {
    }

    void OnChoice(DialogueChoiceNotice notice);

    void OnCommand(DialogueCommandNotice notice);

    void OnEnded(DialogueEndedNotice notice);
}

/// What the runner is waiting on.
public enum DialogueWait : byte
{
    /// Not playing, or between steps.
    Nothing,

    /// Advance.
    Line,

    /// Choose.
    Choice,

    /// A `wait`.
    Time,

    /// A clip, sound, fade or sequence told to wait.
    Staging,

    /// Done.
    Command,
}

/// Plays one conversation at a time. It walks a conversation's steps from the first and stops at a
/// step that waits: a line until it is advanced, a choice until one answer is chosen, a `wait` for
/// its time, staging told to wait until it is done, a command told to wait until the game says it
/// is done. A command that leaves ends the conversation with its place saved, for the game to
/// resume once it comes back.
///
/// What it needs from the game around it goes through IDialogueHost: loading dialogue files and
/// casts, the flags and the resume record (the run's save store, under the settings' prefix), the
/// staging and what it tells the game. The run's own host is the engine's; a test gives it a
/// stand-in.
///
/// It keeps the file's guid and the conversation's id, not the loaded file: it asks the host for
/// the file each time it steps, so a file reloaded mid conversation (its old product released) is
/// never read after it went.
///
/// Resume anchors on a line, not a step index, so a save survives a patch to the conversation: the
/// record holds the dialogue file, the conversation, the step to go on at, the id of the last line
/// shown and a hash of the conversation's steps. When the hash matches, the runner goes on at the
/// step; otherwise at that line, if the conversation still has it; otherwise from the start. The
/// record is written as each line shows and when a command leaves, so a game that saves mid
/// conversation saves its place too, and it is cleared when the conversation ends.
public class DialogueRunner : IRunService
{
    // The resume record's fields, in order, joined by `|` (none of them holds one: a guid, a
    // conversation id and a line id are words, the step and the hash numbers).
    private const int ResumeDialogue = 0;
    private const int ResumeConversation = 1;
    private const int ResumeStep = 2;
    private const int ResumeLine = 3;
    private const int ResumeHash = 4;
    private const int ResumeFieldCount = 5;

    /// BORROWED, outlives the runner.
    private readonly DialogueSettings m_settings;

    private Guid m_dialogue;
    private string m_conversation = string.Empty;
    private Guid m_cast;
    private int m_step;
    private bool m_playing;
    private DialogueWait m_wait = DialogueWait.Nothing;
    private float m_timer;
    private uint m_staging;

    /// The id of the last line shown, the resume record's anchor.
    private string m_lastLine = string.Empty;

    private bool m_pumping;

    /// A line shown on its own (a sequence's), not a conversation's; 0 for none.
    private uint m_shownLine;

    private uint m_nextLine = 1;

    /// `settings` and `host` outlive the runner.
    public DialogueRunner(DialogueSettings settings, IDialogueHost host)
    {
        m_settings = settings;
        Host = host;
    }

    public bool IsPlaying => m_playing;

    public DialogueWait Waiting => m_wait;

    /// BORROWED, outlives the runner. The derived run service sets it once its own host is made,
    /// which the Beef did by writing the protected field.
    protected IDialogueHost Host { get; set; }

    /// The hash of a conversation's steps the resume record keeps.
    public static ulong HashSteps(DialogueConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);

        static ulong HashField(string text, ulong hash)
        {
            ulong next = Hashing.HashText(text, hash);

            // So "ab","c" and "a","bc" differ.
            return Hashing.HashBytes([0], next);
        }

        ulong hash = Hashing.FnvOffsetBasis;
        foreach (DialogueStep step in conversation.Steps)
        {
            hash = Hashing.HashBytes([(byte)step.Kind], hash);
            hash = HashField(step.LineId, hash);
            hash = HashField(step.Name, hash);
            hash = HashField(step.File, hash);
            hash = HashField(step.Flag, hash);
            hash = Hashing.HashBytes([step.Negate ? (byte)1 : (byte)0], hash);
            hash = Hashing.HashBytes(BitConverter.GetBytes(step.Next), hash);
            hash = Hashing.HashBytes(BitConverter.GetBytes(step.Count), hash);
        }

        return hash;
    }

    /// Plays the conversation `conversation` of the dialogue file `dialogue` (its first when
    /// empty). False, logged, when one is already playing or there is no such conversation.
    public bool Play(Guid dialogue, string conversation)
    {
        if (m_playing)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Dialogue: play: the conversation `{m_conversation}` is still playing");
            return false;
        }

        if (m_shownLine != 0)
        {
            // A conversation takes over from a sequence's line.
            EndLine(m_shownLine);
        }

        DialogueResource? file = Host.LoadDialogue(dialogue);
        if (file == null)
        {
            GlobalLogger.Log(LogLevel.Warning, $"Dialogue: play: no dialogue file {dialogue}");
            return false;
        }

        DialogueConversation? found = (conversation.Length == 0)
            ? ((file.Conversations.Count == 0) ? null : file.Conversations[0])
            : file.Find(conversation);
        if (found == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Dialogue: play: the dialogue file {dialogue} has no conversation `{conversation}`");
            return false;
        }

        Begin(file, dialogue, found, 0);
        Pump();
        return true;
    }

    /// Goes on past the line showing; false when none is.
    public bool Advance()
    {
        if (m_shownLine != 0)
        {
            EndLine(m_shownLine);
            return true;
        }

        if (m_wait != DialogueWait.Line)
        {
            return false;
        }

        Host.OnLineEnded();
        m_wait = DialogueWait.Nothing;
        m_step++;
        Pump();
        return true;
    }

    /// Takes answer `index` of the choice offered; false when none is, or no such answer.
    public bool Choose(int index)
    {
        if (m_wait != DialogueWait.Choice)
        {
            return false;
        }

        List<DialogueStep>? steps = Current()?.Steps;
        if ((steps == null) || (m_step >= steps.Count))
        {
            return false;
        }

        DialogueStep choice = steps[m_step];
        if ((index < 0) || ((uint)index >= choice.Count) || (m_step + 1 + index >= steps.Count))
        {
            return false;
        }

        DialogueStep answer = steps[m_step + 1 + index];
        m_wait = DialogueWait.Nothing;
        m_step = answer.Next;
        Pump();
        return true;
    }

    /// The command the conversation waits on is done; false when it waits on none.
    public bool Done()
    {
        if (m_wait != DialogueWait.Command)
        {
            return false;
        }

        m_wait = DialogueWait.Nothing;
        Pump();
        return true;
    }

    /// Ends the conversation now; its place is not kept.
    public void Stop()
    {
        if (m_playing)
        {
            Finish(true, false);
        }
    }

    /// Shows one line on its own (a sequence's line track): the game hears it as a conversation's
    /// line, Advance ends it, and DialogueEnded (no conversation) follows. Its token, or 0, logged,
    /// while a conversation plays. A line already shown gives way. `cast` is BORROWED, for the
    /// call.
    public uint ShowLine(DialogueCastResource? cast, string speaker, string mood, string text,
        string lineId)
    {
        if (m_playing)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Dialogue: a sequence's line waits for no one: the conversation `{m_conversation}` is playing");
            return 0;
        }

        if (m_shownLine != 0)
        {
            EndLine(m_shownLine);
        }

        DialogueLineNotice notice = LineNotice(cast, speaker, mood, text, lineId,
            out DialogueSpeaker? entry);
        m_shownLine = m_nextLine++;
        Host.OnLine(notice, entry);
        return m_shownLine;
    }

    /// Whether the line `token` is still shown.
    public bool IsShowing(uint token) => (token != 0) && (token == m_shownLine);

    /// Ends the line `token` if it is still shown (its play let go of it).
    public void EndLine(uint token)
    {
        if ((token == 0) || (token != m_shownLine))
        {
            return;
        }

        m_shownLine = 0;
        Host.OnLineEnded();
        Host.OnEnded(new DialogueEndedNotice());
    }

    /// Goes on with the conversation the resume record names; false when there is none, or one is
    /// playing.
    public bool Resume()
    {
        if (m_playing)
        {
            return false;
        }

        string record = Host.ReadText(DialogueEvents.ResumeKey);
        if (record.Length == 0)
        {
            return false;
        }

        string[] fields = record.Split('|');
        Guid dialogue = Guid.Empty;
        if ((fields.Length == ResumeFieldCount)
            && Guid.TryParse(fields[ResumeDialogue], out Guid parsed))
        {
            dialogue = parsed;
        }

        if (dialogue == Guid.Empty)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Dialogue: resume: the record `{record}` is not one");
            Host.WriteText(DialogueEvents.ResumeKey, string.Empty);
            return false;
        }

        DialogueResource? file = Host.LoadDialogue(dialogue);
        DialogueConversation? conversation = file?.Find(fields[ResumeConversation]);
        if (conversation == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Dialogue: resume: the dialogue file {dialogue} has no conversation `{fields[ResumeConversation]}` now");
            Host.WriteText(DialogueEvents.ResumeKey, string.Empty);
            return false;
        }

        string line = fields[ResumeLine];
        int step = 0;
        string hash = HashSteps(conversation).ToString(CultureInfo.InvariantCulture);
        int saved = -1;
        if (int.TryParse(fields[ResumeStep], CultureInfo.InvariantCulture, out int parsedStep))
        {
            saved = parsedStep;
        }

        if ((fields[ResumeHash] == hash) && (saved >= 0) && (saved < conversation.Steps.Count))
        {
            // The conversation is as it was saved.
            step = saved;
        }
        else
        {
            bool found = false;
            for (int i = 0; (i < conversation.Steps.Count) && (line.Length != 0); i++)
            {
                DialogueStep candidate = conversation.Steps[i];
                if ((candidate.Kind == DialogueStepKind.Line) && (candidate.LineId == line))
                {
                    step = i;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Dialogue: resume: the conversation `{conversation.Id}` changed since the save; it starts again");
            }
        }

        Begin(file!, dialogue, conversation, step);
        m_lastLine = line;
        Pump();
        return true;
    }

    /// A flag, by its name without the settings' prefix.
    public bool Flag(string name) => Host.ReadFlag(FlagKey(name));

    public void SetFlag(string name, bool on) => Host.WriteFlag(FlagKey(name), on);

    /// Steps the clock: the host's, then a `wait` counts down and staging is asked after.
    public void Update(float deltaTime)
    {
        Host.Update(deltaTime);
        if (!m_playing)
        {
            return;
        }

        if (m_wait == DialogueWait.Time)
        {
            m_timer -= deltaTime;
            if (m_timer > 0.0f)
            {
                return;
            }
        }
        else if (m_wait == DialogueWait.Staging)
        {
            if (Host.IsStaging(m_staging))
            {
                return;
            }

            m_staging = 0;
        }
        else
        {
            return;
        }

        m_wait = DialogueWait.Nothing;
        Pump();
    }

    public void OnRunUpdate(IRun run, float deltaTime) => Update(deltaTime);

    /// The run is ending: nothing is left to tell, and the resume record stays for the next.
    public void OnRunStopping(IRun run)
    {
        m_shownLine = 0;
        m_playing = false;
        m_wait = DialogueWait.Nothing;
        m_conversation = string.Empty;
        m_dialogue = Guid.Empty;
        m_cast = Guid.Empty;
    }

    // A line's notice: its speaker's name, mood and portrait from `cast` (null: none), its text
    // filled; `entry` the speaker's cast entry, or null.
    private DialogueLineNotice LineNotice(DialogueCastResource? cast, string speaker, string mood,
        string text, string lineId, out DialogueSpeaker? entry)
    {
        DialogueLineNotice notice = new DialogueLineNotice
        {
            Speaker = speaker,
            Mood = mood,
            LineId = lineId,
            Text = Fill(text),
        };

        entry = cast?.Find(speaker);
        if (entry != null)
        {
            notice.ShownName = entry.ShownName;
            if ((notice.Mood.Length == 0) && (entry.Moods.Count != 0))
            {
                // The first is the default.
                notice.Mood = entry.Moods[0].Name;
            }

            DialogueMood? found = entry.FindMood(notice.Mood);
            notice.Portrait = ((found != null) && (found.Portrait != Guid.Empty))
                ? found.Portrait
                : entry.Portrait;
        }

        return notice;
    }

    // The conversation playing, from the file as the host has it now; null when it is gone.
    private DialogueConversation? Current()
    {
        DialogueResource? file = Host.LoadDialogue(m_dialogue);
        return file?.Find(m_conversation);
    }

    // Starts `conversation` of the loaded `file` at step `step`.
    private void Begin(DialogueResource file, Guid dialogue, DialogueConversation conversation,
        int step)
    {
        m_cast = file.Cast;
        m_dialogue = dialogue;
        m_conversation = conversation.Id;
        m_step = step;
        m_wait = DialogueWait.Nothing;
        m_staging = 0;
        m_lastLine = string.Empty;
        m_playing = true;
    }

    // Runs steps until one waits or the conversation ends.
    private void Pump()
    {
        // A host may answer a notice at once (advance a line from inside OnLine): that call moves
        // the runner on and this loop goes on from there, rather than a second loop inside it.
        if (m_pumping)
        {
            return;
        }

        m_pumping = true;
        try
        {
            while (m_playing && (m_wait == DialogueWait.Nothing))
            {
                DialogueResource? file = Host.LoadDialogue(m_dialogue);
                DialogueConversation? conversation = file?.Find(m_conversation);
                if (conversation == null)
                {
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Dialogue: the conversation `{m_conversation}` is gone from its dialogue file {m_dialogue}");
                    Finish(false, false);
                    break;
                }

                List<DialogueStep> steps = conversation.Steps;
                if (m_step >= steps.Count)
                {
                    Finish(false, false);
                    break;
                }

                if (!Step(file!, conversation, steps, steps[m_step]))
                {
                    break;
                }
            }
        }
        finally
        {
            m_pumping = false;
        }
    }

    // One step. False ends the pump's pass (the conversation finished inside it).
    private bool Step(DialogueResource file, DialogueConversation conversation,
        List<DialogueStep> steps, DialogueStep step)
    {
        switch (step.Kind)
        {
            case DialogueStepKind.Line:
            {
                DialogueCastResource? cast = (m_cast != Guid.Empty) ? Host.LoadCast(m_cast) : null;
                DialogueLineNotice notice = LineNotice(cast, step.Speaker, step.Mood,
                    file.Text(step.LineId), step.LineId, out DialogueSpeaker? speaker);
                notice.Dialogue = m_dialogue;
                notice.Conversation = m_conversation;
                m_lastLine = step.LineId;
                WriteResume(conversation, m_step);
                m_wait = DialogueWait.Line;
                Host.OnLine(notice, speaker);
                return true;
            }

            case DialogueStepKind.Choice:
            {
                DialogueChoiceNotice notice = new DialogueChoiceNotice
                {
                    Dialogue = m_dialogue,
                    Conversation = m_conversation,
                };

                for (int a = 1; (a <= step.Count) && (m_step + a < steps.Count); a++)
                {
                    DialogueStep answer = steps[m_step + a];
                    notice.Answers.Add(Fill(file.Text(answer.LineId)));
                    notice.LineIds.Add(answer.LineId);
                }

                m_wait = DialogueWait.Choice;
                Host.OnChoice(notice);
                return true;
            }

            // Only a choice reaches its answers' statements.
            case DialogueStepKind.Answer:
            case DialogueStepKind.Skip:
                if (step.Next < 0)
                {
                    Finish(false, false);
                    return false;
                }

                m_step = step.Next;
                return true;

            case DialogueStepKind.If:
                if (Flag(step.Flag) != step.Negate)
                {
                    m_step++;
                }
                else if (step.Next < 0)
                {
                    Finish(false, false);
                }
                else
                {
                    m_step = step.Next;
                }

                return true;

            case DialogueStepKind.Set:
            case DialogueStepKind.Clear:
                SetFlag(step.Flag, step.Kind == DialogueStepKind.Set);
                m_step++;
                return true;

            case DialogueStepKind.Wait:
                m_step++;
                if (step.Seconds > 0.0f)
                {
                    m_timer = step.Seconds;
                    m_wait = DialogueWait.Time;
                }

                return true;

            case DialogueStepKind.Play:
            case DialogueStepKind.Sound:
            case DialogueStepKind.Fade:
            case DialogueStepKind.Sequence:
            {
                DialogueCastResource? cast = (m_cast != Guid.Empty) ? Host.LoadCast(m_cast) : null;
                uint token = Host.Stage(step, cast);
                m_step++;

                // A fade always waits; the others when told to (`and wait`).
                if ((token != 0) && (step.Waits || (step.Kind == DialogueStepKind.Fade)))
                {
                    m_staging = token;
                    m_wait = DialogueWait.Staging;
                }

                return true;
            }

            case DialogueStepKind.Jump:
            {
                Guid dialogue = (step.Asset == Guid.Empty) ? m_dialogue : step.Asset;
                DialogueResource? target = (step.Asset == Guid.Empty)
                    ? file
                    : Host.LoadDialogue(step.Asset);
                DialogueConversation? next = target?.Find(step.Name);
                if (next == null)
                {
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Dialogue: jump: no conversation `{step.Name}` to jump to");
                    Finish(false, false);
                    return false;
                }

                Begin(target!, dialogue, next, 0);
                return true;
            }

            case DialogueStepKind.Command:
            {
                DialogueCommandNotice notice = new DialogueCommandNotice
                {
                    Dialogue = m_dialogue,
                    Conversation = m_conversation,
                    Name = step.Name,
                };

                foreach (DialogueArgument argument in step.Arguments)
                {
                    notice.Arguments.Add(new DialogueArgument
                    {
                        Name = argument.Name,
                        Text = argument.Text,
                        Number = argument.Number,
                        Asset = argument.Asset,
                        Present = argument.Present,
                    });
                }

                notice.Waits = step.Waits && !step.Leaves;
                notice.Leaves = step.Leaves;
                m_step++;
                if (step.Leaves)
                {
                    WriteResume(conversation, m_step);
                    Host.OnCommand(notice);
                    Finish(false, true);
                    return false;
                }

                if (notice.Waits)
                {
                    m_wait = DialogueWait.Command;
                }

                Host.OnCommand(notice);
                return true;
            }

            case DialogueStepKind.End:
            default:
                Finish(false, false);
                return true;
        }
    }

    private void Finish(bool stopped, bool left)
    {
        DialogueEndedNotice notice = new DialogueEndedNotice
        {
            Dialogue = m_dialogue,
            Conversation = m_conversation,
            Stopped = stopped,
            Left = left,
        };

        if (m_wait == DialogueWait.Line)
        {
            Host.OnLineEnded();
        }

        // Cleared before the game hears it, so it may play another from its handler.
        m_playing = false;
        m_wait = DialogueWait.Nothing;
        m_conversation = string.Empty;
        m_staging = 0;
        if (!left)
        {
            Host.WriteText(DialogueEvents.ResumeKey, string.Empty);
        }

        Host.OnEnded(notice);
    }

    private void WriteResume(DialogueConversation conversation, int step)
    {
        string record = string.Create(CultureInfo.InvariantCulture,
            $"{m_dialogue}|{conversation.Id}|{step}|{m_lastLine}|{HashSteps(conversation)}");
        Host.WriteText(DialogueEvents.ResumeKey, record);
    }

    private string FlagKey(string name) => m_settings.FlagPrefix + name;

    // `text` with each `{Action}` filled with its binding's label; `{{` and `}}` are braces, and
    // an action the host has no label for stays as written.
    private string Fill(string text)
    {
        StringBuilder outText = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (((c == '{') || (c == '}')) && (i + 1 < text.Length) && (text[i + 1] == c))
            {
                _ = outText.Append(c);
                i++;
                continue;
            }

            if (c != '{')
            {
                _ = outText.Append(c);
                continue;
            }

            int close = text.IndexOf('}', i + 1);
            if (close < 0)
            {
                _ = outText.Append(text[i..]);
                break;
            }

            string label = Host.ActionLabel(text.Substring(i + 1, close - i - 1));
            _ = outText.Append((label.Length == 0) ? text[i..(close + 1)] : label);
            i = close;
        }

        return outText.ToString();
    }
}
