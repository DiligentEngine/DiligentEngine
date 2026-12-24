using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Animation;
using Diligent.Animation.Pipeline;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Resource;
using Diligent.Runtime.Client;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Animation;

/// An animation clip on the GUI from its markup (Data/Editor/AnimationClipPage.xml). The preview
/// plays the cooked clip on a skeleton (the bones, and a skinned mesh over them when one is
/// picked), both chosen on the preview's bar and kept per clip with the project; the skeleton the
/// importer named is the one it starts on. Travel, the preview's own choice (it had been among the
/// clip's rows), walks it by the clip's root motion; off, it plays in place, as it is cooked, the
/// path drawn on the ground either way. The kit's transport plays it; under the preview, the ruler
/// on the clip's time scrubs it, and the clip's events are its markers: one chosen opens its rows,
/// one dragged moves its time, one step.
///
/// The clip's tracks and keys come from its import and nothing here edits them, so the rows are the
/// page's own, not its reflection's: under Clip whether it loops; under Root motion the bone it is
/// read from and what it extracts (travel, height, turning); under Events a list, each a time and a
/// name (a new one at the playhead), named by its name and summed up by its time while closed. Its
/// facts (its name, duration, tracks and keys) are read-only rows. Each edit is one undo step (the
/// whole asset before and after). Clips come from import: there is no creator.
public sealed class AnimationClipEditorPage : AssetObjectPage, IPlaybackPage
{
    public const string MarkupPath = "Editor/AnimationClipPage.xml";

    private const string Events = "events";
    private const string NewEventName = "Event";

    private readonly TimeAxis m_axis = new TimeAxis();
    private readonly List<BoneTransform> m_pose = [];

    /// After the ruler lets go of it (OnClose).
    private readonly EventMarkers m_markers;

    /// The rows; the base's sections let go of them first (ClearSections).
    private PropertyBag? m_clipRows;
    private PropertyBag? m_rootRows;
    private PropertyBag? m_eventRows;
    private readonly PreviewPane? m_pane;
    private readonly AnimationPreviewRig? m_rig;

    /// The cooked product, retained.
    private Proxy<AnimationClip> m_clip;

    // The markup's (its tree holds them).
    private readonly TimeRuler? m_ruler;
    private readonly GUI.Label? m_state;
    private readonly ButtonBase? m_travelButton;

    private float m_time;
    private bool m_playing = true;
    private bool m_travel;

    /// The clock moving the playhead: not a scrub.
    private bool m_moving;

    /// The ruler's width and the clip's length, as last fitted.
    private float m_rulerWidth;
    private float m_fittedLength;

    /// The event a marker drag moves, and its time when the drag began.
    private int m_markerMoving = -1;
    private float m_markerFrom;

    /// It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage, which reflects; see open question 6.")]
    public AnimationClipEditorPage(EditorContext context, AssetPageServices services,
        Instance instance)
        : base(context, services, instance, typeof(AnimationClipAsset), MarkupPath)
    {
        // Its tracks and keys are its import's: the rows are the page's own.
        HideAssetRows();
        m_markers = new EventMarkers(this);
        BuildRows();

        m_axis.FrameRate = 30.0f;
        m_axis.Duration = Length;
        m_axis.SetOnPlayheadChanged(time =>
        {
            if (m_moving)
            {
                return;
            }

            // A scrub: the preview holds where it is put.
            m_time = time;
            m_playing = false;
        });

        if (Content != null)
        {
            m_pane = new PreviewPane(Content, Services, "animclip.preview")
            {
                OnFrame = FramePreview,
            };

            m_rig = new AnimationPreviewRig(Context, Services, m_pane);
            m_rig.SetOnPicked(SavePreviewPref);
            m_rig.SetOnFirstShown(FramePreview);
            BindAction(Find<ButtonBase>("clip-restart"), "playback.restart");
            BindAction(Find<ButtonBase>("clip-play"), "playback.play");
            BindAction(Find<ButtonBase>("clip-stop"), "playback.stop");
            m_state = Find<GUI.Label>("clip-state");
            m_travelButton = Find<ButtonBase>("clip-travel");
            m_travelButton?.SetOnClick(() => SetTravel(!m_travel));
            m_ruler = Find<TimeRuler>("clip-ruler");
            if (m_ruler != null)
            {
                m_ruler.TimeAxis = m_axis;
                m_ruler.MarkerSource = m_markers;
                m_ruler.SetOnMarkerChosen(ChooseEvent);
            }
        }

        if (Context.Resources != null)
        {
            m_clip = Context.Resources.Bind<AnimationClip>(InstanceId);
            m_clip.Retain();
        }

        LoadPreviewPref();
        ShowRows();
        ShowFacts();
    }

