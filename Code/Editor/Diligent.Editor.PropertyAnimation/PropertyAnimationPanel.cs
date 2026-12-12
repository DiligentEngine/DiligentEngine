using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.PropertyAnimation;
using Action = System.Action;
using PropertyValue = Diligent.PropertyAnimation.PropertyValue;
using Diligent.Scenes;

namespace Diligent.Editor.PropertyAnimation;

/// The property animation panel on the GUI from its markup (Data/Editor/PropertyAnimationPanel.xml),
/// over the clip document, source, preview and transport, under the scene page's viewport. Its bar
/// holds the clip (its name and unsaved mark, New, Open, Save, its own Undo and Redo), the entity it
/// animates (Use Selected, or Pick from the scene's entities), its tracks (Add Track offers the
/// entity's properties without one, Key keys the chosen tracks with what the entity shows at the
/// playhead, Remove takes them away), the kit's transport with Loop, and the clip's length. The
/// ruler, the dopesheet and the curve view share one time axis; the curve view shows the chosen
/// tracks' curves, every track's with none chosen.
///
/// While it holds the focus its keys are its own: Undo, Redo and Save are handled on its root, so
/// Ctrl+Z, Ctrl+Y and Ctrl+S act on the clip and never reach the scene, even with nothing left to
/// undo; a key it does not bind goes on to the scene page. The preview stands down while the scene
/// simulates. New, Open and the prompt for an unsaved clip are the page's seams.
[UnconditionalSuppressMessage("Reliability", "CA1001",
    Justification = "The track menu is a GUI node: the tree it opens into owns it, as it owns "
        + "every node the markup made.")]
public sealed class PropertyAnimationPanel
{
    public const string MarkupPath = "Editor/PropertyAnimationPanel.xml";

    /// A key this close to a time is the one at it.
    private const float SameTime = 1e-4f;

    private readonly EditorContext m_context;

    /// Borrowed: the page's, which outlives it.
    private readonly Scene m_scene;

    /// The markup's tree owns it.
    private readonly Node? m_content;

    private readonly ClipDocument m_document;
    private readonly ClipSource m_source;
    private readonly ClipPreview m_preview;
    private readonly ClipTransport m_transport = new ClipTransport();
    private readonly TimeAxis m_axis;

    /// The tracks the curve view shows, as last chosen.
    private readonly List<int> m_shownTracks = [];

    /// The root's command handlers.
    private readonly List<uint> m_commands = [];

    // The markup's (its tree holds them).
    private readonly Dopesheet? m_sheet;
    private readonly CurveView? m_curves;
    private readonly Label? m_clipName;
    private readonly Node? m_dirty;
    private readonly Label? m_entityName;
    private readonly NumberField? m_length;
    private readonly Node? m_empty;
    private readonly Node? m_body;
    private readonly ButtonBase? m_save;
    private readonly ButtonBase? m_undo;
    private readonly ButtonBase? m_redo;
    private readonly ButtonBase? m_play;
    private readonly ButtonBase? m_addTrack;
    private readonly ButtonBase? m_key;
    private readonly ButtonBase? m_remove;
    private readonly ButtonBase? m_restart;
    private readonly ButtonBase? m_stop;

    private Guid m_entity = Guid.Empty;
    private bool m_simulating;

    /// The transport moving the playhead: not a scrub.
    private bool m_moving;

    /// What the curve view shows changed: fit its values.
    private bool m_fitValues = true;

    /// The clip's tracks, as last shown.
    private int m_trackCount;

    /// The clip, as last shown.
    private Guid m_shownClip = Guid.Empty;

    private Menu? m_trackMenu;

    /// Over `scene` (the page's, which outlives it), its markup `content` loaded.
    public PropertyAnimationPanel(EditorContext context, Scene scene, Node? content)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(scene);

