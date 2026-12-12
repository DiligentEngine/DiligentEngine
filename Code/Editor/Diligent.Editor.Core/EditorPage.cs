using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;

namespace Diligent.Editor.Core;

/// One open document: a dock tab with its OWN command stack, the per page undo, dirty tracking, and
/// Save. This is the HEADLESS half; concrete pages live in the UI modules and add their widget tree
/// on top.
///
/// Pages come from an IEditorPageFactory, dispatched by the instance's primary object type with
/// nearest type matching along the base chain, through EditorPageRegistry.
public abstract class EditorPage
{
    /// Changed without a step in the history.
    private bool m_markedDirty;

    /// Where its asset's record lived when its file went outside the editor, and its stored type;
    /// null while the asset is there.
    private string? m_deletedPath;
    private string? m_deletedTypeName;

    /// The tab title, typically the instance name.
    public abstract string Title { get; }

    public EditorCommandStack Commands { get; } = new EditorCommandStack();

    /// Unsaved: the history has left the point last saved, or the page changed without a step
    /// (MarkDirty).
    public bool IsDirty => m_markedDirty || !Commands.IsAtSaved;

    /// The page's changes or work besides unsaved: what the close and the exit ask about.
    public bool HasUnsavedWork => IsDirty || HasUnsavedBesides;

    /// Whether the page holds unsaved work besides its asset.
    public bool HasUnsavedBesides
    {
        get
        {
            List<string> besides = [];
            ListUnsavedBesides(besides);
            return besides.Count > 0;
        }
    }

    /// Its asset's file went outside the editor and has not been written back.
    public bool IsAssetDeleted => m_deletedPath != null;

    /// Where its asset's record lived ("group/name") while IsAssetDeleted; empty otherwise.
    public string DeletedRecordPath => m_deletedPath ?? string.Empty;

    /// Its asset's stored type while IsAssetDeleted; empty otherwise.
    public string DeletedTypeName => m_deletedTypeName ?? string.Empty;

    /// The registry key of the factory that made this page (EditorPageRegistry.Register); 0 for a
    /// page made without one.
    public ulong FactoryKey { get; internal set; }

    /// The source database instance this page edits, Empty for an instance less page.
    public Guid InstanceId { get; set; }

    /// Persists the edited objects back to the source database, clearing dirty on success.
    public abstract Result Save();

    /// The page changed without a step in its history.
    public void MarkDirty() => m_markedDirty = true;

    /// What the page shows is what its file holds (after a save or a load).
    public void ClearDirty()
    {
        m_markedDirty = false;
        Commands.MarkSaved();
    }

    /// Puts the page back to what its file holds (the toolbar's Discard Changes): the history goes
    /// back to the point last saved, or, when it no longer holds that point or the page changed
    /// without a step, the page reads its file again (ReloadFromSource). The history is dropped
    /// after. False, with the edits kept, when neither can be done: the history is locked (a scene
    /// page stops Simulate first), or the page cannot read its file.
    public virtual bool DiscardChanges()
    {
        if (Commands.IsLocked)
        {
            return false;
        }

        if ((m_markedDirty || !Commands.ReturnToSaved()) && !ReloadFromSource())
        {
            return false;
        }

        Commands.Clear();
        ClearDirty();
        return true;
    }

    /// Reads the page's file again and shows it, dropping the history. False, with nothing changed,
    /// when the page has no file or it does not read.
    public virtual bool ReloadFromSource() => false;

    /// Unsaved work the page holds that is not its asset (a clip its animation panel edits, with a
    /// history and a Save of its own; any panel of its like): each named for the prompts ("The clip
    /// 'Bounce'"), none when all is saved. The page's unsaved mark never covers it; closing the
    /// page and leaving the editor name each beside the page's own changes.
    public virtual void ListUnsavedBesides(List<string> outNames)
    {
    }

    /// Saves all of that work; what the saves said (the first that failed).
    public virtual Result SaveBesides() => Result.Ok;

    /// The asset this page edits changed OUTSIDE the page: an apply to prefab, a re-import. A page
    /// that caches loaded content overrides to refresh itself.
    public virtual void OnAssetExternallyModified()
    {
    }

    /// Its asset's file went outside the editor (a pull, another tool) and the source database let
    /// its record go (EditorContext.NotifyAssetDeleted): the page stays open with what it shows,
    /// marked unsaved, and saving it (EditorContext.SavePage) writes the file back. A page with more
    /// to say of it overrides.
    public virtual void OnAssetDeleted()
    {
    }

