using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Diligent.Animation;
using Diligent.Audio.Resource;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Engine.Animation;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.GUI;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Engine.Sequencing;
using Diligent.GUI;
using Diligent.GUI.Resources;
using Diligent.Input;
using Diligent.Content;
using Diligent.Resource;
using Diligent.Run;
using Diligent.Scenes;
using Diligent.Sequencing.Resource;

namespace Dialogue;

/// The run's own host for its runner: dialogue files and casts loaded through the application's
/// resources (each held while the run lives), flags and the resume record in the run's save,
/// `{Action}` filled from the player's bindings on the device in hand, and what the runner tells
/// the game published on the run's bus as DialogueLine, DialogueChoice, DialogueCommand and
/// DialogueEnded (a behaviour's handler of that name hears them).
///
/// The staging is in the run's current scene. A speaker plays as an entity: the one the game bound
/// to it (Bind), else the level entity the cast names, else none (told once).
///   * `play`: the clip once over what the entity animates (the animation's one-shot).
///   * `sound`: the clip or cue through the run's audio, at the speaker's entity when named.
///   * `fade`: a claim on the scene's fade, over the sequences' own, held at full until a fade in.
///   * `sequence`: a play in the scene, each of its bindings named for a speaker filled with that
///     speaker's entity, and one named for no speaker with the level entity of its name; `and wait`
///     holds until it ends.
/// While a line shows, its speaker plays their talk clip (the cast's `Talk`), looping, and their
/// voice (the cast's `Voice`) once as it starts.
///
/// A run with no save (an editor page's) keeps flags and the resume record in a store of the
/// host's own, dropped with it. A preview (the dialogue page's) plays a file's text as it is edited
/// (SetDialogue) and stages in the scene it names (SetScene).
///
/// With the settings' `StockBox` on, the host shows what it tells the game in the plugin's own box
/// as well (DialogueStockBox), on the run's screen stack, and takes the player's advance and
/// answers from it.
///
/// THE SCRIPT FACADES ARE GONE with the scripting, so the staging goes straight to what they
/// wrapped: the animators' one-shots through the scene's animation managers (the graph's when the
/// entity has a graph, else the skeletal animator's, which is the dispatch the facade did), and
/// the sounds through the run's audio service. A weak reference to a scene is a
/// WeakReference&lt;Scene&gt;, where the Beef took a script weak handle.
public sealed class DialogueRunHost : IDialogueHost
{
    /// BORROWED: the plugin's, which outlive the run.
    private readonly DialogueSettings m_settings;

    /// BORROWED: the run holding the runner, which outlives it.
    private readonly RunBase m_run;

    /// What this run loaded, held so it stays loaded while the run may read it again.
    private readonly Dictionary<Guid, ResourceHold> m_holds = [];

    /// The game's bindings: a speaker's id, and the entity that plays them.
    private readonly List<(string Speaker, EntityHandle Entity)> m_bindings = [];

    /// The speakers told to have no entity.
    private readonly List<string> m_unplaced = [];

    private readonly List<Staged> m_staged = [];

    private readonly DialogueStockBox m_box;

    /// The flags while no store is given.
    private readonly Dictionary<string, string> m_scratch = [];

    private uint m_nextToken = 1;

    // The fade: its claim's scene, where it is and where it goes, and its token while it moves.
    private WeakReference<Scene>? m_fadeScene;
    private Float4 m_fadeColor = new Float4(0.0f, 0.0f, 0.0f, 1.0f);
    private float m_fadeAmount;
    private float m_fadeFrom;
    private float m_fadeTo;
    private float m_fadeSeconds;
    private float m_fadeTime;
    private uint m_fadeToken;

    private DialogueRunner? m_runner;

    // The speaker talking while their line shows.
    private WeakReference<Scene>? m_talkScene;
    private EntityHandle m_talker = EntityHandle.Invalid;

    /// The file SetDialogue replaces, and what plays in its place.
    private Guid m_previewId;
    private DialogueResource? m_preview;

    /// SetScene's.
    private WeakReference<Scene>? m_scene;
    private bool m_hasScene;
    private bool m_showBox;

    /// The store the game gave (UseSave), in the run's saves.
    private SaveStoreHandle m_store;

    private bool m_warnedNoStore;

