using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Audio;
using Diligent.Audio.Pipeline;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Engine.Audio;
using Diligent.GUI;
using Diligent.Runtime.Client;
using Random = Diligent.Core.Random;

namespace Diligent.Editor.Audio;

/// A sound cue on the GUI from its markup (the package's Data/Editor/SoundCuePage.xml). The cue on
/// the grid: how it picks (at random never the same twice running, at random, or in order), its
/// pitch and volume ranges, then its variants, a list as every page's (the count with Add, each
/// element under it, removed and moved from its menu; eight at most), each a clip (an asset slot)
/// and its weight. A variant added has no clip until one is picked, then joins the cue; a clip
/// cleared takes it out. On the asset the variants are kept in order from the first slot (a gap
/// closes: the resolver skips empty slots, so the cue plays the same). Each change to the cue is
/// one undo step. The kit's transport auditions it as the game plays it: the runtime's resolver
/// picks the variant (its weights, its no repeat, its order) and the pitch and volume within the
/// ranges, played through the runtime's audio engine; what it picked is said beside the transport.
/// A cue with no clip says so.
public sealed class SoundCueEditorPage : AssetObjectPage, IPlaybackPage
{
    public const string MarkupPath = "Editor/SoundCuePage.xml";

    private static readonly RangeRow[] Ranges =
    [
        new RangeRow("pitchMin", "Pitch Min"),
        new RangeRow("pitchMax", "Pitch Max"),
        new RangeRow("volumeMin", "Volume Min"),
        new RangeRow("volumeMax", "Volume Max"),
    ];

    /// Through the runtime context's audio (none in a test).
    private readonly AuditionVoice m_voice;

    /// Variants added and given no clip yet: each one's weight (the cue holds none without a clip).
    private readonly List<float> m_pending = [];

    /// The variants' clips read for auditioning, by their assets' ids.
    private readonly Dictionary<Guid, AudioClip> m_clips = [];

    /// The markup's: the tree holds it.
    private readonly Label? m_state;

    /// The rows; the base's sections let go of them first (ClearSections).
    private PropertyBag? m_cueRows;
    private PropertyBag? m_variantRows;

    private Random m_random;
    private int m_lastVariant = -1;
    private uint m_sequence;

    /// What the last play picked, said beside the transport.
    private string m_picked = string.Empty;

    /// It takes `services`.
    [RequiresUnreferencedCode("Reads the asset's fields by reflection.")]
    public SoundCueEditorPage(EditorContext context, AssetPageServices services,
        Instance instance)
        : base(context, services, instance, typeof(SoundCueAsset), MarkupPath)
    {
        // The cue's fields are a fixed bank of slots: its rows are the page's.
        HideAssetRows();

        m_voice = new AuditionVoice(Services.Host?.Subsystems.GetSubsystem<AudioSubsystem>());
        m_state = Find<Label>("cue-state");
        BuildRows();
        BindAction(Find<ButtonBase>("cue-restart"), "playback.restart");
        BindAction(Find<ButtonBase>("cue-play"), "playback.play");
        BindAction(Find<ButtonBase>("cue-stop"), "playback.stop");
        ShowRows();
        ShowState("stopped", "Stopped");
    }

    // === IPlaybackPage ===

    public bool CanPlay => (VariantCount > 0) && m_voice.HasEngine;

    public bool IsPlaying => m_voice.IsPlaying;

    // === For tests ===

    public PropertyBag? CueRows => m_cueRows;

    public PropertyBag? VariantRows => m_variantRows;

    public string State => (m_state != null) ? m_state.Text : string.Empty;

    /// How many variants hold a clip.
    public int VariantCount
    {
        get
        {
            int count = 0;
            SoundCueAsset? cue = Cue;
            if (cue != null)
            {
                foreach (SoundCueSlot slot in cue.Slots)
                {
                    if (slot.ClipId != Guid.Empty)
                    {
                        count++;
                    }
                }
            }

            return count;
        }
    }

    private SoundCueAsset? Cue => ObjectAs<SoundCueAsset>();

    public override void OnClose()
    {
        StopAudition();

        // The grid's sections let go of the rows before they go (the base's outlive these).
        ClearSections();
        DeleteRows();
        base.OnClose();
    }

    public void Play()
    {
        if (!m_voice.IsActive)
        {
            StartAudition();
            return;
        }

        m_voice.SetPaused(false);
        ShowState("playing", m_picked);
    }

    public void Pause()
    {
        if (!m_voice.IsPlaying)
        {
            return;
        }

        m_voice.SetPaused(true);
        ShowState("paused", string.Create(CultureInfo.InvariantCulture, $"Paused: {m_picked}"));
    }

    /// Stops and rewinds to the start (the interface's StopPlayback, as the port renamed it).
    public void StopPlayback() => StopAudition();

