using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Pipeline.Importer;

namespace Diligent.Editor.Core;

// What the import window shows of a file before it is imported. A domain registers a preview factory
// for the asset types it imports, as it registers pages; the window asks for the one nearest the
// type the file's importer lists it by (IFileImporter.ListedTypeName), and shows its view with its
// facts under it. A type with no preview shows its facts alone. A preview reads the source file
// itself (nothing has been imported yet), off the main thread as a task on the editor's TaskPool, so
// a drop of large files never holds the window: it shows that it is reading, then its result; a
// preview that goes cancels its task, so its completion never runs after.

/// One file's preview, made for the window and dropped when another file is chosen.
public interface IImportPreview
{
    /// What the preview pane shows.
    Node View { get; }

    /// The line under it, a fact each ("2048 x 2048", "RGBA, 8-bit"); empty while it reads and when
    /// the file did not read.
    IReadOnlyList<string> Facts { get; }

    /// Set by the window: called when the preview's facts change (its read arrived); null clears it.
    ///
    /// System.Action IN FULL: this module imports the GUI, which declares an Action of its own.
    void SetOnChanged(System.Action? onChanged);

    /// Called by the window when the file's settings changed, for a preview that shows them.
    void OnSettingsChanged()
    {
    }

    /// Called by the window before it imports or chooses another importer: stop what reads the
    /// file's prepared payload and wait for it, since the import may change that payload (a model's
    /// scale is applied to the model the importer read) and another importer drops it. A preview that
    /// reads none has nothing to stop.
    void StopReading()
    {
    }
}

/// What a preview implements when it can show one part of its file alone (the import window's tree):
/// the window asks for it when a part is selected in the tree, and for the whole file again when the
/// file is.
public interface IImportPartPreview
{
    /// Shows `part` (an entry of the file's plan) in place of the whole file; false when it cannot
    /// show that part, the whole file then staying in view.
    bool ShowPart(ImportPlanEntry part);

    /// Shows the whole file again.
    void ShowWhole();

    /// A view of `part` for its details in the window (a skeleton's bones in a tree); null when it
    /// has none (or not yet: the window asks again when the preview's facts change).
    Node? PartView(ImportPlanEntry part) => null;
}

/// The file a preview is made for: its path, its settings (null when its importer has none), and
/// what its importer read of it on a worker (null when it reads nothing ahead, or has not yet),
/// which a preview may show rather than read the file again. The path and the settings stay alive as
/// long as the preview, the read at least through Create.
public readonly struct ImportPreviewSource
{
    public ImportPreviewSource(string path, ImportOptions? options = null, object? prepared = null)
    {
        Path = path;
        Options = options;
        Prepared = prepared;
    }

    public string Path { get; }

    public ImportOptions? Options { get; }

    public object? Prepared { get; }
}

/// Makes previews of the files an importer lists by one asset type (and, by nearest type dispatch,
/// its subclasses, unless a nearer factory is registered).
public interface IImportPreviewFactory
{
    Type AssetType { get; }

    /// A preview of `file`, any read it needs submitted to `tasks` (it outlives the preview); null
    /// when it shows nothing of it.
    IImportPreview? Create(ImportPreviewSource file, TaskPool tasks);
}

/// The import previews, by asset type: the factory nearest along a type's base chain wins, as the
/// page factories' does.
public sealed class ImportPreviewRegistry
{
    private readonly List<IImportPreviewFactory> m_factories = [];

    /// FindByName's types by full name, remembered; null is a name no type has.
    private readonly Dictionary<string, Type?> m_typesByName =
        new Dictionary<string, Type?>(StringComparer.Ordinal);

    public int Count => m_factories.Count;

    /// A factory with no asset type is dropped.
    public void Register(IImportPreviewFactory factory)
    {
        if (factory?.AssetType == null)
        {
            return;
        }

        m_factories.Add(factory);
    }

    /// Removes the previews registered for `type` (the plugin that owns it unloading), so the type
    /// falls back to its nearest base's again; a preview already made keeps what it read.
    public void Remove(Type type)
    {
        for (int i = m_factories.Count - 1; i >= 0; i--)
        {
            if (m_factories[i].AssetType == type)
            {
                m_factories.RemoveAt(i);
            }
        }
    }

    /// The factory for `type`'s nearest registered type along its base chain; null when none.
    public IImportPreviewFactory? Find(Type type)
    {
        for (Type? t = type; t != null; t = t.BaseType)
        {
            foreach (IImportPreviewFactory factory in m_factories)
            {
                if (factory.AssetType == t)
                {
                    return factory;
                }
            }
        }

        return null;
    }

    /// Find for the type of FULL name `typeFullName`, as an importer names the type it lists a file
    /// by; null when no type has the name.
    [RequiresUnreferencedCode(
        "Finds an asset type by the name an importer gives; see open question 6.")]
    public IImportPreviewFactory? FindByName(string typeFullName)
    {
        if (string.IsNullOrEmpty(typeFullName))
        {
            return null;
        }

        if (!m_typesByName.TryGetValue(typeFullName, out Type? type))
        {
            type = EditorPageRegistry.FindTypeByFullName(typeFullName);
            m_typesByName[typeFullName] = type;
        }

        return (type != null) ? Find(type) : null;
    }
}