    public DialogueRunHost(DialogueSettings settings, RunBase run)
    {
        m_settings = settings;
        m_run = run;
        m_box = new DialogueStockBox(settings);
    }

    public DialogueStockBox Box => m_box;

    /// The store UseSave was given, as its handle.
    public SaveStoreHandle UsedSave => m_store;

    private bool BoxOn => m_showBox || m_settings.StockBox;

    private ResourceManager? Resources =>
        (Find(typeof(ResourceSource)) as ResourceSource)?.Manager;

    private Scene? CurrentScene
    {
        get
        {
            if (m_hasScene)
            {
                return ((m_scene != null) && m_scene.TryGetTarget(out Scene? named))
                    ? named
                    : null;
            }

            return m_run.Get<ApplicationRun>()?.CurrentScene;
        }
    }

    /// The store the game gave, where the flags and a conversation's place are kept; null (told
    /// once) when there is none or it is gone, which keeps them in scratch.
    private SaveFile? Store
    {
        get
        {
            RunSaves? saves = m_run.Get<RunSaves>();
            SaveFile? file = saves?.Resolve(m_store);
            if ((file == null) && !m_warnedNoStore)
            {
                m_warnedNoStore = true;
                GlobalLogger.Log(LogLevel.Warning,
                    $"Dialogue: no save store to keep the flags in (UseSave with the game's slot or global store); they last this run only");
            }

            return file;
        }
    }

    /// The runner the stock box advances and answers (BORROWED: the one holding this host).
    public void SetRunner(DialogueRunner runner) => m_runner = runner;

    /// Loads `resource` for the dialogue file `id` in place of its cooked form (a preview of its
    /// text as it is edited); null goes back to the cooked one.
    public void SetDialogue(Guid id, DialogueResource? resource)
    {
        m_previewId = id;
        m_preview = resource;
    }

    /// Shows the stock box whatever the settings say (a preview).
    public void ShowStockBox(bool show) => m_showBox = show;

    /// Stages in `scene` rather than the run's current scene (null: the run's again).
    public void SetScene(Scene? scene)
    {
        m_scene = (scene != null) ? new WeakReference<Scene>(scene) : null;
        m_hasScene = scene != null;
    }

    /// Plays the speaker `speaker` as `entity` in what follows (invalid: the cast's again).
    public void Bind(string speaker, EntityHandle entity)
    {
        for (int i = 0; i < m_bindings.Count; i++)
        {
            if (m_bindings[i].Speaker != speaker)
            {
                continue;
            }

            if (entity.IsAssigned)
            {
                m_bindings[i] = (speaker, entity);
            }
            else
            {
                m_bindings.RemoveAt(i);
            }

            return;
        }

        if (entity.IsAssigned)
        {
            m_bindings.Add((speaker, entity));
        }
    }

    /// Keeps the flags and a conversation's place in `store` (the game's: a slot it opened, or the
    /// global store). Until it is given one, or once that store is gone, they are kept in scratch
    /// for the run, with one warning. Giving a store drops the scratch. False, and nothing changed,
    /// for a slot read (read only) or a store that is not there (or not this run's).
    public bool UseSave(SaveStore store)
    {
        RunSaves? saves = m_run.Get<RunSaves>();
        if ((saves == null) || (store.Saves != saves) || (saves.Resolve(store.Handle) == null))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Dialogue: UseSave: that store is not there (closed, deleted, or never opened); the flags stay where they were");
            return false;
        }

