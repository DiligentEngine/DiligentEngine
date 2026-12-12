using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.PropertyAnimation;
using Diligent.PropertyAnimation.Pipeline;
using Diligent.PropertyAnimation.Resource;

namespace Diligent.Editor.PropertyAnimation;

/// A property animation clip open for editing: the clip asset read into a clip, its own history and
/// unsaved mark. A clip is an asset of its own, not the scene it animates in, so its edits are not
/// the scene page's steps; the mark follows the history, so undoing back to where it was saved
/// clears it.
public sealed class ClipDocument
{
    private readonly EditorContext m_context;

    private readonly PropertyAnimationClip m_clip = new PropertyAnimationClip();

    /// The clip's history, which keeps the place last saved (or loaded).
    private readonly EditorCommandStack m_commands = new EditorCommandStack();

    private Guid m_id = Guid.Empty;
    private string m_name = string.Empty;

    /// A gesture's clip as it began; null while none is open.
    private PropertyAnimationClip? m_gestureBefore;

    public ClipDocument(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        m_context = context;

        // Told once the history has moved (a step, an undo, a redo), so the unsaved mark it shows
        // is the history's new place, not the one it is leaving.
        m_commands.OnChanged = Changed;
    }

    /// Told after any change to the clip: an edit, a gesture's preview, an undo, a load.
    public Action? OnChanged { get; set; }

    public bool HasClip => m_id != Guid.Empty;

    public Guid ClipId => m_id;

    public string Name => m_name;

    public bool IsDirty => HasClip && !m_commands.IsAtSaved;

    public PropertyAnimationClip Clip => m_clip;

    public EditorCommandStack Commands => m_commands;

    public bool InGesture => m_gestureBefore != null;

    public PropertyAnimationClip GestureClip => m_clip;

    /// Its length: the one authored, or its last key's time, whichever is later (at least a
    /// second).
    public float Length => System.Math.Max(
        System.Math.Max(m_clip.Duration, m_clip.ComputeDuration()), 1.0f);

    /// Reads the clip asset `clipId` (its history let go); false when there is no such clip.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset through the serializable registry.")]
    public bool Load(Guid clipId)
    {
        Instance? instance = m_context.Project?.SourceDb.GetInstance(clipId);
        if (instance?.ReadObject() is not PropertyAnimationClipAsset asset)
        {
            return false;
        }

        CancelGesture();

        PropertyAnimationClip read = new PropertyAnimationClip();
        asset.Source.FillClip(read);
        read.CopyTo(m_clip);
        m_id = clipId;
        m_name = instance.Name;
        m_commands.Clear();
        m_commands.MarkSaved();
        Changed();
        return true;
    }

    /// Writes the clip to its asset and asks for a cook; the clip is then saved.
    public Result Save()
    {
        Instance? instance = (HasClip && (m_context.Project != null))
            ? m_context.Project.SourceDb.GetInstance(m_id)
            : null;
        if (instance == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        PropertyAnimationClipAsset asset = new PropertyAnimationClipAsset();
        PropertyAnimationClipSource.FromClip(m_clip, asset.Source);

        Result written = instance.WriteObject(asset);
        if (written.IsError)
        {
            GlobalLogger.Log(LogLevel.Warning, $"Editor: writing the clip '{m_name}' failed");
            return written;
        }

        m_commands.MarkSaved();
        m_context.RequestCook(false);

        // The unsaved mark.
        Changed();
        return Result.Ok;
    }

    /// No clip, its history let go.
    public void Close()
    {
        CancelGesture();
        new PropertyAnimationClip().CopyTo(m_clip);
        m_id = Guid.Empty;
        m_name = string.Empty;
        m_commands.Clear();
        m_commands.MarkSaved();
        Changed();
    }

    /// An edit made at once: `mutate` changes the clip, one step (its length grown to its keys).
    public void Edit(string typeId, Action<PropertyAnimationClip> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        if (!HasClip || InGesture)
        {
            return;
        }

        PropertyAnimationClip before = m_clip.Clone();
        mutate(m_clip);
        Push(typeId, before);
    }

    /// A gesture: the clip edited live (GestureClip, then PreviewGesture to show it), one step when
    /// it commits; cancelled, the clip as it was.
    public void BeginGesture()
    {
        if (!HasClip)
        {
            return;
        }

        if (InGesture)
        {
            CancelGesture();
        }

        m_gestureBefore = m_clip.Clone();
    }

    public void PreviewGesture() => Changed();

    public void CommitGesture(string typeId)
    {
        if (!InGesture)
        {
            return;
        }

        PropertyAnimationClip before = m_gestureBefore!;
        m_gestureBefore = null;
        Push(typeId, before);
    }

    public void CancelGesture()
    {
        if (!InGesture)
        {
            return;
        }

        m_gestureBefore!.CopyTo(m_clip);
        m_gestureBefore = null;
        Changed();
    }

    // The clip as it is now after `before` (taken), one step.
    private void Push(string typeId, PropertyAnimationClip before)
    {
        // Its length never cuts a key off.
        m_clip.Duration = System.Math.Max(m_clip.Duration, m_clip.ComputeDuration());
        _ = m_commands.Execute(new Step(this, typeId, before, m_clip.Clone()));
    }

    // The history tells, once it has moved.
    private void Apply(PropertyAnimationClip state) => state.CopyTo(m_clip);

    private void Changed() => OnChanged?.Invoke();

    // One step: the whole clip before and after.
    private sealed class Step : EditorCommand
    {
        private readonly ClipDocument m_document;
        private readonly string m_typeId;
        private readonly PropertyAnimationClip m_before;
        private readonly PropertyAnimationClip m_after;

        internal Step(ClipDocument document, string typeId, PropertyAnimationClip before,
            PropertyAnimationClip after)
        {
            m_document = document;
            m_typeId = typeId;
            m_before = before;
            m_after = after;
        }

        public override string TypeId => m_typeId;

        public override bool Execute()
        {
            m_document.Apply(m_after);
            return true;
        }

        public override void Undo() => m_document.Apply(m_before);
    }
}
