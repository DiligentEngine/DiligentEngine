using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Runtime.Client;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Generic;

/// The fallback property-form editor for every asset without a dedicated page, on the GUI from its
/// markup (Data/Editor/AssetForm.xml). Registered against `object`, so the registry's nearest-base
/// dispatch routes every bespoke page first and everything else lands here instead of the hard "No
/// editor registered" failure. The form is serialize-driven (see AssetForm).
///
/// On the grid the fields are a property bag: each value a row named by its key made readable (the
/// key itself its tooltip), the fields inside an array a group under the outermost array's key,
/// folded until opened (a model manifest's thousand node fields cost nothing until then), a guid
/// one asset reference taking any asset, a blob its size, read only. An array's count is not a row
/// (the replay cannot resize one), nor the version envelope's entries. Every edit is one undo
/// step, a snapshot of the whole object; a change of shape (a branch of Serialize flipped) builds
/// the rows again, and an undo shows the values again, on the next Refresh, never inside the
/// grid's commit.
public sealed class GenericAssetEditorPage : UIEditorPage
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/AssetForm.xml";

    /// Borrowed.
    private readonly EditorContext m_context;

    private readonly AssetPageServices m_services;
    private readonly string m_title;
    private readonly List<AssetFormField> m_fields = [];

    /// By field: its row's path in the bag (empty: it has no row).
    private readonly List<string> m_paths = [];

    private readonly Node? m_content;

    /// The markup's: the tree holds it.
    private readonly PropertyGrid? m_grid;

    private readonly PageActionBar? m_bar;
    private readonly List<byte> m_undoBaseline = [];

    /// Owned; null when the read failed.
    private ISerializable? m_object;

    private PropertyBag? m_bag;

    /// The shape changed: the bag is built again on Refresh.
    private bool m_rebuild;

    /// The values changed under the rows (an undo): shown again on Refresh.
    private bool m_reshow;

    /// `services` it takes.
    public GenericAssetEditorPage(EditorContext context, AssetPageServices services,
        Instance instance)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(instance);

        m_context = context;
        m_services = services;
        m_title = instance.Name;
        InstanceId = instance.Id;

        m_object = instance.ReadObject();
        if (m_object == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: asset '{m_title}' failed to read, page opens empty");
        }
        else
        {
            _ = AssetForm.Scan(m_object, m_fields);
        }

        Snapshot(m_undoBaseline);

        m_content = m_services.LoadMarkup?.Invoke(MarkupPath);
        if (m_content != null)
        {
            m_bar = new PageActionBar(context.Actions, this);
            m_bar.Bind(Find<ButtonBase>("form-save"), "file.save");
            m_bar.Bind(Find<ButtonBase>("form-undo"), "edit.undo");
            m_bar.Bind(Find<ButtonBase>("form-redo"), "edit.redo");
            m_bar.Bind(Find<ButtonBase>("form-discard"), "page.discardChanges");
            m_bar.Bind(Find<ButtonBase>("form-cook"), "build.cookPage");
            m_bar.Bind(Find<ButtonBase>("form-rebuild"), "build.rebuildPage");

            Label? kind = Find<Label>("form-kind");
            if ((kind != null) && (m_object != null))
            {
                // Its display name, as every page's; its type's name without one.
                Type objectType = m_object.GetType();
                kind.Text = TypeAttributeTable.Get<DisplayNameAttribute>(objectType)?.Name
                    ?? objectType.Name;
            }

            Node? state = Find<Node>("form-state");
            if (state != null)
            {
                state.Displayed = m_object == null;
            }

            m_grid = Find<PropertyGrid>("form-grid");
            if (m_grid != null)
            {
                m_grid.Displayed = m_object != null;
                if (m_services.Refs != null)
                {
                    ResourceRefEditor.Register(m_grid.Editors, m_services.Refs);
                }
            }

            Find<TextField>("form-search")?.SetOnTextChanging(text =>
            {
                if (m_grid != null)
                {
                    m_grid.Filter = text.ToString();
                }
            });
        }

        BuildBag();
    }

    public override string Title => m_title;

    public override Node Content => m_content!;

    // === For tests ===

    public IReadOnlyList<AssetFormField> Fields => m_fields;

    public PropertyBag? Bag => m_bag;

    public PropertyGrid? Grid => m_grid;

    /// The kit's bar: Save, Undo, Redo, Discard Changes, Cook and Rebuild, each an action over the
    /// page.
    public PageActionBar? Bar => m_bar;

    public bool LoadFailed => m_object == null;

    /// The bag's path of field `index` (empty: it has no row).
    public string PathOf(int index) =>
        ((index >= 0) && (index < m_paths.Count)) ? m_paths[index] : string.Empty;

    public override void OnUpdate(IApplicationHost host, float dt) => Refresh();

    /// The bar as the actions are over the page, and the rows built again after a change of shape
    /// or shown again after an undo; once a frame.
    public void Refresh()
    {
        m_bar?.Sync();
        if (m_rebuild)
        {
            BuildBag();
        }
        else if (m_reshow)
        {
            ShowValues();
        }

        m_rebuild = false;
        m_reshow = false;
    }

    public override Result Save()
    {
        if ((m_object == null) || (m_context.Project == null))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        Instance? instance = m_context.Project.SourceDb.GetInstance(InstanceId);
        if (instance == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        Result saved = instance.WriteObject(m_object);
        if (saved.IsOk)
        {
            ClearDirty();
            m_context.RequestCook(false);
            GlobalLogger.Log(LogLevel.Information, $"Editor: saved asset '{m_title}'");
        }

        return saved;
    }

    /// The asset was written outside the page (another editor, an agent): a clean page shows it and
    /// drops its history; one with edits keeps them and says so. With no hook here, the page went
    /// on showing the old values, and its next Save wrote them back.
    public override void OnAssetExternallyModified()
    {
        if (IsDirty)
        {
            m_context.Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                $"'{m_title}' changed on disk but has unsaved edits here - not refreshed."));
            return;
        }

        _ = ReloadFromSource();
    }

    public override bool ReloadFromSource()
    {
        Instance? instance = m_context.Project?.SourceDb.GetInstance(InstanceId);
        ISerializable? read = instance?.ReadObject();
        if (read == null)
        {
            return false;
        }

        m_object = read;
        _ = AssetForm.Scan(m_object, m_fields);
        m_undoBaseline.Clear();
        Snapshot(m_undoBaseline);
        Commands.Clear();
        ClearDirty();
        m_rebuild = true;
        return true;
    }

    /// Writes `value` to the row at `path` as the grid commits an edit.
    public void Edit(string path, Variant value)
    {
        PropertyBag.Commit commit = new PropertyBag.Commit
        {
            Path = path,
        };

        commit.Before.Add((m_bag != null) ? m_bag.GetValue(path, 0) : default);
        commit.After.Add(value);

        // As the grid's commit leaves it.
        m_bag?.SetValue(path, 0, value);
        Committed(commit);
    }

    /// Restores a snapshot, the undo and redo path; a no-op when the object already matches.
    public void ApplyBlob(IReadOnlyList<byte> blob)
    {
        ArgumentNullException.ThrowIfNull(blob);

        if (m_object == null)
        {
            return;
        }

        List<byte> current = [];
        Snapshot(current);
        if (SameBytes(current, blob))
        {
            return;
        }

        byte[] bytes = [.. blob];
        _ = ObjectSnapshot.Restore(m_object, bytes);
        m_undoBaseline.Clear();
        m_undoBaseline.AddRange(blob);

        List<AssetFormField> rescanned = [];
        _ = AssetForm.Scan(m_object, rescanned);
        if (AssetForm.ShapeEquals(m_fields, rescanned))
        {
            m_reshow = true;
        }
        else
        {
            m_rebuild = true;
        }

        m_fields.Clear();
        m_fields.AddRange(rescanned);
    }

    private static bool SameBytes(List<byte> a, IReadOnlyList<byte> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    /// A field's value as its row shows it.
    private static Variant ValueOf(AssetFormField field)
    {
        switch (field.Kind)
        {
            case AssetFormFieldKind.Text:
                return new Variant(field.TextValue);

            case AssetFormFieldKind.Guid:
                return new Variant(field.GuidText());

            case AssetFormFieldKind.Blob:
                return new Variant(string.Create(CultureInfo.InvariantCulture,
                    $"{field.BlobValue.Count} bytes"));

            default:
                break;
        }

        if (field.ScalarKind == ScalarKind.Bool)
        {
            return new Variant(field.IntValue != 0);
        }

        if ((field.ScalarKind == ScalarKind.Float32)
            || (field.ScalarKind == ScalarKind.Float64))
        {
            return new Variant(field.FloatValue);
        }

        return new Variant(field.IntValue);
    }

    private static PropertyKind KindOf(AssetFormField field)
    {
        switch (field.Kind)
        {
            case AssetFormFieldKind.Text:
            case AssetFormFieldKind.Blob:
                return PropertyKind.String;

            case AssetFormFieldKind.Guid:
                return PropertyKind.Reference;

            default:
                break;
        }

        if (field.ScalarKind == ScalarKind.Bool)
        {
            return PropertyKind.Bool;
        }

        if ((field.ScalarKind == ScalarKind.Float32)
            || (field.ScalarKind == ScalarKind.Float64))
        {
            return PropertyKind.Float;
        }

        return PropertyKind.Integer;
    }

    /// An integer row's range: its scalar's.
    private static void IntegerRange(ScalarKind kind, PropertyInfo info)
    {
        info.HasRange = true;
        switch (kind)
        {
            case ScalarKind.Int8:
                info.Min = -128.0;
                info.Max = 127.0;
                break;

            case ScalarKind.UInt8:
                info.Min = 0.0;
                info.Max = 255.0;
                break;

            case ScalarKind.Int16:
                info.Min = -32768.0;
                info.Max = 32767.0;
                break;

            case ScalarKind.UInt16:
                info.Min = 0.0;
                info.Max = 65535.0;
                break;

            case ScalarKind.Int32:
                info.Min = -2147483648.0;
                info.Max = 2147483647.0;
                break;

            case ScalarKind.UInt32:
                info.Min = 0.0;
                info.Max = 4294967295.0;
                break;

            case ScalarKind.UInt64:
                info.Min = 0.0;
                info.Max = 9007199254740992.0;
                break;

            default:
                info.Min = -9007199254740992.0;
                info.Max = 9007199254740992.0;
                break;
        }
    }

    /// The content's part with this id, as a T; null when it has none.
    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    /// The bag made anew from the fields, given to the grid.
    private void BuildBag()
    {
        PropertyBag bag = new PropertyBag();
        m_paths.Clear();

        // An array's fields under one group, by the outermost array's key, in the order the arrays
        // come; a group's path is its ordinal, so what is open survives a rebuild of the same
        // shape.
        List<string> groups = [];
        for (int i = 0; i < m_fields.Count; i++)
        {
            AssetFormField field = m_fields[i];
            if ((field.Kind == AssetFormFieldKind.ArrayCount)
                || (field.Category == AssetFormField.VersionsKey))
            {
                // Structural, not authorable.
                m_paths.Add(string.Empty);
                continue;
            }

            string parent = string.Empty;
            if (field.Category.Length != 0)
            {
                int group = groups.IndexOf(field.Category);
                bool made = group < 0;
                if (made)
                {
                    group = groups.Count;
                }

                parent = string.Create(CultureInfo.InvariantCulture, $"g{group}");
                if (made)
                {
                    groups.Add(field.Category);
                    PropertyInfo group_info = bag.Add(parent, PropertyKind.Group);
                    group_info.DisplayName = Toolkit.ReadablePropertyName(field.Category);
                    group_info.Description = field.Category;
                }
            }

            string path = Toolkit.JoinPropertyPath(parent,
                string.Create(CultureInfo.InvariantCulture, $"f{i}"));
            PropertyInfo info = bag.Add(path, KindOf(field), ValueOf(field));
            info.DisplayName = Toolkit.ReadablePropertyName(field.Label);

            // The key as it is saved.
            info.Description = field.Label;
            info.ReadOnly = !field.Editable;
            if (info.Kind == PropertyKind.Integer)
            {
                IntegerRange(field.ScalarKind, info);
            }

            m_paths.Add(path);
        }

        bag.SetOnCommit(Committed);
        if (m_grid != null)
        {
            m_grid.Source = bag;
        }

        m_bag = bag;
    }

    /// Each row's value from the fields, where it differs.
    private void ShowValues()
    {
        if (m_bag == null)
        {
            return;
        }

        for (int i = 0; i < System.Math.Min(m_fields.Count, m_paths.Count); i++)
        {
            if (m_paths[i].Length == 0)
            {
                continue;
            }

            Variant value = ValueOf(m_fields[i]);
            Variant shown = m_bag.GetValue(m_paths[i], 0);
            if ((shown.Kind != value.Kind) || (shown.Compare(value) != 0))
            {
                m_bag.SetValue(m_paths[i], 0, value);
            }
        }
    }

    private void Committed(PropertyBag.Commit commit)
    {
        int index = m_paths.IndexOf(commit.Path);
        if ((index < 0) || (index >= m_fields.Count) || (commit.After.Count == 0))
        {
            return;
        }

        Variant value = commit.After[0];
        AssetFormField patch = new AssetFormField();
        m_fields[index].CopyTo(patch);
        switch (patch.Kind)
        {
            case AssetFormFieldKind.Text:
                patch.TextValue = value.AsString;
                break;

            case AssetFormFieldKind.Guid:
                Guid parsed = Guid.Empty;
                if (value.AsString.Length != 0)
                {
                    if (!Guid.TryParse(value.AsString, out parsed))
                    {
                        // Not a guid: the row shows the old one again.
                        m_reshow = true;
                        return;
                    }
                }

                patch.GuidValue = parsed;
                break;

            case AssetFormFieldKind.Scalar:
                if (patch.ScalarKind == ScalarKind.Bool)
                {
                    patch.IntValue = value.AsBool ? 1 : 0;
                }
                else if ((patch.ScalarKind == ScalarKind.Float32)
                    || (patch.ScalarKind == ScalarKind.Float64))
                {
                    patch.FloatValue = value.AsFloat;
                }
                else
                {
                    patch.IntValue = value.AsInt;
                }

                break;

            default:
                // Blobs and counts are not edited.
                return;
        }

        ApplyFieldEdit(index, patch);
    }

    /// Patches one field with undo; re-scans, and builds the rows again only on a change of shape
    /// (on the next Refresh, never inside the grid's commit).
    private void ApplyFieldEdit(int index, AssetFormField newValue)
    {
        if (m_object == null)
        {
            return;
        }

        _ = AssetForm.ApplyField(m_object, m_fields, index, newValue);

        // The undo step, coalesced per field label and ordinal.
        string key = string.Create(CultureInfo.InvariantCulture, $"{newValue.Label}#{index}");
        List<byte> after = [];
        Snapshot(after);
        _ = Commands.Execute(new EditGenericCommand(this, key, m_undoBaseline, after));
        m_undoBaseline.Clear();
        m_undoBaseline.AddRange(after);

        // The re-scan: a conditional-branch shape change builds the rows again; a same-shape patch
        // shows the values again (the replay may have narrowed one, a uint8 past 255).
        List<AssetFormField> rescanned = [];
        _ = AssetForm.Scan(m_object, rescanned);
        bool sameShape = AssetForm.ShapeEquals(m_fields, rescanned);
        m_fields.Clear();
        m_fields.AddRange(rescanned);
        if (sameShape)
        {
            m_reshow = true;
        }
        else
        {
            m_rebuild = true;
        }
    }

    private void Snapshot(List<byte> outBlob)
    {
        outBlob.Clear();
        if (m_object != null)
        {
            ObjectSnapshot.Take(m_object, outBlob);
        }
    }
}
