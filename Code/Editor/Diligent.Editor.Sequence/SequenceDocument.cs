using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Resource;
using Diligent.Sequencing;
using Diligent.Sequencing.Pipeline;
using SequenceData = Diligent.Sequencing.Sequence;

namespace Diligent.Editor.Sequence;

/// A sequence as bytes and back: what an undo step keeps, and how the preview takes a copy of its
/// own. The tracks are objects the sequence owns, so a step or a play holding the live ones would
/// lose them to the next rebuild.
public static class SequenceBytes
{
    public static void Write(SequenceData sequence, List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        ArgumentNullException.ThrowIfNull(outBytes);

        Diligent.Core.IO.MemoryStream stream = new Diligent.Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
        sequence.Serialize(writer);
        outBytes.Clear();
        outBytes.AddRange(stream.Bytes);
    }

    /// A new sequence read from `bytes`, its tracks' assets bound through `resources` when given.
    public static SequenceData Read(ReadOnlySpan<byte> bytes, ResourceManager? resources)
    {
        Diligent.Core.IO.MemoryStream stream = new Diligent.Core.IO.MemoryStream();
        _ = stream.Write(bytes);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        SequenceData read = new SequenceData();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        read.Serialize(reader);
        if (resources != null)
        {
            foreach (SequenceTrack track in read.Tracks)
            {
                track.ResolveResources(resources);
            }
        }

        return read;
    }

    /// A copy of `sequence`.
    public static SequenceData Copy(SequenceData sequence, ResourceManager? resources)
    {
        List<byte> bytes = [];
        Write(sequence, bytes);
        return Read([.. bytes], resources);
    }
}

/// The sequence the panel edits. A sequence is an asset of its own, not part of the scene it plays
/// in, so it keeps its own history and its own unsaved mark, as a property animation clip does.
/// Every edit is one undo step that records the whole sequence before and after as its serialized
/// bytes: its tracks are objects the sequence owns, so a step holding them would see them change or
/// go. A gesture (dragging a key or a section) edits live and becomes one step when it ends, or
/// nothing when it is cancelled. Each change rebuilds the tracks the document holds, and its
/// version says so, so the preview begins its play again on the new ones.
public sealed class SequenceDocument
{
    private readonly EditorContext m_context;

    /// The sequence's history, which keeps the place last saved (or loaded).
    private readonly EditorCommandStack m_commands = new EditorCommandStack();

    /// The sequence as it last stood (a load, a step, an undo): what an in-place change is recorded
    /// from.
    private readonly List<byte> m_current = [];

    private SequenceData m_sequence = new SequenceData();
    private Guid m_id = Guid.Empty;
    private string m_name = string.Empty;

    /// A gesture's sequence as it began; null while none is open.
    private List<byte>? m_gestureBefore;

    private ulong m_version;

    public SequenceDocument(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        m_context = context;

        // Told once the history has moved, so the unsaved mark is the history's new place.
        m_commands.OnChanged = Changed;
    }

    /// Told after any change: an edit, a gesture's preview, an undo, a load.
    public Action? OnChanged { get; set; }

    public bool HasSequence => m_id != Guid.Empty;

    public Guid SequenceId => m_id;

    public string Name => m_name;

    public bool IsDirty => HasSequence && !m_commands.IsAtSaved;

    /// BORROWED, and replaced by any change: ask again rather than keep it.
    public SequenceData Sequence => m_sequence;

    public EditorCommandStack Commands => m_commands;

    public bool InGesture => m_gestureBefore != null;

    /// Moves on whenever the tracks are rebuilt (an edit, an undo, a load): what a play began on
    /// the old ones must begin again.
    public ulong Version => m_version;

    public SequenceData GestureSequence => m_sequence;

    /// The length it plays over: its authored duration or its content's, whichever is later (at
    /// least a second).
    public float Length => System.Math.Max(
        System.Math.Max(m_sequence.Duration, m_sequence.ComputeDuration()), 1.0f);

    /// Reads the sequence asset `sequenceId` (its history let go); false when there is no such
    /// sequence.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset through the serializable registry.")]
    public bool Load(Guid sequenceId)
    {
        Instance? instance = m_context.Project?.SourceDb.GetInstance(sequenceId);
        if (instance?.ReadObject() is not SequenceAsset asset)
        {
            return false;
        }

        CancelGesture();

        // The read sequence is this document's alone: taken from the asset, which is let go.
        m_sequence = asset.Source.Sequence;
        asset.Source.Sequence = new SequenceData();

        ResourceManager? resources = m_context.Resources;
        if (resources != null)
        {
            foreach (SequenceTrack track in m_sequence.Tracks)
            {
                track.ResolveResources(resources);
            }
        }

        m_id = sequenceId;
        m_name = instance.Name;
        SequenceBytes.Write(m_sequence, m_current);
        m_commands.Clear();
        m_commands.MarkSaved();
        Changed();
        return true;
    }

