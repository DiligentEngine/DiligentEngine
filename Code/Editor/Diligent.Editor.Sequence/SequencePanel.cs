using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.PropertyAnimation;
using Diligent.GUI;
using Diligent.PropertyAnimation;
using Diligent.Scenes;
using Diligent.Sequencing;
using Action = System.Action;
using PropertyValue = Diligent.PropertyAnimation.PropertyValue;
using SequenceData = Diligent.Sequencing.Sequence;

namespace Diligent.Editor.Sequence;

/// A track Track offers: a kind, and for a property track the property it animates.
public sealed class SequenceTrackOffer
{
    public Type? Kind { get; set; }

    public string Label { get; set; } = string.Empty;

    /// The part it is for; -1: the whole sequence.
    public int Binding { get; set; } = -1;

    public bool Property { get; set; }

    /// A property track's.
    public AnimatablePropertyInfo? Target { get; set; }

    public bool Enabled { get; set; } = true;

    public SequenceTrackOffer Clone() => new SequenceTrackOffer
    {
        Kind = Kind,
        Label = Label,
        Binding = Binding,
        Property = Property,
        Target = Target?.Clone(),
        Enabled = Enabled,
    };
}

/// A name of the cast and the entity filling it, as a sequence component's cast gives it.
public readonly struct SequencePanelCast
{
    public SequencePanelCast(string name, Guid entity)
    {
        Name = name;
        Entity = entity;
    }

    public string Name { get; }

    public Guid Entity { get; }
}

/// Authors a sequence in the scene, on the GUI from its markup (Data/Editor/SequencePanel.xml). The
/// scene page holds it under its viewport, beside the property animation panel, and shows it only
/// when asked (its toggle, the Scene menu, a sequence component's Edit Sequence): selecting an
/// entity never opens it. It edits a sequence asset of its own, never the scene: its own history,
/// Undo, Redo and Save on its bar, and its own unsaved mark; while it holds the focus Ctrl+Z, Ctrl+Y
/// and Ctrl+S act on the sequence.
///
/// The ruler (the sequence's markers), the dopesheet (key rows and section rows, by part) and the
/// curve view share one time axis (SequenceSource). The inspector beside them shows the chosen
/// track's fields (a section's clip, an event's name), and each edit there is one step of the
/// sequence's history. The cast is the panel's own: a sequence component's that plays the sequence,
/// then the scene's one entity of a part's name, and Cast fills a part with the scene's selection;
/// the bar names the parts nothing fills. Scrubbing or playing poses the scene through the game's own play (SequencePreview), put back
/// when the preview stops; the preview stands down while the scene simulates. Track offers every
/// registered kind (and a property track for each of the chosen part's animatable properties), so a
/// kind a domain or a plugin adds is offered with no list to extend.
[UnconditionalSuppressMessage("Reliability", "CA1001",
    Justification = "The menu and the inspector's source are GUI-side: the tree owns the nodes, "
        + "and Close lets the grid go of the source.")]
public sealed class SequencePanel
{
    public const string MarkupPath = "Editor/SequencePanel.xml";

    private readonly EditorContext m_context;

    /// BORROWED: the page's, which outlives it.
    private readonly Scene m_scene;

    /// The markup's tree owns it.
    private readonly Node? m_content;

    private readonly SequenceDocument m_document;
    private readonly SequenceSource m_source;
    private readonly SequencePreview m_preview;

    /// Reads the cast's properties: Track's property offers, and a new property track's first key.
    private readonly ClipPreview m_seeds;

    private readonly ClipTransport m_transport = new ClipTransport();
    private readonly TimeAxis m_axis;

    /// The tracks the curve view shows, as last chosen.
    private readonly List<int> m_shownTracks = [];

    /// The root's command handlers.
    private readonly List<uint> m_commands = [];

    // The markup's (its tree holds them).
    private readonly Dopesheet? m_sheet;
    private readonly CurveView? m_curves;
    private readonly TimeRuler? m_ruler;
    private readonly PropertyGrid? m_grid;
    private readonly Label? m_name;
    private readonly Label? m_trackName;
    private readonly Node? m_dirty;
    private readonly NumberField? m_length;
    private readonly Node? m_empty;
    private readonly Node? m_body;
    private readonly ButtonBase? m_save;
    private readonly ButtonBase? m_undo;
    private readonly ButtonBase? m_redo;
    private readonly ButtonBase? m_play;
    private readonly ButtonBase? m_cast;
    private readonly Label? m_unfilled;
    private readonly ButtonBase? m_addTrack;
    private readonly ButtonBase? m_addSection;
    private readonly ButtonBase? m_addMarker;
    private readonly ButtonBase? m_addHold;
    private readonly ButtonBase? m_remove;
    private readonly ButtonBase? m_restart;
    private readonly ButtonBase? m_stop;