        m_context = context;
        m_scene = scene;
        m_content = content;
        m_document = new ClipDocument(context);
        m_source = new ClipSource(m_document);
        m_preview = new ClipPreview(scene);
        m_document.OnChanged = Changed;
        m_source.CurrentValue = track =>
            EntityValue(track.Source, track.Target, track.PropertyPath);

        // One axis under the ruler, the dopesheet and the curve view; a scrub poses the entity.
        m_axis = new TimeAxis
        {
            PixelsPerSecond = 120.0f,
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

        TimeRuler? ruler = Find<TimeRuler>("anim-ruler");
        if (ruler != null)
        {
            ruler.TimeAxis = m_axis;
        }

        m_sheet = Find<Dopesheet>("anim-sheet");
        if (m_sheet != null)
        {
            m_sheet.TimeAxis = m_axis;
            m_sheet.Source = m_source;
        }

        m_curves = Find<CurveView>("anim-curves");
        if (m_curves != null)
        {
            m_curves.TimeAxis = m_axis;
            m_curves.Source = m_source;
        }

        m_clipName = Find<Label>("anim-clip");
        m_dirty = Find<Node>("anim-dirty");
        m_entityName = Find<Label>("anim-entity");
        m_empty = Find<Node>("anim-empty");
        m_body = Find<Node>("anim-body");
        m_length = Find<NumberField>("anim-length");
        m_length?.SetOnValueChanged(value => SetLength((float)value));

        Find<ButtonBase>("anim-new")?.SetOnClick(() => RequestNewClip?.Invoke());
        Find<ButtonBase>("anim-open")?.SetOnClick(() => RequestOpenClip?.Invoke());
        m_save = Wire("anim-save", () => _ = Save());
        m_undo = Wire("anim-undo", Undo);
        m_redo = Wire("anim-redo", Redo);

        // Always on: the page's selection is read when clicked.
        _ = Wire("anim-bind", BindSelected);
        _ = Wire("anim-pick", PickEntity);
        m_addTrack = Wire("anim-add-track", OpenTrackMenu);
        m_key = Wire("anim-key", () => _ = KeyChosen());
        m_remove = Wire("anim-remove", () => _ = RemoveChosen());
        m_restart = Wire("anim-restart", Restart);
        _ = Wire("anim-frame", FrameCurves);
        _ = Wire("anim-close", () => RequestClose?.Invoke());
        m_stop = Wire("anim-stop", Stop);
        m_play = Find<ButtonBase>("anim-play");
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

        Find<ButtonBase>("anim-loop")?.SetOnToggled(SetLooping);

        // The keys it binds, while it holds the focus: the clip's, never the scene's.
        if (m_content != null)
        {
            m_commands.Add(m_content.OnCommand("edit.undo", (ref CommandEvent command) => Undo()));
            m_commands.Add(m_content.OnCommand("edit.redo", (ref CommandEvent command) => Redo()));
            m_commands.Add(m_content.OnCommand("file.save",
                (ref CommandEvent command) => _ = Save()));
        }

        Changed();
    }

    // === The page's seams ===

    /// The scene's selected entity (Use Selected binds it); null: none.
    public Func<Guid>? SelectedEntity { get; set; }

    /// New and Open: the page's dialogs, which end by LoadClip. Null: the buttons do nothing.
    public Action? RequestNewClip { get; set; }

    public Action? RequestOpenClip { get; set; }

    /// Runs `proceed` now, or once the user has saved or discarded the unsaved clip (the page's
    /// prompt); null: at once.
    public Action<Action>? GuardUnsaved { get; set; }

    /// The bar's Close: the page hides the panel (the clip stays open in it). Null: nothing.
    public Action? RequestClose { get; set; }

    /// The bar's Pick: the page's entity picker over the scene, `current` lit; `chosen` answers its
    /// pick. Unset: the button does nothing.
    public Action<Guid, Action<Guid>>? RequestPickEntity { get; set; }

    public Node? Content => m_content;

    public Guid BoundEntity => m_entity;