        if (saves.IsReadOnly(store.Handle))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Dialogue: UseSave: a slot read (Saves.ReadSlot) is read only; give the slot opened with Saves.OpenSlot");
            return false;
        }

        m_store = store.Handle;
        m_warnedNoStore = false;

        // What played before the store belongs to no playthrough.
        m_scratch.Clear();
        return true;
    }

    public DialogueResource? LoadDialogue(Guid id)
    {
        if ((m_preview != null) && (id == m_previewId))
        {
            return m_preview;
        }

        return Load<DialogueResource>(id);
    }

    public DialogueCastResource? LoadCast(Guid id) => Load<DialogueCastResource>(id);

    public bool ReadFlag(string key)
    {
        SaveFile? save = Store;
        return (save == null) ? (Scratch(key) == "true") : save.Values.GetBool(key, false);
    }

    public void WriteFlag(string key, bool value)
    {
        SaveFile? save = Store;
        if (save == null)
        {
            WriteScratch(key, value ? "true" : "false");
        }
        else if (save.Values.SetBool(key, value))
        {
            save.MarkChanged();
        }
    }

    public string ReadText(string key)
    {
        SaveFile? save = Store;
        return (save != null) ? save.Values.GetText(key, string.Empty) : Scratch(key);
    }

    public void WriteText(string key, string text)
    {
        SaveFile? save = Store;
        if (save == null)
        {
            WriteScratch(key, text);
            return;
        }

        if ((text.Length == 0) ? save.Values.Remove(key) : save.Values.SetText(key, text))
        {
            save.MarkChanged();
        }
    }

    public string ActionLabel(string action)
    {
        if (Find(typeof(ActionRuntime)) is not ActionRuntime runtime)
        {
            return string.Empty;
        }

        Diligent.Input.InputKind kind =
            (Find(typeof(InputKindTracker)) is InputKindTracker kinds)
                ? kinds.Kind
                : Diligent.Input.InputKind.Pointer;
        Binding? binding = ShownBinding.For(runtime, action, string.Empty, kind);
        if (binding == null)
        {
            return string.Empty;
        }

        StringBuilder name = new StringBuilder();
        BindingNames.DescribeBinding(binding.Value, name);
        return name.ToString();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A staged sequence drives its targets by reflection, which the sequence system's own note explains; a game with dialogue in it is not trimmed.")]
    public uint Stage(DialogueStep staged, DialogueCastResource? cast)
    {
        ArgumentNullException.ThrowIfNull(staged);

        Scene? scene = CurrentScene;
        if (scene == null)
        {
            return 0;
        }

        switch (staged.Kind)
        {
            case DialogueStepKind.Play:
                return StagePlay(scene, staged, cast);

            case DialogueStepKind.Sound:
                StageSound(scene, staged, cast);

                // A sound never holds the conversation.
                return 0;

            case DialogueStepKind.Fade:
                m_fadeScene = new WeakReference<Scene>(scene);
                m_fadeColor = staged.HasColor ? staged.Color : m_settings.FadeColor;

                // A fade in from nothing held starts at full: a conversation that opens on one.
                m_fadeFrom = (staged.FadeIn && (m_fadeAmount <= 0.0f)) ? 1.0f : m_fadeAmount;
                m_fadeTo = staged.FadeIn ? 0.0f : 1.0f;
                m_fadeSeconds = (staged.Seconds >= 0.0f) ? staged.Seconds : m_settings.FadeSeconds;
                m_fadeTime = 0.0f;
                m_fadeToken = m_nextToken++;
                UpdateFade(0.0f);
                return m_fadeToken;

            case DialogueStepKind.Sequence:
                return StageSequence(scene, staged, cast);

            default:
                return 0;
        }
    }

    public bool IsStaging(uint token)
    {
        if ((token != 0) && (token == m_fadeToken))
        {
            return true;
        }

        for (int i = 0; i < m_staged.Count; i++)
        {
            if (m_staged[i].Token != token)
            {
                continue;
            }

            bool going = false;
            Scene? scene = CurrentScene;
            if (scene != null)
            {
                if (m_staged[i].Kind == DialogueStepKind.Play)
                {
                    going = scene.IsValid(m_staged[i].Entity)
                        && OneShots.IsPlaying(scene, m_staged[i].Entity);
                }
                else
                {
                    SequenceSystem? system = scene.GetSystem<SequenceSystem>();
                    Diligent.Sequencing.SequencePlay? play = system?.Find(m_staged[i].Play);
                    going = (play != null) && !play.IsFinished;
                }
            }

            if (!going)
            {
                m_staged.RemoveAt(i);
            }

            return going;
        }

        return false;
    }

    /// The fade's clock, then the stock box's: its typing, and what the player pressed in it.
    public void Update(float deltaTime)
    {
        UpdateFade(deltaTime);
        if (!BoxOn || !m_box.IsShown || (m_runner == null))
        {
            return;
        }

        bool pressed = false;
        if (Find(typeof(ActionRuntime)) is ActionRuntime input)
        {
            pressed = input.WasPressed(input.Resolve(m_settings.AdvanceAction));
        }

        DialogueBoxRequest request = m_box.Update(deltaTime, pressed);
        if (request.Choose >= 0)
        {
            _ = m_runner.Choose(request.Choose);
        }
        else if (request.Advance)
        {
            _ = m_runner.Advance();
        }
    }

    public void OnLine(DialogueLineNotice notice, DialogueSpeaker? speaker)
    {
        ArgumentNullException.ThrowIfNull(notice);

        StopTalking();
        if ((speaker != null) && (speaker.Voice != Guid.Empty))
        {
            _ = m_run.Get<RunAudio>()?.PlayOneShot(speaker.Voice);
        }

        if (BoxOn && BoxPlace(out GuiSubsystem? gui, out ScreenStack? stack))
        {
            m_box.ShowLine(gui!, stack!, BoxLook(), notice, speaker);
        }

        Scene? scene = CurrentScene;
        if ((scene != null) && (speaker != null) && (speaker.Talk != Guid.Empty))
        {
            EntityHandle entity = EntityOf(scene, notice.Speaker, speaker);
            if (entity.IsAssigned)
            {
                OneShots.Play(scene, entity, speaker.Talk,
                    new OneShotSettings(1.0f, 0.2f, 0.2f, -1));
                m_talkScene = new WeakReference<Scene>(scene);
                m_talker = entity;
            }
        }

        Publish(DialogueEvents.Line, notice);
    }

    public void OnLineEnded() => StopTalking();

    public void OnChoice(DialogueChoiceNotice notice)
    {
        if (BoxOn && BoxPlace(out GuiSubsystem? gui, out ScreenStack? stack))
        {
            m_box.ShowChoice(gui!, stack!, BoxLook(), notice);
        }

        Publish(DialogueEvents.Choice, notice);
    }

    public void OnCommand(DialogueCommandNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);

        // An entity argument is looked for in the run's scene, as it is now.
        Scene? scene = CurrentScene;
        if (scene != null)
        {
            notice.Scene = new WeakReference<Scene>(scene);
        }

        Publish(DialogueEvents.Command, notice);
    }

    public void OnEnded(DialogueEndedNotice notice)
    {
        m_box.Hide();
        Publish(DialogueEvents.Ended, notice);
    }

    /// The run is going: the talk clip stopped and the fade let go of, which the Beef did in the
    /// host's destructor.
    public void Detach()
    {
        StopTalking();
        ReleaseFade();
        foreach (ResourceHold hold in m_holds.Values)
        {
            hold.Dispose();
        }

        m_holds.Clear();
    }

    // Whether the game bound `speaker`.
    private bool IsBound(string speaker)
    {
        foreach ((string Speaker, EntityHandle Entity) binding in m_bindings)
        {
            if (binding.Speaker == speaker)
            {
                return true;
            }
        }

        return false;
    }

    // The entity that plays `speaker` (`entry` its cast entry, null for none) in `scene`: the
    // game's binding, else the entity the cast names; invalid, told once, when none.
    private EntityHandle EntityOf(Scene scene, string speaker, DialogueSpeaker? entry)
    {
        foreach ((string Speaker, EntityHandle Entity) binding in m_bindings)
        {
            if ((binding.Speaker == speaker) && scene.IsValid(binding.Entity))
            {
                return binding.Entity;
            }
        }

        if ((entry != null) && (entry.Entity.Length != 0))
        {
            EntityHandle entity = scene.FindEntityByName(entry.Entity);
            if (entity.IsAssigned)
            {
                return entity;
            }
        }

        if (m_unplaced.Contains(speaker))
        {
            return EntityHandle.Invalid;
        }

        m_unplaced.Add(speaker);
        GlobalLogger.Log(LogLevel.Warning,
            $"Dialogue: the speaker `{speaker}` has no entity in the scene: bind one or name one in the cast");
        return EntityHandle.Invalid;
    }

    // The service the run's behaviours would find of type `type`: the run's, then the
    // application's.
    private object? Find(Type type)
    {
        BehaviorRunHost? behaviors = m_run.Get<BehaviorRunHost>();
        return (behaviors != null) ? behaviors.FindService(type) : m_run.FindService(type);
    }

    private T? Load<T>(Guid id)
        where T : class
    {
        ResourceManager? resources = Resources;
        if ((resources == null) || (id == Guid.Empty))
        {
            return null;
        }

        Proxy<T> proxy = resources.Bind<T>(id);
        ResourceHandle? handle = proxy.Handle;
        if ((handle != null) && !m_holds.ContainsKey(id))
        {
            m_holds[id] = new ResourceHold(handle);
        }

        return proxy.Get;
    }

    // The store of a run with no save: `key`'s value, empty when it has none.
    private string Scratch(string key) =>
        m_scratch.TryGetValue(key, out string? value) ? value : string.Empty;

    // Sets `key` to `value` in the store of a run with no save (empty removes it).
    private void WriteScratch(string key, string value)
    {
        if (value.Length == 0)
        {
            _ = m_scratch.Remove(key);
            return;
        }

        m_scratch[key] = value;
    }

    private uint StagePlay(Scene scene, DialogueStep staged, DialogueCastResource? cast)
    {
        EntityHandle entity = EntityOf(scene, staged.Speaker, cast?.Find(staged.Speaker));
        if (!entity.IsAssigned || (staged.Asset == Guid.Empty))
        {
            return 0;
        }

        if (m_talker == entity)
        {
            // The clip takes over from the talk.
            m_talker = EntityHandle.Invalid;
        }

        OneShots.Play(scene, entity, staged.Asset, new OneShotSettings());
        uint token = m_nextToken++;
        m_staged.Add(new Staged
        {
            Token = token,
            Kind = staged.Kind,
            Entity = entity,
        });

        return token;
    }

    private void StageSound(Scene scene, DialogueStep staged, DialogueCastResource? cast)
    {
        ResourceManager? resources = Resources;
        RunAudio? audio = m_run.Get<RunAudio>();
        if ((resources == null) || (audio == null) || (staged.Asset == Guid.Empty))
        {
            return;
        }

        Instance? instance = resources.Database?.GetInstance(staged.Asset);
        bool cue = (instance != null)
            && (instance.TypeName == typeof(SoundCueSource).FullName);
        EntityHandle at = (staged.Speaker.Length == 0)
            ? EntityHandle.Invalid
            : EntityOf(scene, staged.Speaker, cast?.Find(staged.Speaker));
        if (at.IsAssigned)
        {
            Float3 position = scene.GetWorldPosition(at);
            _ = cue ? audio.PlayCue3D(staged.Asset, position)
                : audio.PlayOneShot3D(staged.Asset, position);
        }
        else
        {
            _ = cue ? audio.PlayCue(staged.Asset) : audio.PlayOneShot(staged.Asset);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "See Stage: the sequence it plays binds its targets by reflection.")]
    private uint StageSequence(Scene scene, DialogueStep staged, DialogueCastResource? cast)
    {
        SequenceSystem? system = scene.GetSystem<SequenceSystem>();
        SequenceResource? sequence = Load<SequenceResource>(staged.Asset);
        if ((system == null) || (sequence == null))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Dialogue: sequence: `{staged.Name}` did not load");
            return 0;
        }

        // Each of its bindings named for a speaker is that speaker's entity; one named for no
        // speaker is the level entity of its name (a prop the scene moves: a cart, a door).
        List<(string Name, EntityHandle Entity)> filled = [];
        foreach (Diligent.Sequencing.SequenceBinding binding in sequence.Sequence.Bindings)
        {
            DialogueSpeaker? speaker = cast?.Find(binding.Name);
            EntityHandle entity = ((speaker != null) || IsBound(binding.Name))
                ? EntityOf(scene, binding.Name, speaker)
                : scene.FindEntityByName(binding.Name);
            if (entity.IsAssigned)
            {
                filled.Add((binding.Name, entity));
            }
        }

        uint play = system.Play(sequence, staged.Asset,
            Diligent.Sequencing.SequenceFinish.Release, EntityHandle.Invalid,
            m_holds.TryGetValue(staged.Asset, out ResourceHold? hold) ? hold.Handle : null,
            running =>
            {
                foreach ((string Name, EntityHandle Entity) binding in filled)
                {
                    running.Bind(binding.Name, binding.Entity);
                }
            });

        uint token = m_nextToken++;
        m_staged.Add(new Staged
        {
            Token = token,
            Kind = staged.Kind,
            Play = play,
        });

        return token;
    }

    // The box's markup and sheet: the project's (`StockBoxDocument`, `StockBoxSheet`) each when it
    // loads, else the plugin's built in.
    private DialogueBoxLook BoxLook()
    {
        DialogueBoxLook look = new DialogueBoxLook();
        if (m_settings.StockBoxDocument != Guid.Empty)
        {
            GuiDocument? document = Load<GuiDocument>(m_settings.StockBoxDocument);
            if (document != null)
            {
                look.Markup = document.Markup;
            }
        }

        if (look.Markup.Length == 0)
        {
            look.Markup = DialogueStockBox.Markup;
        }

        if (m_settings.StockBoxSheet != Guid.Empty)
        {
            GuiStyleSheet? sheet = Load<GuiStyleSheet>(m_settings.StockBoxSheet);
            if (sheet != null)
            {
                look.Css = sheet.Css;
            }
        }

        if (look.Css.Length == 0)
        {
            look.Css = DialogueStockBox.Sheet;
        }

        return look;
    }

    // The GUI and the run's screen stack the box goes on; false when there are none.
    private bool BoxPlace(out GuiSubsystem? gui, out ScreenStack? stack)
    {
        gui = m_run.Get<BehaviorRunHost>()?.Subsystems?.GetSubsystem<GuiSubsystem>();
        stack = gui?.ScreensFor(m_run);
        return stack != null;
    }

    private void UpdateFade(float deltaTime)
    {
        if (m_fadeToken == 0)
        {
            return;
        }

        m_fadeTime += deltaTime;
        float t = (m_fadeSeconds > 0.0f)
            ? System.Math.Min(1.0f, m_fadeTime / m_fadeSeconds)
            : 1.0f;
        m_fadeAmount = m_fadeFrom + ((m_fadeTo - m_fadeFrom) * t);
        if (t >= 1.0f)
        {
            m_fadeToken = 0;
        }

        PostProcessSystem? post = FadeScene()?.GetSystem<PostProcessSystem>();
        if (post == null)
        {
            return;
        }

        if ((m_fadeAmount <= 0.0f) && (m_fadeToken == 0))
        {
            // Faded in: nothing held.
            post.FadeClaims.Release(this);
            return;
        }

        // Over the sequences' fades: what a conversation fades to holds until it fades in again.
        post.FadeClaims.Claim(this, ulong.MaxValue, new ScreenFade(
            new Color(m_fadeColor.X, m_fadeColor.Y, m_fadeColor.Z, m_fadeColor.W), m_fadeAmount));
    }

    private Scene? FadeScene() =>
        ((m_fadeScene != null) && m_fadeScene.TryGetTarget(out Scene? scene)) ? scene : null;

    private void ReleaseFade()
    {
        PostProcessSystem? post = FadeScene()?.GetSystem<PostProcessSystem>();
        post?.FadeClaims.Release(this);
        m_fadeToken = 0;
        m_fadeAmount = 0.0f;
    }

    private void StopTalking()
    {
        Scene? scene = ((m_talkScene != null) && m_talkScene.TryGetTarget(out Scene? talking))
            ? talking
            : null;
        if ((scene != null) && m_talker.IsAssigned && scene.IsValid(m_talker))
        {
            OneShots.Stop(scene, m_talker, 0.2f);
        }

        m_talker = EntityHandle.Invalid;
    }

    // The notice goes on the bus as it is: the collector owns it, where the Beef handed the bus
    // the payload to delete once delivered.
    private void Publish(string name, object notice) =>
        m_run.Events?.Publish(new StringHash(name), notice);

    private struct Staged
    {
        public uint Token;
        public DialogueStepKind Kind;

        /// A one-shot's.
        public EntityHandle Entity;

        /// A sequence's.
        public uint Play;
    }
}