    /// The chosen track's fields; null: none or several chosen.
    private FieldPropertySource? m_inspected;

    private int m_inspectedTrack = -1;
    private ulong m_inspectedVersion;
    private bool m_simulating;

    /// The transport moving the playhead: not a scrub.
    private bool m_moving;

    private Menu? m_menu;

    /// Over `scene` (the page's, which outlives it), its markup `content` loaded; `refs` (may be
    /// null) picks the assets the inspector refers to.
    public SequencePanel(EditorContext context, Scene scene, Node? content,
        ResourceRefServices? refs)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(scene);

        m_context = context;
        m_scene = scene;
        m_content = content;
        m_document = new SequenceDocument(context);
        m_source = new SequenceSource(m_document);
        m_preview = new SequencePreview(scene, context.Resources);
        m_seeds = new ClipPreview(scene);
        m_document.OnChanged = Changed;

        // One axis under the ruler, the dopesheet and the curve view; a scrub poses the scene.
        m_axis = new TimeAxis
        {
            PixelsPerSecond = 80.0f,
            FrameRate = 30.0f,
            Duration = m_document.Length,
        };

        m_axis.SetOnPlayheadChanged(time =>
        {
            if (m_moving)
            {
                return;
            }

            m_transport.SetTime(time);
            Pose();
        });

        m_ruler = Find<TimeRuler>("seq-ruler");
        if (m_ruler != null)
        {
            m_ruler.TimeAxis = m_axis;
            m_ruler.MarkerSource = m_source.Markers;
        }

        m_sheet = Find<Dopesheet>("seq-sheet");
        if (m_sheet != null)
        {
            m_sheet.TimeAxis = m_axis;
            m_sheet.Source = m_source;
        }

        m_curves = Find<CurveView>("seq-curves");
        if (m_curves != null)
        {
            m_curves.TimeAxis = m_axis;
            m_curves.Source = m_source;
        }

        m_grid = Find<PropertyGrid>("seq-inspector");
        if ((m_grid != null) && (refs != null))
        {
            ResourceRefEditor.Register(m_grid.Editors, refs);
        }

        m_name = Find<Label>("seq-name");
        m_trackName = Find<Label>("seq-track-name");
        m_dirty = Find<Node>("seq-dirty");
        m_unfilled = Find<Label>("seq-unfilled");
        m_empty = Find<Node>("seq-empty");
        m_body = Find<Node>("seq-body");
        m_length = Find<NumberField>("seq-length");
        m_length?.SetOnValueChanged(value => SetLength((float)value));

        _ = Wire("seq-new", () => RequestNewSequence?.Invoke());
        _ = Wire("seq-open", () => RequestOpenSequence?.Invoke());
        m_save = Wire("seq-save", () => _ = Save());
        m_undo = Wire("seq-undo", Undo);
        m_redo = Wire("seq-redo", Redo);
        m_cast = Wire("seq-cast", OpenCastMenu);
        m_addTrack = Wire("seq-add-track", OpenTrackMenu);
        m_addSection = Wire("seq-add-section", () => _ = AddSectionAtPlayhead());
        m_addMarker = Wire("seq-add-marker", () => AddMarkerAtPlayhead(false));
        m_addHold = Wire("seq-add-hold", () => AddMarkerAtPlayhead(true));
        m_remove = Wire("seq-remove", () => _ = RemoveChosen());
        m_restart = Wire("seq-restart", Restart);
        _ = Wire("seq-frame", FrameCurves);
        _ = Wire("seq-close", () => RequestClose?.Invoke());
        m_stop = Wire("seq-stop", Stop);
        m_play = Find<ButtonBase>("seq-play");
        m_play?.SetOnToggled(on =>
        {
            if (on)
            {
                Play();
            }
            else
            {
                Pause();
            }
        });