    // === For tests ===

    public ClipDocument Document => m_document;

    public ClipSource Source => m_source;

    public ClipPreview Preview => m_preview;

    public ClipTransport Transport => m_transport;

    public Dopesheet? Sheet => m_sheet;

    public TimeAxis Axis => m_axis;

    /// Edits the clip asset `clipId` (false: no such clip); the transport stopped, at the start.
    public bool LoadClip(Guid clipId)
    {
        m_preview.Stop();
        if (!m_document.Load(clipId))
        {
            return false;
        }

        m_transport.Stop();
        MovePlayhead(0.0f);
        m_sheet?.SetSelection(default);
        return true;
    }

    /// Asks about an unsaved clip, then opens `clipId` and binds `entity` (empty: keeps the bound
    /// one).
    public void RequestEditClip(Guid clipId, Guid entity)
    {
        void Open()
        {
            if (clipId != m_document.ClipId)
            {
                _ = LoadClip(clipId);
            }

            if (entity != Guid.Empty)
            {
                BindEntity(entity);
            }
        }

        if ((GuardUnsaved != null) && m_document.IsDirty && (clipId != m_document.ClipId))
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
        if (!m_document.HasClip)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        Result saved = m_document.Save();
        if (saved.IsError)
        {
            m_context.Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                $"The clip '{m_document.Name}' did not save; the Console says why."));
            return saved;
        }

        m_context.Notify(NoticeKind.Info, string.Create(CultureInfo.InvariantCulture,
            $"Saved the clip '{m_document.Name}'."));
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

    public void SetLength(float seconds) => m_document.Edit("propanim-length",
        clip => clip.Duration = System.Math.Max(0.0f, seconds));

    public void BindEntity(Guid entity)
    {
        if (entity == m_entity)
        {
            return;
        }

        // The one posed goes back first.
        m_preview.Stop();
        m_entity = entity;
        Pose();
        ShowBar();
    }

    public void BindSelected()
    {
        if (SelectedEntity != null)
        {
            BindEntity(SelectedEntity());
        }
    }

    /// Binds the entity picked in the page's entity picker (the bar's Pick).
    public void PickEntity() => RequestPickEntity?.Invoke(m_entity, picked =>
    {
        // The picker's None keeps the binding.
        if (picked != Guid.Empty)
        {
            BindEntity(picked);
        }
    });

    /// What Add Track offers: the bound entity's properties without a track yet; appended.
    [RequiresUnreferencedCode("Walks a component type's fields by reflection.")]
    public void OfferedTracks(List<AnimatablePropertyInfo> outOffered)
    {
        ArgumentNullException.ThrowIfNull(outOffered);

        List<AnimatablePropertyInfo> seeds = [];
        m_preview.TrackSeeds(m_entity, seeds);

        // The scene's own (its settings), once an entity plays the clip.
        if (m_entity != Guid.Empty)
        {
            m_preview.SceneSeeds(seeds);
        }

        foreach (AnimatablePropertyInfo seed in seeds)
        {
            if (!HasTrack(m_document.Clip, seed))
            {
                outOffered.Add(seed);
            }
        }
    }

    /// A track for `seed`, keyed at the playhead with what the entity shows (when it can be read).
    public void AddTrack(AnimatablePropertyInfo seed)
    {
        ArgumentNullException.ThrowIfNull(seed);

        if (!m_document.HasClip || HasTrack(m_document.Clip, seed))
        {
            return;
        }

        PropertyValue value = EntityValue(seed.Source, seed.Target, seed.PropertyPath);
        float time = m_transport.Time;

        // The tracks change: what the preview keeps is taken again.
        m_preview.Stop();
        m_document.Edit("propanim-add-track", clip =>
        {
            PropertyTrack track = new PropertyTrack
            {
                Source = seed.Source,
                Target = seed.Target,
                PropertyPath = seed.PropertyPath,
                Kind = seed.Kind,
            };

            if (value.HasValue)
            {
                // It starts holding what the entity shows.
                KeyValue(track, time, value);
            }

            clip.Tracks.Add(track);
        });
    }

    /// The tracks of the keys chosen in the dopesheet, into `outTracks`.
    public void ChosenTracks(List<int> outTracks)
    {
        ArgumentNullException.ThrowIfNull(outTracks);

        outTracks.Clear();
        if (m_sheet == null)
        {
            return;
        }

        ReadOnlySpan<ClipSource.Channel> channels = m_source.Channels;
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

    /// Keys the chosen tracks (every one, with none chosen) at the playhead with what the entity
    /// shows, one step; how many it keyed.
    public int KeyChosen()
    {
        if (!m_document.HasClip || (m_entity == Guid.Empty))
        {
            return 0;
        }

        List<int> tracks = [];
        ChosenTracks(tracks);
        if (tracks.Count == 0)
        {
            for (int t = 0; t < m_document.Clip.Tracks.Count; t++)
            {
                tracks.Add(t);
            }
        }

        // What the entity shows, read before the edit (the preview poses it after).
        List<PropertyValue> values = [];
        int keyed = 0;
        foreach (int t in tracks)
        {
            PropertyTrack track = m_document.Clip.Tracks[t];
            PropertyValue value = EntityValue(track.Source, track.Target, track.PropertyPath);
            values.Add(value);
            keyed += value.HasValue ? 1 : 0;
        }

        if (keyed == 0)
        {
            return 0;
        }

        float time = m_transport.Time;
        m_document.Edit("propanim-key", clip =>
        {
            for (int i = 0; i < tracks.Count; i++)
            {
                if (values[i].HasValue)
                {
                    KeyValue(clip.Tracks[tracks[i]], time, values[i]);
                }
            }
        });

        return keyed;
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

        // What it wrote goes back before its tracks go.
        m_preview.Stop();
        m_sheet?.SetSelection(default);

        // Last first, so each index still names its track.
        tracks.Sort((a, b) => b.CompareTo(a));
        m_document.Edit("propanim-remove-tracks", clip =>
        {
            foreach (int t in tracks)
            {
                clip.Tracks.RemoveAt(t);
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

    /// The curves shown framed, in time and value (the bar's Frame).
    public void FrameCurves() => m_curves?.FrameAll();

    /// Once a frame from the page: the transport, the preview (stood down while `simulating`), the
    /// bar's state.
    public void Update(float dt, bool simulating)
    {
        if (simulating != m_simulating)
        {
            m_simulating = simulating;
            if (simulating)
            {
                // The scene's own animators run; the preview stands down.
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

        // The dopesheet tells no one of its choice: the curve view follows it here.
        ShowCurves();
        if (m_fitValues)
        {
            m_fitValues = false;
            FitValues();
        }
    }

    /// The preview put back (the page saving the scene, starting a simulation); Repose poses it
    /// again where the playhead stands.
    public void StopPreview() => m_preview.Stop();

    public void Repose() => Pose();

    /// The panel let go: the preview put back and the views and handlers let go of it.
    public void Close()
    {
        m_preview.Stop();
        if (m_sheet != null)
        {
            m_sheet.Source = null;
        }

        if (m_curves != null)
        {
            m_curves.Source = null;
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

    private static bool HasTrack(PropertyAnimationClip clip, AnimatablePropertyInfo seed)
    {
        foreach (PropertyTrack track in clip.Tracks)
        {
            if ((track.Source == seed.Source) && (track.Target == seed.Target)
                && (track.PropertyPath == seed.PropertyPath))
            {
                return true;
            }
        }

        return false;
    }

    // The value's parts as a track's channels take them (a Float3's three, a Color's four); a key
    // already at `time` takes the value.
    private static void KeyValue(PropertyTrack track, float time, PropertyValue value)
    {
        if (!value.HasValue)
        {
            return;
        }

        switch (track.Kind)
        {
            case TrackValueKind.Float:
                if (value.Kind == TrackValueKind.Float)
                {
                    SetChannel(track, 0, time, value.Scalar);
                }

                break;

            case TrackValueKind.Float3:
                if (value.Kind == TrackValueKind.Float3)
                {
                    SetChannel(track, 0, time, value.Vector.X);
                    SetChannel(track, 1, time, value.Vector.Y);
                    SetChannel(track, 2, time, value.Vector.Z);
                }

                break;

            case TrackValueKind.Color:
                if (value.Kind == TrackValueKind.Color)
                {
                    SetChannel(track, 0, time, value.Color.R);
                    SetChannel(track, 1, time, value.Color.G);
                    SetChannel(track, 2, time, value.Color.B);
                    SetChannel(track, 3, time, value.Color.A);
                }

                break;

            default:
                if (value.Kind == TrackValueKind.Quat)
                {
                    Span<QuatKey> existing = CollectionsMarshal.AsSpan(track.QuatKeys);
                    for (int i = 0; i < existing.Length; i++)
                    {
                        if (System.Math.Abs(existing[i].Time - time) < SameTime)
                        {
                            existing[i].Value = value.Rotation;
                            return;
                        }
                    }

                    int at = 0;
                    while ((at < track.QuatKeys.Count) && (track.QuatKeys[at].Time < time))
                    {
                        at++;
                    }

                    track.QuatKeys.Insert(at, new QuatKey(time, value.Rotation));
                }

                break;
        }
    }

    private static void SetChannel(PropertyTrack track, int channel, float time, float v)
    {
        Curve curve = track.Channels[channel];
        Span<CurveKey> keys = CollectionsMarshal.AsSpan(curve.Keys);
        for (int i = 0; i < keys.Length; i++)
        {
            if (System.Math.Abs(keys[i].Time - time) < SameTime)
            {
                keys[i].Value = v;
                curve.ApplyTangentModes();
                return;
            }
        }

        CurveKey key = new CurveKey(time, v, CurveKeyInterpolation.Cubic)
        {
            TangentMode = CurveTangentMode.Auto,
        };

        curve.AddKey(key);
        curve.ApplyTangentModes();
    }

    // === Showing it ===

    private void Changed()
    {
        m_source.Refresh();
        m_axis.Duration = m_document.Length;

        // Another clip, or tracks come or gone: the curves shown are others (a key's edit is not).
        if ((m_document.ClipId != m_shownClip)
            || (m_document.Clip.Tracks.Count != m_trackCount))
        {
            m_shownClip = m_document.ClipId;
            m_trackCount = m_document.Clip.Tracks.Count;
            m_fitValues = true;
        }

        // The length it plays over (a new clip's second, its last key's time when later).
        float length = m_document.Length;
        if ((m_length != null) && ((float)m_length.Value != length))
        {
            m_length.Value = length;
        }

        // An edit, an undo: the entity shows the clip as it is now.
        Pose();
        ShowBar();
    }

    private void Pose()
    {
        if (m_simulating || !m_document.HasClip || (m_entity == Guid.Empty)
            || (m_document.Clip.Tracks.Count == 0))
        {
            m_preview.Stop();
            return;
        }

        m_preview.Pose(m_entity, m_document.Clip, m_transport.Time);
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
        if (tracks.Count == 0)
        {
            // None chosen: every track's.
            for (int t = 0; t < m_document.Clip.Tracks.Count; t++)
            {
                tracks.Add(t);
            }
        }

        bool same = tracks.Count == m_shownTracks.Count;
        for (int i = 0; same && (i < tracks.Count); i++)
        {
            same = tracks[i] == m_shownTracks[i];
        }

        if (same && (tracks.Count == m_source.ShownTracks.Length))
        {
            return;
        }

        m_shownTracks.Clear();
        m_shownTracks.AddRange(tracks);
        m_source.ShowTracks(CollectionsMarshal.AsSpan(tracks));

        // Other curves: their values fill the view.
        m_fitValues = true;
    }

    // The curve view's values fitted to the curves it shows (never its time: the dopesheet shares
    // that axis, and a choice made there must not rezoom it under the mouse).
    private void FitValues()
    {
        if (m_curves == null)
        {
            return;
        }

        float low = 0.0f;
        float high = 0.0f;
        bool any = false;
        for (int c = 0; c < m_source.CurveCount; c++)
        {
            foreach (CurveKey key in m_source.GetKeys(c))
            {
                low = any ? System.Math.Min(low, key.Value) : key.Value;
                high = any ? System.Math.Max(high, key.Value) : key.Value;
                any = true;
            }
        }

        if (!any)
        {
            low = 0.0f;
            high = 1.0f;
        }

        if ((high - low) < 1e-3f)
        {
            // One value: a span about it.
            low -= 1.0f;
            high += 1.0f;
        }

        float margin = (high - low) * 0.1f;
        m_curves.SetValueRange(low - margin, high + margin);
    }

    private void ShowBar()
    {
        bool clip = m_document.HasClip;
        if (m_clipName != null)
        {
            m_clipName.Text = clip ? m_document.Name : "No clip";
        }

        if (m_dirty != null)
        {
            m_dirty.Displayed = m_document.IsDirty;
        }

        if (m_empty != null)
        {
            m_empty.Displayed = !clip;
        }

        if (m_body != null)
        {
            m_body.Displayed = clip;
        }

        if (m_entityName != null)
        {
            EntityHandle handle = (m_entity == Guid.Empty)
                ? EntityHandle.Invalid
                : m_scene.FindEntity(m_entity);
            m_entityName.Text = handle.IsAssigned
                ? m_scene.GetEntityName(handle)
                : "No entity";
        }

        bool editable = clip && !m_simulating;
        Enable(m_save, m_document.IsDirty);
        Enable(m_undo, m_document.Commands.CanUndo);
        Enable(m_redo, m_document.Commands.CanRedo);
        Enable(m_addTrack, editable && (m_entity != Guid.Empty));
        Enable(m_key, editable && (m_entity != Guid.Empty)
            && (m_document.Clip.Tracks.Count != 0));
        Enable(m_remove, editable);
        Enable(m_play, editable);
        Enable(m_restart, editable);
        Enable(m_stop, editable);
        if (m_play != null)
        {
            m_play.Checked = m_transport.IsPlaying;
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The offered seeds walk a component type's fields by reflection; the "
            + "editor is not trimmed.")]
    private void OpenTrackMenu()
    {
        if (m_addTrack == null)
        {
            return;
        }

        // Made fresh each time: what it offers follows the entity and the tracks.
        m_trackMenu = new Menu();
        m_trackMenu.SetAutoWidth(true);

        List<AnimatablePropertyInfo> offered = [];
        OfferedTracks(offered);
        foreach (AnimatablePropertyInfo seed in offered)
        {
            AnimatablePropertyInfo pick = seed.Clone();
            PropertyTargetSource? source = PropertyTargetSources.Find(seed.Source);
            string label = ((source != null) && !source.NeedsEntity)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Scene: {seed.Target}.{seed.PropertyPath}")
                : string.Create(CultureInfo.InvariantCulture,
                    $"{seed.Target}.{seed.PropertyPath}");
            _ = m_trackMenu.AddItem(label, () => AddTrack(pick));
        }

        if (offered.Count == 0)
        {
            m_trackMenu.AddItem((m_entity == Guid.Empty)
                ? "Bind an entity first"
                : "Every property has a track", () => { }).Enabled = false;
        }

        m_trackMenu.OpenBelow(m_addTrack, m_addTrack);
    }

    private PropertyValue EntityValue(string source, string target, string propertyPath) =>
        m_preview.Read(m_entity, source, target, propertyPath);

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