/// The animators' one-shots as the script facade dispatched them: the graph's manager when the
/// entity has a graph, else the skeletal animator's. The facade is gone with the scripting and
/// this is the dispatch it did, kept in one place because the dialogue stages through it three
/// ways (a clip, a talk loop, and stopping either).
internal static class OneShots
{
    public static void Play(Scene scene, EntityHandle entity, Guid clip, OneShotSettings settings)
    {
        AnimationGraphComponentManager? graphs = scene.GetSystem<AnimationGraphComponentManager>();
        if ((graphs != null) && graphs.Has(entity))
        {
            graphs.PlayOneShot(entity, clip, settings);
            return;
        }

        scene.GetSystem<SkeletalAnimationComponentManager>()?.PlayOneShot(entity, clip, settings);
    }

    public static void Stop(Scene scene, EntityHandle entity, float blendOut)
    {
        AnimationGraphComponentManager? graphs = scene.GetSystem<AnimationGraphComponentManager>();
        if ((graphs != null) && graphs.Has(entity))
        {
            graphs.StopOneShot(entity, blendOut);
            return;
        }

        scene.GetSystem<SkeletalAnimationComponentManager>()?.StopOneShot(entity, blendOut);
    }

    public static bool IsPlaying(Scene scene, EntityHandle entity)
    {
        AnimationGraphComponentManager? graphs = scene.GetSystem<AnimationGraphComponentManager>();
        if ((graphs != null) && graphs.Has(entity))
        {
            return graphs.IsPlayingOneShot(entity);
        }

        return scene.GetSystem<SkeletalAnimationComponentManager>()?.IsPlayingOneShot(entity)
            ?? false;
    }
}