        Find<ButtonBase>("seq-loop")?.SetOnToggled(SetLooping);

        // A cutscene plays once.
        m_transport.SetLooping(false);

        // The keys it binds, while it holds the focus: the sequence's, never the scene's.
        if (m_content != null)
        {
            m_commands.Add(m_content.OnCommand("edit.undo",
                (ref CommandEvent command) => Undo()));
            m_commands.Add(m_content.OnCommand("edit.redo",
                (ref CommandEvent command) => Redo()));
            m_commands.Add(m_content.OnCommand("file.save",
                (ref CommandEvent command) => _ = Save()));
        }

        Changed();
    }

    // === The page's seams ===

    /// The scene's selected entity; null or empty: none.
    public Func<Guid>? SelectedEntity { get; set; }

    /// New and Open: the page's dialogs, which end by LoadSequence. Null: the buttons do nothing.
    public Action? RequestNewSequence { get; set; }

    public Action? RequestOpenSequence { get; set; }

    /// Runs `proceed` now, or once the user has saved or discarded the unsaved sequence (the page's
    /// prompt); null: at once.
    public Action<Action>? GuardUnsaved { get; set; }

    /// The bar's Close: the page hides the panel (the sequence stays open in it). Null: nothing.
    public Action? RequestClose { get; set; }

    public Node? Content => m_content;

    // === For tests ===

    public SequenceDocument Document => m_document;

    public SequenceSource Source => m_source;

    public SequencePreview Preview => m_preview;

    public ClipTransport Transport => m_transport;

    public Dopesheet? Sheet => m_sheet;

    public TimeAxis Axis => m_axis;

    public FieldPropertySource? Inspected => m_inspected;

    /// The kind's name, as it shows it.
    public static string KindLabel(Type kind)
    {
        ArgumentNullException.ThrowIfNull(kind);

        DisplayNameAttribute? shown = TypeAttributeTable.Get<DisplayNameAttribute>(kind);
        return (shown != null) ? shown.Name : kind.Name;
    }

    /// Edits the sequence asset `sequenceId` (false: no such sequence), the transport stopped at
    /// the start.
    public bool LoadSequence(Guid sequenceId)
    {
        m_preview.Stop();
        if (!m_document.Load(sequenceId))
        {
            return false;
        }

        m_preview.ClearCast();
        FillUnfilledByName();
        m_transport.Stop();
        MovePlayhead(0.0f);
        if (m_sheet != null)
        {
            m_sheet.SetSelection(default);
            m_sheet.ClearSelectedSection();
        }

        Pose();
        return true;
    }

    /// Asks about an unsaved sequence, then opens `sequenceId` and fills its cast with `cast` (a
    /// sequence component's).
    public void RequestEditSequence(Guid sequenceId, ReadOnlySpan<SequencePanelCast> cast)
    {
        List<SequencePanelCast> parts = [.. cast];

        void Open()
        {
            if (sequenceId != m_document.SequenceId)
            {
                _ = LoadSequence(sequenceId);
            }

            foreach (SequencePanelCast part in parts)
            {
                m_preview.Bind(part.Name, part.Entity);
            }

            FillUnfilledByName();
            Pose();
            ShowBar();
        }

        if ((GuardUnsaved != null) && m_document.IsDirty
            && (sequenceId != m_document.SequenceId))
        {
            GuardUnsaved(Open);
        }
        else
        {
            Open();
        }
    }

    public Result Save()
    {
        if (!m_document.HasSequence)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        Result saved = m_document.Save();
        if (saved.IsError)
        {
            m_context.Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                $"The sequence '{m_document.Name}' did not save; the Console says why."));
            return saved;
        }

        m_context.Notify(NoticeKind.Info, string.Create(CultureInfo.InvariantCulture,
            $"Saved the sequence '{m_document.Name}'."));
        return Result.Ok;
    }

    public void Undo()
    {
        if (m_document.Commands.CanUndo)
        {
            m_document.Commands.Undo();
        }
    }

    public void Redo()
    {
        if (m_document.Commands.CanRedo)
        {
            m_document.Commands.Redo();
        }
    }

    public void SetLength(float seconds) => m_document.Edit("sequence-length",
        sequence => sequence.Duration = System.Math.Max(0.0f, seconds));

    // === The cast ===

    /// Fills the part `name` with the entity selected in the scene.
    public void CastSelected(string name)
    {
        Guid entity = (SelectedEntity != null) ? SelectedEntity() : Guid.Empty;
        if (entity == Guid.Empty)
        {
            return;
        }

        m_preview.Bind(name, entity);
        Pose();
        ShowBar();
    }

    /// Adds a part named for the selected entity and fills it with it; its index, or -1.
    public int AddPartForSelected()
    {
        Guid entity = (SelectedEntity != null) ? SelectedEntity() : Guid.Empty;
        EntityHandle handle = (entity == Guid.Empty)
            ? EntityHandle.Invalid
            : m_scene.FindEntity(entity);
        if (!m_document.HasSequence || !handle.IsAssigned)
        {
            return -1;
        }

        // Named for the entity, made unique among the parts.
        string name = m_scene.GetEntityName(handle);
        if (name.Length == 0)
        {
            name = "Actor";
        }

        string unique = name;
        for (int n = 2; m_document.Sequence.FindBinding(unique) >= 0; n++)
        {
            unique = string.Create(CultureInfo.InvariantCulture, $"{name} {n}");
        }

        m_document.Edit("sequence-add-part",
            sequence => sequence.Bindings.Add(new SequenceBinding(unique)));
        m_preview.Bind(unique, entity);
        Pose();
        ShowBar();
        return m_document.Sequence.FindBinding(unique);
    }

    public Guid CastEntity(string name) => m_preview.BoundEntity(name);

    /// The sequence's parts no entity of the scene fills, in the sequence's order.
    public void UnfilledParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);
        outParts.Clear();
        if (!m_document.HasSequence)
        {
            return;
        }

        foreach (SequenceBinding binding in m_document.Sequence.Bindings)
        {
            Guid entity = m_preview.BoundEntity(binding.Name);
            if ((entity == Guid.Empty) || !m_scene.FindEntity(entity).IsAssigned)
            {
                outParts.Add(binding.Name);
            }
        }
    }

    // A part nothing filled takes the scene's one entity of its name, which is how a game that
    // binds by name casts it. Two of that name fill nothing: which one is meant is the user's to say.
    private void FillUnfilledByName()
    {
        List<string> unfilled = [];
        UnfilledParts(unfilled);
        foreach (string name in unfilled)
        {
            Guid only = Guid.Empty;
            int found = 0;
            m_scene.ForEachEntity(entity =>
            {
                if (m_scene.GetEntityName(entity) == name)
                {
                    only = m_scene.GetEntityId(entity);
                    found++;
                }
            });

            if (found == 1)
            {
                m_preview.Bind(name, only);
            }
        }
    }

    // === The tracks ===

    /// The tracks of the keys or the section chosen in the dopesheet, into `outTracks`.
    public void ChosenTracks(List<int> outTracks)
    {
        ArgumentNullException.ThrowIfNull(outTracks);

        outTracks.Clear();
        if (m_sheet == null)
        {
            return;
        }

        ReadOnlySpan<SequenceSource.Channel> channels = m_source.Channels;
        if (m_sheet.HasSelectedSection
            && (m_sheet.SelectedSection.Channel < channels.Length))
        {
            outTracks.Add(channels[m_sheet.SelectedSection.Channel].Track);
        }

        foreach (TimelineKeyRef key in m_sheet.Selection)
        {
            if ((key.Channel < 0) || (key.Channel >= channels.Length))
            {
                continue;
            }

            int track = channels[key.Channel].Track;
            if (!outTracks.Contains(track))
            {
                outTracks.Add(track);
            }
        }
    }

    /// The part of the first chosen track; else the first part; -1 when there is none.
    public int ChosenPart()
    {
        SequenceData sequence = m_document.Sequence;
        List<int> tracks = [];
        ChosenTracks(tracks);
        if ((tracks.Count != 0) && (tracks[0] < sequence.Tracks.Count))
        {
            int binding = sequence.Tracks[tracks[0]].Binding;
            if ((binding >= 0) && (binding < sequence.Bindings.Count))
            {
                return binding;
            }
        }

        return (sequence.Bindings.Count == 0) ? -1 : 0;
    }

    /// What Track offers, appended: every registered kind (for the chosen part when the kind needs
    /// one) and a property track for each of the chosen part's animatable properties without one.
    public void OfferedTracks(List<SequenceTrackOffer> outOffers)
    {
        ArgumentNullException.ThrowIfNull(outOffers);

        if (!m_document.HasSequence)
        {
            return;
        }

        SequenceData sequence = m_document.Sequence;
        int part = ChosenPart();
        string partName = (part >= 0) ? sequence.Bindings[part].Name : string.Empty;
        foreach (Type kind in SequenceTracks.Kinds)
        {
            // Offered per property below.
            if (kind == typeof(PropertySequenceTrack))
            {
                continue;
            }

            SequenceTrack? probe = MakeTrack(kind);
            if (probe == null)
            {
                continue;
            }

            SequenceTrackOffer offer = new SequenceTrackOffer
            {
                Kind = kind,
            };

            string kindName = KindLabel(kind);
            if (probe.NeedsBinding)
            {
                offer.Binding = part;
                offer.Enabled = part >= 0;
                offer.Label = (part >= 0)
                    ? string.Create(CultureInfo.InvariantCulture, $"{kindName} for {partName}")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"{kindName} (cast a part first)");
            }
            else
            {
                offer.Label = kindName;
            }

            outOffers.Add(offer);
        }

        // A property track for each of the scene's own (its settings), on no part.
        List<AnimatablePropertyInfo> sceneSeeds = [];
        m_seeds.SceneSeeds(sceneSeeds);
        foreach (AnimatablePropertyInfo seed in sceneSeeds)
        {
            if (HasPropertyTrack(sequence, -1, seed))
            {
                continue;
            }

            outOffers.Add(new SequenceTrackOffer
            {
                Kind = typeof(PropertySequenceTrack),
                Binding = -1,
                Property = true,
                Label = string.Create(CultureInfo.InvariantCulture,
                    $"Scene: {seed.Target}.{seed.PropertyPath}"),
                Target = seed,
            });
        }

        // A property track for each of the part's animatable properties without one.
        Guid entity = (part >= 0) ? m_preview.BoundEntity(partName) : Guid.Empty;
        if (entity == Guid.Empty)
        {
            return;
        }

        List<AnimatablePropertyInfo> seeds = [];
        m_seeds.TrackSeeds(entity, seeds);
        foreach (AnimatablePropertyInfo seed in seeds)
        {
            if (HasPropertyTrack(sequence, part, seed))
            {
                continue;
            }

            outOffers.Add(new SequenceTrackOffer
            {
                Kind = typeof(PropertySequenceTrack),
                Binding = part,
                Property = true,
                Label = string.Create(CultureInfo.InvariantCulture,
                    $"{partName}: {seed.Target}.{seed.PropertyPath}"),
                Target = seed,
            });
        }
    }

    public void AddTrack(SequenceTrackOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);

        if (!m_document.HasSequence || (offer.Kind == null) || !offer.Enabled)
        {
            return;
        }

        SequenceTrack? track = MakeTrack(offer.Kind);
        if (track == null)
        {
            return;
        }

        track.Binding = offer.Binding;
        if (offer.Property)
        {
            if ((track is not PropertySequenceTrack property) || (offer.Target == null))
            {
                return;
            }

            property.Property.Source = offer.Target.Source;
            property.Property.Target = offer.Target.Target;
            property.Property.PropertyPath = offer.Target.PropertyPath;
            property.Property.Kind = offer.Target.Kind;

            // It starts with what the part's entity, or the scene, shows now, keyed at the
            // playhead.
            Guid entity = (offer.Binding >= 0)
                ? m_preview.BoundEntity(m_document.Sequence.Bindings[offer.Binding].Name)
                : Guid.Empty;

            // The scene as it has it, not as posed.
            m_preview.Stop();

            PropertyValue value = m_seeds.Read(entity, offer.Target.Source, offer.Target.Target,
                offer.Target.PropertyPath);
            if (value.HasValue)
            {
                KeyFirst(property.Property, m_transport.Time, value);
            }
        }

        m_document.Edit("sequence-add-track", sequence => sequence.Tracks.Add(track));
    }

    /// Adds a section at the playhead to the chosen section track; false when none is chosen.
    public bool AddSectionAtPlayhead()
    {
        List<int> tracks = [];
        ChosenTracks(tracks);
        foreach (int t in tracks)
        {
            // A track of keys.
            if (m_document.Sequence.Tracks[t].KeyChannelCount != 0)
            {
                continue;
            }

            float time = m_transport.Time;
            int made = -1;
            m_document.Edit("sequence-add-section",
                sequence => made = sequence.Tracks[t].AddSection(time));
            return made >= 0;
        }

        return false;
    }

    /// Adds a marker (a hold, when `hold`) at the playhead.
    public void AddMarkerAtPlayhead(bool hold)
    {
        if (!m_document.HasSequence)
        {
            return;
        }

        float time = m_transport.Time;
        m_document.Edit(hold ? "sequence-add-hold" : "sequence-add-marker", sequence =>
        {
            int at = 0;
            while ((at < sequence.Markers.Count) && (sequence.Markers[at].Time <= time))
            {
                at++;
            }

            sequence.Markers.Insert(at,
                new SequenceMarker(time, hold ? "hold" : "marker", hold));
        });
    }

    /// Takes the chosen tracks away, one step; false with none chosen.
    public bool RemoveChosen()
    {
        List<int> tracks = [];
        ChosenTracks(tracks);
        if (tracks.Count == 0)
        {
            return false;
        }

        // What the tracks wrote goes back before they go.
        m_preview.Stop();
        if (m_sheet != null)
        {
            m_sheet.SetSelection(default);
            m_sheet.ClearSelectedSection();
        }

        // Last first, so each index still names its track.
        tracks.Sort((a, b) => b.CompareTo(a));
        m_document.Edit("sequence-remove-tracks", sequence =>
        {
            foreach (int t in tracks)
            {
                sequence.Tracks.RemoveAt(t);
            }
        });

        return true;
    }

    // === The transport ===

    public void Play()
    {
        m_transport.Play(m_document.Length);
        ShowBar();
    }

    public void Pause()
    {
        m_transport.Pause();
        ShowBar();
    }

    public void Stop()
    {
        m_transport.Stop();
        MovePlayhead(0.0f);

        // The start pose.
        Pose();
        ShowBar();
    }

    public void Restart()
    {
        m_transport.Stop();
        m_transport.Play(m_document.Length);
        MovePlayhead(0.0f);
        Pose();
        ShowBar();
    }

    public void SetLooping(bool looping) => m_transport.SetLooping(looping);

    /// The playhead moved to `time`, as a scrub of the ruler moves it.
    public void Scrub(float time) => m_axis.Playhead = time;

    /// The curves shown framed (the bar's Frame).
    public void FrameCurves() => m_curves?.FrameAll();

    /// Once a frame from the page: the transport, the preview (stood down while `simulating`), the
    /// inspector and the bar.
    public void Update(float dt, bool simulating)
    {
        if (simulating != m_simulating)
        {
            m_simulating = simulating;
            if (simulating)
            {
                // The scene's own plays run: the preview stands down.
                m_transport.Pause();
                m_preview.Stop();
            }

            ShowBar();
        }

        if (!m_simulating && m_transport.Advance(dt, m_document.Length))
        {
            MovePlayhead(m_transport.Time);
            Pose();
            if (!m_transport.IsPlaying)
            {
                // It stopped at the end.
                ShowBar();
            }
        }

        // The dopesheet tells no one of its choice: the curve view and the inspector follow it
        // here.
        ShowCurves();
        ShowInspector();
    }

    /// The preview put back (the page saving the scene, starting a simulation); Repose poses it
    /// again where the playhead stands.
    public void StopPreview() => m_preview.Stop();

    public void Repose() => Pose();

    /// The panel let go: the preview put back, the views and the grid let go of its sources.
    public void Close()
    {
        m_preview.Stop();
        if (m_grid != null)
        {
            m_grid.Source = null;
        }

        m_inspected = null;
        if (m_sheet != null)
        {
            m_sheet.Source = null;
        }

        if (m_curves != null)
        {
            m_curves.Source = null;
        }

        if (m_ruler != null)
        {
            m_ruler.MarkerSource = null;
        }

        if (m_content != null)
        {
            foreach (uint token in m_commands)
            {
                m_content.RemoveCommandHandler(token);
            }
        }

        m_commands.Clear();
    }

    private static void Enable(ButtonBase? button, bool on)
    {
        if (button != null)
        {
            button.Enabled = on;
        }
    }

    /// A new track of `kind`, made as a sequence being read makes it (each kind registers its
    /// factory), so no list of kinds is kept here; null when it cannot be.
    private static SequenceTrack? MakeTrack(Type kind) =>
        GlobalSerializableRegistry.Current.Create(TypeId.Of(kind.FullName!)) as SequenceTrack;

    private static bool HasPropertyTrack(SequenceData sequence, int binding,
        AnimatablePropertyInfo seed)
    {
        foreach (SequenceTrack track in sequence.Tracks)
        {
            if (track is PropertySequenceTrack property)
            {
                if ((track.Binding == binding) && (property.Property.Source == seed.Source)
                    && (property.Property.Target == seed.Target)
                    && (property.Property.PropertyPath == seed.PropertyPath))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The value's parts keyed into a new property track at `time`.
    private static void KeyFirst(PropertyTrack track, float time, PropertyValue value)
    {
        void Set(int channel, float v)
        {
            CurveKey key = new CurveKey(time, v, CurveKeyInterpolation.Cubic)
            {
                TangentMode = CurveTangentMode.Auto,
            };

            track.Channels[channel].AddKey(key);
            track.Channels[channel].ApplyTangentModes();
        }

        switch (track.Kind)
        {
            case TrackValueKind.Float:
                if (value.Kind == TrackValueKind.Float)
                {
                    Set(0, value.Scalar);
                }

                break;

            case TrackValueKind.Float3:
                if (value.Kind == TrackValueKind.Float3)
                {
                    Set(0, value.Vector.X);
                    Set(1, value.Vector.Y);
                    Set(2, value.Vector.Z);
                }

                break;

            case TrackValueKind.Color:
                if (value.Kind == TrackValueKind.Color)
                {
                    Set(0, value.Color.R);
                    Set(1, value.Color.G);
                    Set(2, value.Color.B);
                    Set(3, value.Color.A);
                }

                break;

            default:
                if (value.Kind == TrackValueKind.Quat)
                {
                    track.QuatKeys.Add(new QuatKey(time, value.Rotation));
                }

                break;
        }
    }

    // === Showing it ===

    private void Changed()
    {
        m_source.Refresh();
        m_axis.Duration = m_document.Length;

        float length = m_document.Length;
        if ((m_length != null) && ((float)m_length.Value != length))
        {
            m_length.Value = length;
        }

        // An edit, an undo: the scene shows the sequence as it is now.
        Pose();
        ShowBar();
    }

    private void Pose()
    {
        if (m_simulating || !m_document.HasSequence
            || (m_document.Sequence.Tracks.Count == 0))
        {
            m_preview.Stop();
            return;
        }

        m_preview.Pose(m_document.Sequence, m_document.Version, m_transport.Time);
    }

    // The playhead where the transport has it (not a scrub: the pose is the caller's).
    private void MovePlayhead(float time)
    {
        m_moving = true;
        m_axis.Playhead = time;
        m_moving = false;
    }

    private void ShowCurves()
    {
        List<int> tracks = [];
        ChosenTracks(tracks);

        bool same = tracks.Count == m_shownTracks.Count;
        for (int i = 0; same && (i < tracks.Count); i++)
        {
            same = tracks[i] == m_shownTracks[i];
        }

        if (same)
        {
            return;
        }

        m_shownTracks.Clear();
        m_shownTracks.AddRange(tracks);
        m_source.ShowTracks(CollectionsMarshal.AsSpan(tracks));
    }

    private void ShowInspector()
    {
        List<int> tracks = [];
        ChosenTracks(tracks);

        int chosen = (tracks.Count == 1) ? tracks[0] : -1;
        if ((chosen == m_inspectedTrack) && (m_document.Version == m_inspectedVersion))
        {
            return;
        }

        m_inspectedTrack = chosen;
        m_inspectedVersion = m_document.Version;

        SequenceData sequence = m_document.Sequence;
        if ((chosen < 0) || (chosen >= sequence.Tracks.Count))
        {
            if (m_grid != null)
            {
                m_grid.Source = null;
            }

            m_inspected = null;
            if (m_trackName != null)
            {
                m_trackName.Text = (tracks.Count == 0)
                    ? "No track chosen"
                    : "Several tracks chosen";
            }

            return;
        }

        SequenceTrack track = sequence.Tracks[chosen];
        if (m_trackName != null)
        {
            m_trackName.Text = string.Create(CultureInfo.InvariantCulture,
                $"{SequenceSource.TrackLabel(track)} ({KindLabel(track.GetType())})");
        }

        // The track is rebuilt by each step: the grid finds it again by its place, and an edit
        // there is one step of the sequence's.
        int index = chosen;
        FieldPropertySource inspected = new FieldPropertySource(track.GetType(), 1,
            objectIndex =>
            {
                SequenceData now = m_document.Sequence;
                return (index < now.Tracks.Count) ? now.Tracks[index] : null;
            },
            apply =>
            {
                SequenceData now = m_document.Sequence;
                if (index >= now.Tracks.Count)
                {
                    return;
                }

                apply(0, now.Tracks[index]);
                m_document.RecordEdit("sequence-inspector");
            },
            m_context.Resources);

        if (m_grid != null)
        {
            m_grid.Source = inspected;
        }

        m_inspected = inspected;
    }

    private void ShowBar()
    {
        bool open = m_document.HasSequence;
        if (m_name != null)
        {
            m_name.Text = open ? m_document.Name : "No sequence";
        }

        if (m_dirty != null)
        {
            m_dirty.Displayed = m_document.IsDirty;
        }

        if (m_unfilled != null)
        {
            List<string> unfilled = [];
            UnfilledParts(unfilled);
            m_unfilled.Displayed = unfilled.Count > 0;
            m_unfilled.Text = (unfilled.Count == 0)
                ? string.Empty
                : "No entity: " + string.Join(", ", unfilled);
        }

        if (m_empty != null)
        {
            m_empty.Displayed = !open;
        }

        if (m_body != null)
        {
            m_body.Displayed = open;
        }

        bool editable = open && !m_simulating;
        Enable(m_save, m_document.IsDirty);
        Enable(m_undo, m_document.Commands.CanUndo);
        Enable(m_redo, m_document.Commands.CanRedo);
        Enable(m_cast, editable);
        Enable(m_addTrack, editable);
        Enable(m_addSection, editable);
        Enable(m_addMarker, editable);
        Enable(m_addHold, editable);
        Enable(m_remove, editable);
        Enable(m_play, editable);
        Enable(m_restart, editable);
        Enable(m_stop, editable);
        if (m_play != null)
        {
            m_play.Checked = m_transport.IsPlaying;
        }
    }

    private void OpenCastMenu()
    {
        if ((m_cast == null) || !m_document.HasSequence)
        {
            return;
        }

        m_menu = new Menu();
        m_menu.SetAutoWidth(true);

        bool selected = (SelectedEntity != null) && (SelectedEntity() != Guid.Empty);
        foreach (SequenceBinding binding in m_document.Sequence.Bindings)
        {
            string name = binding.Name;
            Guid entity = m_preview.BoundEntity(name);
            EntityHandle handle = (entity == Guid.Empty)
                ? EntityHandle.Invalid
                : m_scene.FindEntity(entity);
            string label = handle.IsAssigned
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Bind {name} to selection (now {m_scene.GetEntityName(handle)})")
                : string.Create(CultureInfo.InvariantCulture,
                    $"Bind {name} to selection (unbound)");
            m_menu.AddItem(label, () => CastSelected(name)).Enabled = selected;
        }

        m_menu.AddItem("Add part for selection", () => _ = AddPartForSelected())
            .Enabled = selected;
        m_menu.OpenBelow(m_cast, m_cast);
    }

    private void OpenTrackMenu()
    {
        if (m_addTrack == null)
        {
            return;
        }

        // Made fresh each time: what it offers follows the parts and the tracks.
        m_menu = new Menu();
        m_menu.SetAutoWidth(true);

        List<SequenceTrackOffer> offers = [];
        OfferedTracks(offers);
        foreach (SequenceTrackOffer offer in offers)
        {
            SequenceTrackOffer pick = offer.Clone();
            m_menu.AddItem(offer.Label, () => AddTrack(pick)).Enabled = offer.Enabled;
        }

        m_menu.OpenBelow(m_addTrack, m_addTrack);
    }

    private ButtonBase? Wire(string id, Action click)
    {
        ButtonBase? found = Find<ButtonBase>(id);
        found?.SetOnClick(click);
        return found;
    }

    private T? Find<T>(string id)
        where T : Node =>
        (m_content != null) ? m_content.FindElement(id) as T : null;
}