    public AnimationClipAsset? Clip => ObjectAs<AnimationClipAsset>();

    /// The clip's length as the ruler and the clock take it: the cooked clip's, else the source's.
    public float Length
    {
        get
        {
            AnimationClip? cooked = m_clip.Get;
            if ((cooked != null) && (cooked.Duration > 0.0f))
            {
                return cooked.Duration;
            }

            AnimationClipAsset? clip = Clip;
            return ((clip != null) && (clip.Source.Duration > 0.0f)) ? clip.Source.Duration : 1.0f;
        }
    }

    // === For tests ===

    public PropertyBag? ClipRows => m_clipRows;

    public PropertyBag? RootRows => m_rootRows;

    public PropertyBag? EventRows => m_eventRows;

    public AnimationPreviewRig? Rig => m_rig;

    public TimeRuler? Ruler => m_ruler;

    public ITimeMarkerSource Markers => m_markers;

    /// Where the preview is in the clip (seconds); a scrub of the ruler moves it.
    public float Time => m_time;

    public bool Travels => m_travel;

    // === The events as the ruler's markers (EventMarkers asks these) ===

    public int MarkerCount => Clip?.Source.EventTime.Count ?? 0;

    // === IPlaybackPage: the preview's clock, never the clip's ===

    public bool CanPlay => m_clip.Get != null;

    public bool IsPlaying => m_playing;

    public void SetTime(float seconds)
    {
        m_time = System.Math.Clamp(seconds, 0.0f, Length);
        m_moving = true;
        m_axis.Playhead = m_time;
        m_moving = false;
    }

    /// The preview walking by the clip's root motion (the bar's Travel).
    public void SetTravel(bool travel)
    {
        m_travel = travel;
        if (m_travelButton != null)
        {
            m_travelButton.Checked = travel;
        }
    }

    /// The event `index` chosen: its rows opened in the grid, its marker the ruler's chosen one.
    public void ChooseEvent(int index)
    {
        AnimationClipAsset? clip = Clip;
        if ((clip == null) || (index < 0) || (index >= clip.Source.EventTime.Count))
        {
            return;
        }

        if ((m_ruler != null) && (m_ruler.ChosenMarker != index))
        {
            // Tells this again, which opens it below.
            m_ruler.ChooseMarker(index);
        }

        PropertyGrid? grid = Grid;
        if (grid == null)
        {
            return;
        }

        grid.SetOpen(PropertySections.PathIn("events", Events), true);

        string path = PropertySections.PathIn("events",
            string.Create(CultureInfo.InvariantCulture, $"{Events}.{index}"));
        grid.SetOpen(path, true);

        int found = grid.FindRow(path);
        if (found >= 0)
        {
            grid.ScrollToItem(found, ScrollAlign.Start);
        }
    }