/// The runner a run holds, with the run's host (`run.Get&lt;DialogueRunService&gt;()`).
/// DISPOSABLE, which the Beef's service was not: a Beef run DELETED a service it owned when it
/// was removed, and the host's destructor let go of the scene's fade and the resources it held.
/// A C# run disposes an owned service instead, so what that destructor did lives here; without it
/// a plugin unloading mid conversation would leave the scene faded to black with no one to lift
/// it.
public sealed class DialogueRunService : DialogueRunner, IDisposable
{
    private readonly DialogueRunHost m_runHost;

    public DialogueRunService(DialogueSettings settings, RunBase run)
        : base(settings, new DialogueRunHost(settings, run))
    {
        m_runHost = (DialogueRunHost)Host;
        m_runHost.SetRunner(this);
    }

    /// The stock box (for tests).
    public DialogueStockBox Box => m_runHost.Box;

    /// The run's host, for a preview's hooks (SetDialogue, SetScene, ShowStockBox).
    public DialogueRunHost HostServices => m_runHost;

    /// The store the flags and a conversation's place are kept in (DialogueRunHost.UseSave).
    public bool UseSave(SaveStore store) => m_runHost.UseSave(store);

    /// Plays the speaker `speaker` as `entity` (invalid: the cast's entity again).
    public void Bind(string speaker, EntityHandle entity) => m_runHost.Bind(speaker, entity);

