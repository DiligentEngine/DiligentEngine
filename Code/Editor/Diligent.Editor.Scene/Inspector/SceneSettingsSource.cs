using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Scene;

// A scene system's settings block as a property source, for the inspector while the scene is
// selected. A block's values are its own, or a profile's while it uses one (shared by every scene
// that does): each property shows and edits where the edit context says it lands
// (SettingsEditProfile: the profile's values, or the block's own for its scene-only fields, its
// source and profile reference). Two field sources of the block's type stand for the two, and each
// call goes to the one its property's top-level name lands in. Every edit is one undo step: on the
// block's own values the edit context's MutateSceneSettings, on a profile's a command that puts its
// values back, found again (a profile may move), and notes the profile edited, so the page's save
// writes it to the profile's asset.
public sealed class SceneSettingsSource : IPropertySource
{
    private readonly SceneEditContext m_edit;
    private readonly Type m_type;
    private readonly Forwarder m_forwarder;

    // The block's own values.
    private readonly FieldPropertySource m_own;

    // A profile's, while the block uses one.
    private readonly FieldPropertySource m_profile;

    private Guid m_profileId = Guid.Empty;

    // Counts the edits, each a group of its own.
    private ulong m_edits;

    /// `edit` is borrowed and outlives it.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.FieldPropertySource, which reflects; see open question 6.")]
    public SceneSettingsSource(SceneEditContext edit, Type settingsType)
    {
        m_edit = edit;
        m_type = settingsType;
        m_forwarder = new Forwarder(this);
        m_own = new FieldPropertySource(settingsType, 1,
            index => m_edit.SettingsEditTarget(m_type, Guid.Empty),
            apply =>
            {
                // Never coalesced with the last.
                m_edit.Commands.BeginGroup($"inspector.settings.{++m_edits}");
                _ = m_edit.MutateSceneSettings(m_type, system =>
                {
                    object? values = system.Settings;
                    if (values != null)
                    {
                        apply(0, values);
                    }
                });

                m_edit.Commands.EndGroup();
            })
        {
            Client = m_forwarder,
        };

        m_profile = new FieldPropertySource(settingsType, 1,
            index => (m_profileId == Guid.Empty)
                ? null
                : m_edit.SettingsEditTarget(m_type, m_profileId),
            CommitProfile)
        {
            Client = m_forwarder,
        };

        _ = Bind();
    }

    public override int ObjectCount => 1;

    public Type SettingsType => m_type;

    /// Lets both field sources go, before the scene does. What the Beef's destructor did.
    public void Detach()
    {
        m_own.Client = null;
        m_profile.Client = null;
    }

    /// The values found again (a block or a profile may have moved), the grid told when one
    /// changed.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.TakeChanges, which reflects; see open question 6.")]
    public void Refresh()
    {
        // A profile taken or let go: the rows told already.
        bool bound = Bind();

        // Called every frame while the settings show: the grid hears of it only when a value moved.
        // Both sources are looked at, so each remembers what it showed.
        bool own = m_own.TakeChanges();
        bool profile = m_profile.TakeChanges();
        if (!bound && (own || profile))
        {
            NotifyValuesChanged();
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos) =>

        // Both stand for the same type, so the rows are the block's; their values each one's.
        SourceOf(parent)?.GetProperties(parent, outInfos);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override Variant GetValue(ReadOnlySpan<char> path, int objectIndex) =>
        SourceOf(path)?.GetValue(path, objectIndex) ?? new Variant();

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void BeginEdit(ReadOnlySpan<char> path) => SourceOf(path)?.BeginEdit(path);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void PreviewEdit(ReadOnlySpan<char> path, PropertyWrite write) =>
        SourceOf(path)?.PreviewEdit(path, write);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void CommitEdit(ReadOnlySpan<char> path, PropertyWrite write) =>
        SourceOf(path)?.CommitEdit(path, write);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void CancelEdit(ReadOnlySpan<char> path) => SourceOf(path)?.CancelEdit(path);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override bool EditList(ReadOnlySpan<char> path, ListEdit edit) =>
        SourceOf(path)?.EditList(path, edit) ?? false;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override Variant GetDefault(ReadOnlySpan<char> path, int objectIndex) =>
        SourceOf(path)?.GetDefault(path, objectIndex) ?? new Variant();

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override bool Revert(ReadOnlySpan<char> path) => SourceOf(path)?.Revert(path) ?? false;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override string GetRevertText(ReadOnlySpan<char> path) =>
        SourceOf(path)?.GetRevertText(path) ?? string.Empty;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override string CopyValue(ReadOnlySpan<char> path) =>
        SourceOf(path)?.CopyValue(path) ?? string.Empty;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneSettingsSource.SourceOf, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason)
    {
        FieldPropertySource? source = SourceOf(path);
        if (source == null)
        {
            reason = string.Empty;
            return false;
        }

        return source.PasteValue(path, text, out reason);
    }