    public void GetMarker(int marker, TimeMarker outMarker)
    {
        ArgumentNullException.ThrowIfNull(outMarker);

        outMarker.Time = 0.0f;
        outMarker.Label = string.Empty;

        AnimationClipAsset? clip = Clip;
        if ((clip == null) || (marker < 0) || (marker >= clip.Source.EventTime.Count))
        {
            return;
        }

        string name = (marker < clip.Source.EventName.Count)
            ? clip.Source.EventName[marker]
            : string.Empty;
        outMarker.Time = clip.Source.EventTime[marker];
        outMarker.Label = (name.Length != 0)
            ? name
            : string.Create(CultureInfo.InvariantCulture, $"Event {marker + 1}");
    }

    public void BeginMarkerMove(int marker)
    {
        AnimationClipAsset? clip = Clip;
        if ((clip == null) || (marker < 0) || (marker >= clip.Source.EventTime.Count))
        {
            return;
        }

        m_markerMoving = marker;
        m_markerFrom = clip.Source.EventTime[marker];
    }

    public void PreviewMarkerMove(int marker, float time)
    {
        AnimationClipAsset? clip = Clip;
        if ((clip == null) || (marker != m_markerMoving)
            || (marker >= clip.Source.EventTime.Count))
        {
            return;
        }

        // Live in the asset (the row follows), the step taken once the drag ends.
        clip.Source.EventTime[marker] = System.Math.Clamp(time, 0.0f, Length);
        m_eventRows?.SetValue(
            string.Create(CultureInfo.InvariantCulture, $"{Events}.{marker}.time"), 0,
            new Variant((double)clip.Source.EventTime[marker]));
    }

    public void CommitMarkerMove()
    {
        AnimationClipAsset? clip = Clip;
        int moving = m_markerMoving;
        m_markerMoving = -1;
        if ((clip == null) || (moving < 0) || (moving >= clip.Source.EventTime.Count))
        {
            return;
        }

        float time = clip.Source.EventTime[moving];

        // The step's before is where the drag began.
        clip.Source.EventTime[moving] = m_markerFrom;
        if (time == m_markerFrom)
        {
            return;
        }

        EditWhole("edit_animclip", edited =>
        {
            AnimationClipSource source = ((AnimationClipAsset)edited).Source;
            Square(source);
            source.EventTime[moving] = time;
        });
    }

    public void CancelMarkerMove()
    {
        AnimationClipAsset? clip = Clip;
        int moving = m_markerMoving;
        m_markerMoving = -1;
        if ((clip == null) || (moving < 0) || (moving >= clip.Source.EventTime.Count))
        {
            return;
        }

        clip.Source.EventTime[moving] = m_markerFrom;
        ShowRows();
    }

    public void Play()
    {
        // Resumes; one that ran to its end starts over.
        if (m_time >= Length)
        {
            SetTime(0.0f);
        }

        m_playing = true;
    }

    public void Pause() => m_playing = false;

    public void StopPlayback()
    {
        m_playing = false;
        SetTime(0.0f);
    }

    public void Restart()
    {
        SetTime(0.0f);
        m_playing = true;
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);
        FollowAxis();
        if (m_playing && CanPlay)
        {
            AnimationClip clip = m_clip.Get!;
            float length = Length;
            float time = m_time + dt;
            if (time > length)
            {
                if (clip.IsLooping)
                {
                    time %= length;
                }
                else
                {
                    time = length;
                    m_playing = false;
                }
            }

            SetTime(time);
        }

        ShowTransport();
        Pose();
        m_pane?.Update(dt);
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>
        m_pane?.Render(ref frame);

    public override void OnClose()
    {
        if (m_ruler != null)
        {
            m_ruler.MarkerSource = null;
            m_ruler.SetOnMarkerChosen(null);
        }

        // The rig before the pane whose preview it draws in.
        m_rig?.Close();
        m_pane?.Close();
        m_clip.Forget();
        m_clip = default;

        // The grid's sections let go of the rows before the page does (the base's outlive these).
        ClearSections();
        m_clipRows = null;
        m_rootRows = null;
        m_eventRows = null;
        base.OnClose();
    }