    /// Rebinds the page to a DIFFERENT source instance, Save As: the caller created it and calls
    /// Save next, so the page's current content lands there. A page caching the asset's name
    /// overrides, calling the base, to refresh it.
    public virtual void OnSavedAs(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        InstanceId = instance.Id;

        // It edits an asset that is there now.
        ForgetAssetDeleted();
    }

    internal void NoteAssetDeleted(string recordPath, string typeName)
    {
        m_deletedPath = recordPath;
        m_deletedTypeName = typeName;
    }

    /// The asset is back (written again, or returned on disk).
    internal void ForgetAssetDeleted()
    {
        m_deletedPath = null;
        m_deletedTypeName = null;
    }
}

/// The page factories, with nearest type dispatch: the factory whose PrimaryType is closest along
/// the asset type's base chain wins, so a generic form page registered on the Asset base serves
/// everything a bespoke page does not claim.
///
/// RESOLVING A TYPE BY NAME IS THE FRAMEWORK'S JOB HERE. The Beef walked `Type.Types`, its whole
/// type table, and skipped the kinds whose `GetFullName` would fatal; C# asks each loaded assembly
/// for the name, which is what `Type.GetType` over the load context does, and remembers the answer
/// as the Beef did.
public sealed class EditorPageRegistry
{
    private readonly List<Entry> m_factories = [];

    /// A content instance names its type by full name; the search that resolves one is remembered.
    private readonly Dictionary<string, Type?> m_typesByName = [];

    private ulong m_nextKey = 1;

    public int Count => m_factories.Count;

    /// The type for a full name, or null, by a search of the loaded assemblies; not remembered
    /// (ResolveType and EditorIcons.ForTypeName remember what it finds).
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Finds an asset type by the name a content instance carries; see open question 6.")]
    public static Type? FindTypeByFullName(string typeFullName)
    {
        ArgumentNullException.ThrowIfNull(typeFullName);
        foreach (System.Reflection.Assembly assembly
            in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type? found = assembly.GetType(typeFullName, false);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// Answers the factory's key for Unregister; a factory with no primary type is dropped and
    /// answers 0. A plugin keeps the key and removes its factory as it unloads.
    public ulong Register(IEditorPageFactory factory)
    {
        if (factory?.PrimaryType == null)
        {
            return 0;
        }

        ulong key = m_nextKey++;
        m_factories.Add(new Entry(key, factory));
        return key;
    }

    /// Removes the factory `key`; false when there is none. The pages it made stay open: the
    /// context closes them first (EditorContext.RemovePageFactory).
    public bool Unregister(ulong key)
    {
        for (int i = 0; i < m_factories.Count; i++)
        {
            if (m_factories[i].Key == key)
            {
                m_factories.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    public IEditorPageFactory? FindFactory(Type type) => FindEntry(type)?.Factory;

    /// The key of the factory FindFactory answers for `type`; 0 for none.
    public ulong FindFactoryKey(Type type) => FindEntry(type)?.Key ?? 0;

    /// By the full type name a content instance carries.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Finds an asset type by the name a content instance carries; see open question 6.")]
    public IEditorPageFactory? FindFactory(string typeFullName)
    {
        Type? type = ResolveType(typeFullName);
        return (type != null) ? FindFactory(type) : null;
    }

    /// By the full type name a content instance carries; 0 for none.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Finds an asset type by the name a content instance carries; see open question 6.")]
    public ulong FindFactoryKey(string typeFullName)
    {
        Type? type = ResolveType(typeFullName);
        return (type != null) ? FindFactoryKey(type) : 0;
    }

    /// The type for a full name, or null; searched once and remembered.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Finds an asset type by the name a content instance carries; see open question 6.")]
    public Type? ResolveType(string typeFullName)
    {
        if (m_typesByName.TryGetValue(typeFullName, out Type? known))
        {
            return known;
        }

        Type? found = FindTypeByFullName(typeFullName);
        m_typesByName[typeFullName] = found;
        return found;
    }

    private Entry? FindEntry(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        Entry? best = null;
        int bestDistance = 0;
        foreach (Entry entry in m_factories)
        {
            int distance = 0;
            for (Type? t = type; t != null; t = t.BaseType, distance++)
            {
                if (t == entry.Factory.PrimaryType)
                {
                    if ((best == null) || (distance < bestDistance))
                    {
                        best = entry;
                        bestDistance = distance;
                    }

                    break;
                }
            }
        }

        return best;
    }

    private sealed class Entry
    {
        public Entry(ulong key, IEditorPageFactory factory)
        {
            Key = key;
            Factory = factory;
        }

        public ulong Key { get; }

        public IEditorPageFactory Factory { get; }
    }
}