    // === Where an edit lands ===

    // The profile in use now, the grid told when it changed (which values each row shows may have);
    // false when it did not.
    private bool Bind()
    {
        Guid profile = m_edit.FindSystemBySettingsType(m_type)?.SettingsProfile ?? Guid.Empty;
        if (profile == m_profileId)
        {
            return false;
        }

        m_profileId = profile;
        NotifyPropertiesChanged();
        return true;
    }

    // The source `path`'s top-level property lands in: the profile's while the block uses one, else
    // the block's own.
    [RequiresUnreferencedCode("Reaches SceneEditContext.SettingsEditProfile, which reflects; see open question 6.")]
    private FieldPropertySource? SourceOf(ReadOnlySpan<char> path)
    {
        ReadOnlySpan<char> top = path;
        int dot = top.IndexOf('.');
        if (dot >= 0)
        {
            top = top[..dot];
        }

        Guid profile = (top.Length == 0)
            ? Guid.Empty
            : m_edit.SettingsEditProfile(m_type, new string(top));
        if ((profile != Guid.Empty) && (profile == m_profileId)
            && (m_edit.SettingsEditTarget(m_type, profile) != null))
        {
            return m_profile;
        }

        return (m_edit.SettingsEditTarget(m_type, Guid.Empty) != null) ? m_own : null;
    }

    // A profile's edit, one undo step: its values before and after, put back by the command.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.ReadValues and FieldPropertySource.WriteValues, which reflect; see open question 6.")]
    private void CommitProfile(System.Action<int, object> apply)
    {
        object? values = m_edit.SettingsEditTarget(m_type, m_profileId);
        if (values == null)
        {
            return;
        }

        SettingsProfileEditCommand command =
            new SettingsProfileEditCommand(m_edit, m_type, m_profileId);
        m_profile.ReadValues(0, command.Paths, command.Before);
        apply(0, values);

        List<string> paths = [];
        m_profile.ReadValues(0, paths, command.After);

        // As it was, so the command's Execute is the change.
        m_profile.WriteValues(0, command.Paths, command.Before);

        // Never coalesced with the last.
        m_edit.Commands.BeginGroup($"inspector.settings.{++m_edits}");
        _ = m_edit.Commands.Execute(command);
        m_edit.Commands.EndGroup();
    }

    // What either field source tells reaches this one's client.
    private sealed class Forwarder : IPropertySourceClient
    {
        private readonly SceneSettingsSource m_owner;

        internal Forwarder(SceneSettingsSource owner) => m_owner = owner;

        public void OnPropertiesChanged() => m_owner.NotifyPropertiesChanged();

        public void OnValuesChanged() => m_owner.NotifyValuesChanged();
    }
}

/// An edit of a settings profile's values in the scene's inspector: each value before and after,
/// written back into the profile's values found again, the profile noted edited each way.
public sealed class SettingsProfileEditCommand : EditorCommand
{
    private readonly SceneEditContext m_edit;
    private readonly Type m_type;
    private readonly Guid m_profile;

    public SettingsProfileEditCommand(SceneEditContext edit, Type settingsType, Guid profile)
    {
        m_edit = edit;
        m_type = settingsType;
        m_profile = profile;
    }

    public List<string> Paths { get; } = [];

    public List<Variant> Before { get; } = [];

    public List<Variant> After { get; } = [];

    public override string TypeId => "inspector_settings_profile";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SettingsProfileEditCommand.Put, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override bool Execute() => Put(After);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SettingsProfileEditCommand.Put, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void Undo() => _ = Put(Before);

    [RequiresUnreferencedCode("Reaches FieldPropertySource.FieldPropertySource and FieldPropertySource.WriteValues, which reflect; see open question 6.")]
    private bool Put(List<Variant> values)
    {
        if (m_edit.SettingsEditTarget(m_type, m_profile) == null)
        {
            return false;
        }

        FieldPropertySource source = new FieldPropertySource(m_type, 1,
            index => m_edit.SettingsEditTarget(m_type, m_profile), apply => { });
        source.WriteValues(0, Paths, values);

        // A reference's id written: bound to what it names.
        m_edit.ResolveRestoredResources();
        m_edit.NoteSettingsProfileEdited(m_type, m_profile);
        return true;
    }
}