    protected override void OnObjectChanged()
    {
        ShowRows();
        ShowFacts();
        m_markers.Changed();
    }

    // === Helpers ===

    // The event a row's path names ("events.2.time": 2), or -1.
    private static int EventOf(string path)
    {
        string element = path;
        if (!Toolkit.ParentPropertyPath(element).SequenceEqual(Events))
        {
            element = new string(Toolkit.ParentPropertyPath(path));
        }

        if (!Toolkit.ParentPropertyPath(element).SequenceEqual(Events))
        {
            return -1;
        }

        return int.TryParse(element[(Events.Length + 1)..], CultureInfo.InvariantCulture,
            out int index) && (index >= 0)
            ? index
            : -1;
    }

    private static string LastSegment(string path)
    {
        int dot = path.LastIndexOf('.');
        return (dot >= 0) ? path[(dot + 1)..] : path;
    }

    // The events' two lists as long as each other, whatever an older clip kept.
    private static void Square(AnimationClipSource source)
    {
        while (source.EventName.Count < source.EventTime.Count)
        {
            source.EventName.Add(string.Empty);
        }

        while (source.EventTime.Count < source.EventName.Count)
        {
            source.EventTime.Add(0.0f);
        }
    }

    // Two decimals always, so a time running past ("0.90 s", "0.95 s") keeps its width.
    private static string Seconds(float seconds)
    {
        long cents = (long)((System.Math.Max(seconds, 0.0f) * 100.0f) + 0.5f);
        return string.Create(CultureInfo.InvariantCulture,
            $"{cents / 100}.{(cents % 100) / 10}{cents % 10} s");
    }

    // === The rows ===

    private void BuildRows()
    {
        m_clipRows = new PropertyBag();
        m_rootRows = new PropertyBag();
        m_eventRows = new PropertyBag();

        PropertyInfo looping = m_clipRows.Add("looping", PropertyKind.Bool, new Variant(false));
        looping.DisplayName = "Looping";
        looping.Description = "Whether it plays again from its start when it ends (an animator may "
            + "say otherwise)";

        PropertyInfo bone = m_rootRows.Add("bone", PropertyKind.String, new Variant(string.Empty));
        bone.DisplayName = "Root bone";
        bone.Description = "The bone its travel is read from, by name (empty: the skeleton's first "
            + "root)";

        void Axis(string path, string shown, string about)
        {
            PropertyInfo info = m_rootRows!.Add(path, PropertyKind.Bool, new Variant(false));
            info.DisplayName = shown;
            info.Description = about;
        }

        Axis("horizontal", "Travel",
            "Its travel along the ground taken out of the pose, for the character to move by");
        Axis("vertical", "Height",
            "Its rise and fall taken out too (a jump that should lift the character)");
        Axis("yaw", "Turning",
            "Its turning about the vertical taken out, for the character to turn by");

        // The events as every page's lists: each a group of its time and its name, a new one at the
        // playhead. Their order means nothing (a time places each), so the list does not move them.
        PropertyInfo list = m_eventRows.AddList(Events, PropertyKind.Group, new Variant());
        list.DisplayName = "Events";
        list.Description = "What the clip tells its listeners as it plays past each (a footstep, a "
            + "hit); each a marker on the ruler";
        list.ListOps = Toolkit.PropertyListAdd | Toolkit.PropertyListRemove;

        PropertyInfo? time = m_eventRows.AddElementField(Events, "time", PropertyKind.Float,
            new Variant(0.0));
        if (time != null)
        {
            time.DisplayName = "Time";
            time.Description = "When it fires, in seconds from the clip's start (kept within the "
                + "clip)";
            time.Step = 0.01;
        }

        PropertyInfo? name = m_eventRows.AddElementField(Events, "name", PropertyKind.String,
            new Variant(NewEventName));
        if (name != null)
        {
            name.DisplayName = "Name";
            name.Description = "What its listeners are told";
        }

        foreach (PropertyBag rows in (PropertyBag[])[m_clipRows, m_rootRows, m_eventRows])
        {
            rows.SetOnCommit(commit =>
            {
                if (commit.After.Count > 0)
                {
                    Committed(rows, commit.Path, commit.After[0]);
                }
            });

            // Add told the grid before the rows' names were set.
            rows.PropertiesChanged();
        }

        m_eventRows.SetOnListEdited((path, edit) => EditEvents(edit));

        // Each event by its name, closed showing when it fires.
        m_eventRows.SetOnDescribe((path, info) =>
        {
            if (!Toolkit.ParentPropertyPath(path).SequenceEqual(Events))
            {
                return;
            }

            int index = EventOf(path);
            AnimationClipAsset? clip = Clip;
            if ((clip == null) || (index < 0) || (index >= clip.Source.EventTime.Count))
            {
                return;
            }

            string named = (index < clip.Source.EventName.Count)
                ? clip.Source.EventName[index]
                : string.Empty;
            info.DisplayName = (named.Length != 0)
                ? named
                : string.Create(CultureInfo.InvariantCulture, $"Event {index + 1}");
            info.Summary = "at " + Seconds(clip.Source.EventTime[index]);
        });

        AddSection("clip", "Clip", m_clipRows);
        AddSection("root", "Root motion", m_rootRows);
        AddSection("events", "Events", m_eventRows);
    }