    /// Writes the sequence to its asset and asks for a cook; it is then saved.
    public Result Save()
    {
        Instance? instance = (HasSequence && (m_context.Project != null))
            ? m_context.Project.SourceDb.GetInstance(m_id)
            : null;
        if (instance == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        SequenceAsset asset = new SequenceAsset();

        // Lent for the write, which only reads it.
        SequenceData held = asset.Source.Sequence;
        asset.Source.Sequence = m_sequence;
        Result written = instance.WriteObject(asset);
        asset.Source.Sequence = held;
        if (written.IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: writing the sequence '{m_name}' failed");
            return written;
        }

        m_commands.MarkSaved();
        m_context.RequestCook(false);

        // The unsaved mark.
        Changed();
        return Result.Ok;
    }

    /// No sequence, its history let go.
    public void Close()
    {
        CancelGesture();
        m_sequence = new SequenceData();
        m_current.Clear();
        m_id = Guid.Empty;
        m_name = string.Empty;
        m_commands.Clear();
        m_commands.MarkSaved();
        Changed();
    }

    /// An edit made at once: `mutate` changes the sequence, one step (its duration grown to cover
    /// what it holds).
    public void Edit(string typeId, Action<SequenceData> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        if (!HasSequence || InGesture)
        {
            return;
        }

        List<byte> before = [];
        SequenceBytes.Write(m_sequence, before);
        mutate(m_sequence);
        Push(typeId, before);
    }

    /// A change already made to the sequence in place (the inspector writes a track's fields as
    /// they are edited), recorded as one step from the sequence as it last stood; none when nothing
    /// changed.
    public void RecordEdit(string typeId)
    {
        if (!HasSequence || InGesture)
        {
            return;
        }

        List<byte> before = [.. m_current];
        Push(typeId, before);
    }

    /// A gesture: the sequence edited live (GestureSequence, then PreviewGesture to show it), one
    /// step when it commits; cancelled, the sequence as it was.
    public void BeginGesture()
    {
        if (!HasSequence)
        {
            return;
        }

        if (InGesture)
        {
            CancelGesture();
        }

        List<byte> began = [];
        SequenceBytes.Write(m_sequence, began);
        m_gestureBefore = began;
    }

    /// Puts the sequence back as the gesture found it, so a preview applies its whole change again
    /// from there (a drag's delta is from where it began). The sequence is replaced: ask for it
    /// again.
    public void RestoreGestureStart()
    {
        if (InGesture)
        {
            Restore(m_gestureBefore!);
        }
    }

    /// The tracks changed in place: the version moves on (Changed), so a play on them begins again.
    public void PreviewGesture() => Changed();

    public void CommitGesture(string typeId)
    {
        if (!InGesture)
        {
            return;
        }

        List<byte> before = m_gestureBefore!;
        m_gestureBefore = null;
        Push(typeId, before);
    }

    public void CancelGesture()
    {
        if (!InGesture)
        {
            return;
        }

        Restore(m_gestureBefore!);
        m_gestureBefore = null;
        Changed();
    }

    // The sequence as it is now after `before` (taken), one step.
    private void Push(string typeId, List<byte> before)
    {
        // The duration never cuts off what the sequence holds.
        m_sequence.Duration = System.Math.Max(m_sequence.Duration,
            m_sequence.ComputeDuration());

        List<byte> after = [];
        SequenceBytes.Write(m_sequence, after);

        // Nothing changed (a refused deletion, a gesture back where it began): no step to undo.
        if (System.Linq.Enumerable.SequenceEqual(after, before))
        {
            Changed();
            return;
        }

        _ = m_commands.Execute(new Step(this, typeId, before, after));
    }

    // The history tells, once it has moved.
    private void Restore(List<byte> bytes)
    {
        m_sequence = SequenceBytes.Read([.. bytes], m_context.Resources);
        m_current.Clear();
        m_current.AddRange(bytes);
    }

    private void Changed()
    {
        m_version++;
        OnChanged?.Invoke();
    }

    // One step: the whole sequence before and after, as bytes.
    private sealed class Step : EditorCommand
    {
        private readonly SequenceDocument m_document;
        private readonly string m_typeId;
        private readonly List<byte> m_before;
        private readonly List<byte> m_after;

        internal Step(SequenceDocument document, string typeId, List<byte> before,
            List<byte> after)
        {
            m_document = document;
            m_typeId = typeId;
            m_before = before;
            m_after = after;
        }

        public override string TypeId => m_typeId;

        public override bool Execute()
        {
            m_document.Restore(m_after);
            return true;
        }

        public override void Undo() => m_document.Restore(m_before);
    }
}