    public void Restart() => StartAudition();

    /// An edit of a row as the grid commits one (`rows` one of the page's bags).
    public void EditRow(PropertyBag rows, string path, Variant value)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // As the grid's commit leaves it.
        rows.SetValue(path, 0, value);
        Committed(rows, path, value);
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        // The bar, the transport with it, each frame.
        base.OnUpdate(host, dt);
        if (m_voice.IsActive && !m_voice.Poll(out _))
        {
            // Played out, or its voice taken.
            StopAudition();
        }
    }

    protected override void OnObjectChanged() => ShowRows();

    /// The cue's variants packed in order (the list the grid shows), into `outVariants`.
    private static void VariantsOf(SoundCueAsset cue, List<CueVariant> outVariants)
    {
        foreach (SoundCueSlot slot in cue.Slots)
        {
            if (slot.ClipId != Guid.Empty)
            {
                outVariants.Add(new CueVariant(slot.ClipId, slot.Weight));
            }
        }
    }

    // Writes `variants` back from the first slot on, the rest emptied (a gap between variants
    // closes: the resolver skips empty slots, so the cue plays the same).
    private static void SetVariants(SoundCueAsset cue, List<CueVariant> variants)
    {
        for (int slot = 0; slot < cue.Slots.Count; slot++)
        {
            bool used = slot < variants.Count;
            cue.Slots[slot].ClipId = used ? variants[slot].Clip : Guid.Empty;
            cue.Slots[slot].Weight = used ? variants[slot].Weight : 1.0f;
        }
    }

    // The element a path names ("variants.2.weight": 2); -1 when it names none.
    private static int ElementOf(string path)
    {
        string element = new string(Toolkit.ParentPropertyPath(path));
        if (!Toolkit.ParentPropertyPath(element).SequenceEqual("variants"))
        {
            return -1;
        }

        return int.TryParse(element[9..], CultureInfo.InvariantCulture, out int index)
            && (index >= 0)
            ? index
            : -1;
    }

    private static Guid GuidOf(string text)
    {
        string trimmed = text.Trim();
        return ((trimmed.Length != 0) && Guid.TryParse(trimmed, out Guid id)) ? id : Guid.Empty;
    }

    /// The rows' values from the cue: the variants with a clip, then those added and given no clip
    /// yet (the page's own).
    private void ShowRows()
    {
        SoundCueAsset? cue = Cue;
        if ((cue == null) || (m_cueRows == null) || (m_variantRows == null))
        {
            return;
        }

        m_cueRows.SetValue("mode", 0, new Variant((long)cue.Mode));
        m_cueRows.SetValue("pitchMin", 0, new Variant((double)cue.PitchMin));
        m_cueRows.SetValue("pitchMax", 0, new Variant((double)cue.PitchMax));
        m_cueRows.SetValue("volumeMin", 0, new Variant((double)cue.VolumeMin));
        m_cueRows.SetValue("volumeMax", 0, new Variant((double)cue.VolumeMax));

        List<CueVariant> variants = [];
        VariantsOf(cue, variants);

        int room = SoundCueAsset.SlotCount - variants.Count;
        while (m_pending.Count > room)
        {
            m_pending.RemoveAt(m_pending.Count - 1);
        }

        int count = variants.Count + m_pending.Count;
        m_variantRows.ResizeList("variants", 0, count);
        for (int i = 0; i < count; i++)
        {
            bool kept = i < variants.Count;
            m_variantRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"variants.{i}.clip"), 0,
                new Variant(kept ? variants[i].Clip.ToString() : string.Empty));
            m_variantRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"variants.{i}.weight"), 0,
                new Variant((double)(kept
                    ? variants[i].Weight
                    : m_pending[i - variants.Count])));
        }

        SetNotice("empty", (variants.Count == 0)
            ? "This cue has no clip: add a variant and pick its clip, or nothing plays."
            : string.Empty);
    }

    /// The rows, made once: the cue's, then its variants as a list.
    private void BuildRows()
    {
        m_cueRows = new PropertyBag();
        m_variantRows = new PropertyBag();

        PropertyInfo mode = m_cueRows.Add("mode", PropertyKind.Enum);
        mode.DisplayName = "Picks";
        mode.Description = "How a play picks its variant: at random but never the one before, at "
            + "random, or each in turn";
        mode.AddChoice("At random, never twice running", (long)SoundCueMode.RandomNoRepeat);
        mode.AddChoice("At random", (long)SoundCueMode.Random);
        mode.AddChoice("In order", (long)SoundCueMode.Sequential);

        foreach (RangeRow range in Ranges)
        {
            PropertyInfo info = m_cueRows.Add(range.Path, PropertyKind.Float);
            info.DisplayName = range.Shown;
            info.HasRange = true;
            info.Min = 0.0;
            info.Max = 4.0;
            info.Step = 0.01;
            info.Hint = "slider";
        }

        // A list as every page's: the count with Add (eight at most), a variant a clip and its
        // weight.
        PropertyInfo list = m_variantRows.AddList("variants", PropertyKind.Group, new Variant());
        list.DisplayName = "Variants";
        list.Description =
            "What a play picks from: each a clip, picked against the others by its weight";
        list.MaxCount = (uint)SoundCueAsset.SlotCount;

        PropertyInfo? clip = m_variantRows.AddElementField("variants", "clip",
            PropertyKind.Reference, new Variant(string.Empty));
        if (clip != null)
        {
            clip.DisplayName = "Clip";
            clip.ReferenceType = typeof(AudioClip);
        }

        PropertyInfo? weight = m_variantRows.AddElementField("variants", "weight",
            PropertyKind.Float, new Variant(1.0));
        if (weight != null)
        {
            weight.DisplayName = "Weight";
            weight.Description = "How often it is picked against the others' weights";
            weight.HasRange = true;
            weight.Min = 0.0;
            weight.Max = 100.0;
            weight.Step = 0.1;
        }

        foreach (PropertyBag rows in (PropertyBag[])[m_cueRows, m_variantRows])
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

        m_variantRows.SetOnListEdited((path, edit) => ListEdited(edit));
        AddSection("cue", "Cue", m_cueRows);
        AddSection("variants", "Variants", m_variantRows);
    }

    /// The two sections' rows let go; the grid let go of them first (ClearSections).
    private void DeleteRows()
    {
        m_cueRows = null;
        m_variantRows = null;
    }

    private void Committed(PropertyBag rows, string path, Variant value)
    {
        if (Cue == null)
        {
            return;
        }

        if (ReferenceEquals(rows, m_cueRows))
        {
            if (path == "mode")
            {
                byte mode = (byte)System.Math.Clamp(value.AsInt, 0, 2);
                EditWhole("edit_soundcue", edited => ((SoundCueAsset)edited).Mode = mode);
                return;
            }

            float range = (float)value.AsFloat;
            EditWhole("edit_soundcue", edited =>
            {
                SoundCueAsset cue = (SoundCueAsset)edited;
                if (path == "pitchMin")
                {
                    cue.PitchMin = range;
                }
                else if (path == "pitchMax")
                {
                    cue.PitchMax = range;
                }
                else if (path == "volumeMin")
                {
                    cue.VolumeMin = range;
                }
                else if (path == "volumeMax")
                {
                    cue.VolumeMax = range;
                }
            });

            return;
        }

        int element = ElementOf(path);
        if (element < 0)
        {
            return;
        }

        List<CueVariant> held = [];
        VariantsOf(Cue, held);
        int kept = held.Count;
        if (path.EndsWith(".clip", StringComparison.Ordinal))
        {
            Guid clip = GuidOf(value.AsString);
            if (element < kept)
            {
                // Its clip picked again, or cleared: a cleared one leaves the cue, its row kept to
                // fill.
                if (clip == Guid.Empty)
                {
                    m_pending.Insert(0, 1.0f);
                }

                EditVariants(variants =>
                {
                    if (clip == Guid.Empty)
                    {
                        variants.RemoveAt(element);
                    }
                    else
                    {
                        variants[element] = new CueVariant(clip, variants[element].Weight);
                    }
                });
            }
            else if ((clip != Guid.Empty) && ((element - kept) < m_pending.Count))
            {
                // A variant added and now given its clip joins the cue, with the weight it was
                // given.
                float weight = m_pending[element - kept];
                m_pending.RemoveAt(element - kept);
                EditVariants(variants => variants.Add(new CueVariant(clip, weight)));
            }

            return;
        }

        if (path.EndsWith(".weight", StringComparison.Ordinal))
        {
            float weight = (float)System.Math.Max(0.0, value.AsFloat);
            if (element < kept)
            {
                EditVariants(variants =>
                    variants[element] = new CueVariant(variants[element].Clip, weight));
            }
            else if ((element - kept) < m_pending.Count)
            {
                // Kept until it has a clip.
                m_pending[element - kept] = weight;
            }
        }
    }

    /// A list edit the grid made (Add, a removal, a move), as the cue's: one undo step, or the
    /// page's own while a variant has no clip.
    private void ListEdited(ListEdit edit)
    {
        SoundCueAsset? cue = Cue;
        if (cue == null)
        {
            return;
        }

        List<CueVariant> held = [];
        VariantsOf(cue, held);
        int kept = held.Count;
        switch (edit.Kind)
        {
            case ListEdit.ListOp.Insert:
                // Added at the end with no clip yet: the page's until a clip is picked (no step:
                // the cue has not changed).
                m_pending.Add(1.0f);
                break;

            case ListEdit.ListOp.Remove:
                {
                    int index = edit.Index;
                    if (index < kept)
                    {
                        EditVariants(variants => variants.RemoveAt(index));
                    }
                    else if ((index - kept) < m_pending.Count)
                    {
                        m_pending.RemoveAt(index - kept);
                    }

                    break;
                }

            default:
                {
                    int from = edit.Index;
                    int to = edit.To;
                    if ((from < kept) && (to < kept))
                    {
                        EditVariants(variants =>
                        {
                            CueVariant moved = variants[from];
                            variants.RemoveAt(from);
                            variants.Insert(to, moved);
                        });
                    }

                    break;
                }
        }

        // The list as the cue and the page hold it (a move past those with a clip goes back).
        ShowRows();
    }

    /// One change to the cue's variants as a list, packed back from the first slot: one undo step.
    private void EditVariants(Action<List<CueVariant>> change) =>
        EditWhole("edit_soundcue", edited =>
        {
            SoundCueAsset cue = (SoundCueAsset)edited;
            List<CueVariant> variants = [];
            VariantsOf(cue, variants);
            change(variants);
            SetVariants(cue, variants);
        });

    /// Variant `slot`'s clip, read for auditioning (kept by its asset's id); null when it has none.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the clip asset through the serializable registry.")]
    private AudioClip? SlotClip(int slot)
    {
        SoundCueAsset? cue = Cue;
        Guid id = (cue != null) ? cue.Slots[slot].ClipId : Guid.Empty;
        if ((id == Guid.Empty) || (Context.Project == null))
        {
            return null;
        }

        if (m_clips.TryGetValue(id, out AudioClip? kept))
        {
            return kept;
        }

        Instance? instance = Context.Project.SourceDb.GetInstance(id);
        AudioClip? clip = Audition.ReadClip(Context.Project,
            instance?.ReadObject() as AudioClipAsset, out _);
        if (clip != null)
        {
            m_clips[id] = clip;
        }

        return clip;
    }

    private void StartAudition()
    {
        StopAudition();

        SoundCueAsset? cue = Cue;
        if ((cue == null) || !CanPlay)
        {
            return;
        }

        // As the game resolves it: the runtime's own resolver over the same weights and ranges.
        SoundCue resolved = new SoundCue
        {
            Mode = (SoundCueMode)cue.Mode,
            PitchMin = cue.PitchMin,
            PitchMax = cue.PitchMax,
            VolumeMin = cue.VolumeMin,
            VolumeMax = cue.VolumeMax,
        };

        for (int slot = 0; slot < cue.Slots.Count; slot++)
        {
            resolved.Variants.Add(new SoundCueVariant
            {
                Clip = SlotClip(slot),
                Weight = cue.Slots[slot].Weight,
            });
        }

        SoundCuePick pick = SoundCue.Resolve(resolved, ref m_random, m_lastVariant,
            ref m_sequence);
        if (pick.VariantIndex < 0)
        {
            ShowState("faulted", "No variant could play: its clips are missing or did not decode");
            return;
        }

        m_lastVariant = pick.VariantIndex;

        AudioPlayParams parameters = new AudioPlayParams
        {
            Pitch = pick.Pitch,
            Volume = pick.Volume,
        };

        if (!m_voice.Start(resolved.Variants[pick.VariantIndex].Clip, parameters))
        {
            ShowState("faulted", "No voice: the audio engine did not start one");
            return;
        }

        // Which variant, counted as the grid shows them.
        int shown = 0;
        for (int slot = 0; slot <= pick.VariantIndex; slot++)
        {
            if (cue.Slots[slot].ClipId != Guid.Empty)
            {
                shown++;
            }
        }

        m_picked = string.Create(CultureInfo.InvariantCulture,
            $"Variant {shown}, pitch {pick.Pitch:F2}, volume {pick.Volume:F2}");
        ShowState("playing", m_picked);
    }

    private void StopAudition()
    {
        m_voice?.Stop();
        ShowState("stopped", "Stopped");
    }

    private void ShowState(string state, string text) =>
        Audition.ShowTransportState(m_state, state, text);

    private readonly struct RangeRow
    {
        internal RangeRow(string path, string shown)
        {
            Path = path;
            Shown = shown;
        }

        internal string Path { get; }

        internal string Shown { get; }
    }

    /// A variant as the list shows it: a clip and its weight.
    private readonly struct CueVariant
    {
        internal CueVariant(Guid clip, float weight)
        {
            Clip = clip;
            Weight = weight;
        }

        internal Guid Clip { get; }

        internal float Weight { get; }
    }
}