    private void ShowRows()
    {
        AnimationClipAsset? clip = Clip;
        if ((clip == null) || (m_clipRows == null) || (m_rootRows == null)
            || (m_eventRows == null))
        {
            return;
        }

        AnimationClipSource source = clip.Source;
        m_clipRows.SetValue("looping", 0, new Variant(source.IsLooping));
        m_rootRows.SetValue("bone", 0, new Variant(source.RootBone));
        m_rootRows.SetValue("horizontal", 0, new Variant(source.RootHorizontal));
        m_rootRows.SetValue("vertical", 0, new Variant(source.RootVertical));
        m_rootRows.SetValue("yaw", 0, new Variant(source.RootYaw));

        // An edit squares them.
        int count = System.Math.Max(source.EventTime.Count, source.EventName.Count);
        m_eventRows.ResizeList(Events, 0, count);
        for (int i = 0; i < count; i++)
        {
            float at = (i < source.EventTime.Count) ? source.EventTime[i] : 0.0f;
            string named = (i < source.EventName.Count) ? source.EventName[i] : string.Empty;
            m_eventRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"{Events}.{i}.time"), 0,
                new Variant((double)at));
            m_eventRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"{Events}.{i}.name"), 0,
                new Variant(named));
        }

        // The names and summaries described again.
        m_eventRows.PropertiesChanged();
    }

    private void ShowFacts()
    {
        AnimationClipAsset? clip = Clip;
        if (clip == null)
        {
            return;
        }

        AnimationClipSource source = clip.Source;
        SetFact("Name", (source.Name.Length != 0) ? source.Name : "Unnamed");
        SetFact("Duration", Seconds(source.Duration));
        SetFact("Tracks", source.TrackBone.Count.ToString(CultureInfo.InvariantCulture));
        SetFact("Keys", source.KeyTime.Count.ToString(CultureInfo.InvariantCulture));
    }

    private void Committed(PropertyBag rows, string path, Variant value)
    {
        if (Clip == null)
        {
            return;
        }

        if (ReferenceEquals(rows, m_clipRows))
        {
            bool looping = value.AsBool;
            EditWhole("edit_animclip",
                edited => ((AnimationClipAsset)edited).Source.IsLooping = looping);
            return;
        }

        if (ReferenceEquals(rows, m_rootRows))
        {
            if (path == "bone")
            {
                string bone = value.AsString.Trim();
                EditWhole("edit_animclip",
                    edited => ((AnimationClipAsset)edited).Source.RootBone = bone);
                return;
            }

            bool on = value.AsBool;
            EditWhole("edit_animclip", edited =>
            {
                AnimationClipSource source = ((AnimationClipAsset)edited).Source;
                if (path == "horizontal")
                {
                    source.RootHorizontal = on;
                }
                else if (path == "vertical")
                {
                    source.RootVertical = on;
                }
                else
                {
                    source.RootYaw = on;
                }
            });

            return;
        }

        int index = EventOf(path);
        if ((index < 0) || (index >= Clip.Source.EventTime.Count))
        {
            return;
        }

        string field = LastSegment(path);
        if (field == "time")
        {
            float at = (float)System.Math.Clamp(value.AsFloat, 0.0, (double)Length);
            EditWhole("edit_animclip", edited =>
            {
                AnimationClipSource source = ((AnimationClipAsset)edited).Source;
                Square(source);
                source.EventTime[index] = at;
            });
        }
        else if (field == "name")
        {
            string named = value.AsString;
            EditWhole("edit_animclip", edited =>
            {
                AnimationClipSource source = ((AnimationClipAsset)edited).Source;
                Square(source);
                source.EventName[index] = named;
            });
        }
    }

    private void EditEvents(ListEdit edit)
    {
        AnimationClipAsset? clip = Clip;
        if (clip == null)
        {
            return;
        }

        if (edit.Kind == ListEdit.ListOp.Insert)
        {
            // At the playhead, at the end of the list: its place in the list means nothing.
            float at = System.Math.Clamp(m_time, 0.0f, Length);
            EditWhole("edit_animclip", edited =>
            {
                AnimationClipSource source = ((AnimationClipAsset)edited).Source;
                Square(source);
                source.EventTime.Add(at);
                source.EventName.Add(NewEventName);
            });
        }
        else if ((edit.Kind == ListEdit.ListOp.Remove) && (edit.Index >= 0)
            && (edit.Index < clip.Source.EventTime.Count))
        {
            int index = edit.Index;
            EditWhole("edit_animclip", edited =>
            {
                AnimationClipSource source = ((AnimationClipAsset)edited).Source;
                Square(source);
                source.EventTime.RemoveAt(index);
                source.EventName.RemoveAt(index);
            });
        }

        // The list as the clip holds it (a move, which the list does not offer, goes back).
        ShowRows();
    }

    // === The preview ===

    private void LoadPreviewPref()
    {
        if (m_rig == null)
        {
            return;
        }

        Guid skeleton = Guid.Empty;
        Guid mesh = Guid.Empty;
        if (ClipPreviewPrefs.Load(Context.ProjectEditorSettings, InstanceId, ref skeleton,
            ref mesh))
        {
            m_rig.SetSkeleton(skeleton);
            m_rig.SetMesh(mesh);
            return;
        }

        // Never shown before: on the skeleton its import names, the one its bones address.
        AnimationClipAsset? clip = Clip;
        if (clip != null)
        {
            m_rig.SetSkeleton(clip.Skeleton);
        }

        m_rig.SetMesh(Guid.Empty);
    }

    private void SavePreviewPref()
    {
        if ((m_rig != null) && ClipPreviewPrefs.Save(Context.ProjectEditorSettings, InstanceId,
            m_rig.SkeletonId, m_rig.MeshId))
        {
            Context.RequestProjectEditorSettingsSave();
        }
    }

    private void FramePreview()
    {
        if (m_pane?.Viewport == null)
        {
            return;
        }

        if ((m_rig != null) && m_rig.Frame())
        {
            return;
        }

        // Nothing shown yet: a character's height in view, from a little above its middle.
        Camera.EditorCamera camera = m_pane.Viewport.Camera;
        camera.Position = new Float3(0.0f, 1.4f, 3.2f);
        camera.LookAt(new Float3(0.0f, 0.9f, 0.0f));
    }

    private void Pose()
    {
        if (m_rig == null)
        {
            return;
        }

        AnimationClip? clip = m_clip.Get;
        Skeleton? skeleton = m_rig.CookedSkeleton;
        if (m_pane != null)
        {
            if (skeleton == null)
            {
                m_pane.ShowEmpty("No skeleton to play it on",
                    "Pick the skeleton its bones belong to on the preview's bar.");
            }
            else
            {
                m_pane.Show();
            }
        }

        if ((clip == null) || (skeleton == null) || (skeleton.BoneCount <= 0))
        {
            m_rig.Show([], Float4x4.Identity());
            return;
        }

        while (m_pose.Count > skeleton.BoneCount)
        {
            m_pose.RemoveAt(m_pose.Count - 1);
        }

        while (m_pose.Count < skeleton.BoneCount)
        {
            m_pose.Add(new BoneTransform());
        }

        Span<BoneTransform> pose = CollectionsMarshal.AsSpan(m_pose);
        AnimationSampler.SampleClip(clip, skeleton, m_time, pose);

        // Under the armature's rest transform, as the model places it (a Z-up file's turn, its
        // units); cooked, the pose plays in place, travelling, it goes where its root motion takes
        // it.
        Float4x4 rest = (Clip != null) ? Clip.ModelRest.ToMatrix() : Float4x4.Identity();
        Float4x4 placement = m_travel
            ? (rest * AnimationPreview.RootMotionPlacement(clip, m_time))
            : rest;
        m_rig.Show(pose, placement);

        if ((m_pane?.Viewport != null) && m_pane.Viewport.IsValid)
        {
            AnimationPreview.DrawRootMotionPath(m_pane.Viewport.SceneDebugDraw, clip, m_time);
        }
    }

    private void FollowAxis()
    {
        // The ruler shows the whole clip, fitted again when its width or the clip's length changes.
        float length = Length;
        if (m_axis.Duration != length)
        {
            m_axis.Duration = length;
        }

        float width = (m_ruler != null) ? m_ruler.ContentBounds.Width : 0.0f;
        if ((width > 0.0f) && ((width != m_rulerWidth) || (length != m_fittedLength)))
        {
            m_rulerWidth = width;
            m_fittedLength = length;
            m_axis.Frame(0.0f, length, width);
        }
    }

    private void ShowTransport()
    {
        if (m_state == null)
        {
            return;
        }

        // Its width fixed by the sheet; paused says so by its colour, as the Play button does by
        // its icon.
        string text = (m_clip.Get == null)
            ? "Not cooked yet"
            : (Seconds(m_time) + " / " + Seconds(Length));
        if (m_state.Text != text)
        {
            m_state.Text = text;
        }

        if (m_playing)
        {
            m_state.AddClass("playing");
            m_state.RemoveClass("paused");
        }
        else
        {
            m_state.AddClass("paused");
            m_state.RemoveClass("playing");
        }
    }

    /// The clip's events as the ruler's markers: the page's own (a source is a class, and the page
    /// already has its base).
    private sealed class EventMarkers : ITimeMarkerSource
    {
        private readonly AnimationClipEditorPage m_page;

        public EventMarkers(AnimationClipEditorPage page) => m_page = page;

        public override int MarkerCount => m_page.MarkerCount;

        public void Changed() => NotifyTimeMarkersChanged();

        public override void GetMarker(int marker, TimeMarker outMarker) =>
            m_page.GetMarker(marker, outMarker);

        public override void BeginMarkerMove(int marker) => m_page.BeginMarkerMove(marker);

        public override void PreviewMarkerMove(int marker, float time) =>
            m_page.PreviewMarkerMove(marker, time);

        public override void CommitMarkerMove() => m_page.CommitMarkerMove();

        public override void CancelMarkerMove() => m_page.CancelMarkerMove();
    }
}