    /// The run is stopping: the runner's own clearing, then the host lets go of the scene it was
    /// staging in.
    public new void OnRunStopping(IRun run)
    {
        base.OnRunStopping(run);
        m_runHost.Detach();
    }

    /// Removed from its run (a plugin unloading, or the run itself going): everything the host
    /// holds let go of. The same call as a stop makes, which asking twice costs nothing, and a
    /// run that stops and plays again stages and releases again as before.
    public void Dispose() => m_runHost.Detach();
}

/// The contribution that gives every run its runner.
///
/// THE SCRIPT FACADE'S CONTRIBUTION IS GONE with the scripting: the Beef added a second service,
/// `Dialogue`, for scripts to call, and an idle one for a script outside every run. A behaviour
/// reaches the runner as a run service, so there is nothing to wrap.
public static class DialogueRun
{
    // The plugin's settings, which the contribution's install reads: set as the contribution is
    // made, and read only while it is installed, which ends as the plugin unloads.
    private static DialogueSettings? s_settings;

    /// The runner's contribution, reading `settings` (the plugin's, which outlive it).
    public static RunServiceContribution Contribution(DialogueSettings settings)
    {
        s_settings = settings;
        return new RunServiceContribution("dialogue", typeof(DialogueRunService), Install);
    }

    private static void Install(RunBase run)
    {
        if (s_settings != null)
        {
            run.Add(new DialogueRunService(s_settings, run));
        }
    }
}
