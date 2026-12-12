using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.VFS;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App;

/// Per-project editor-state persistence, unified on the structured settings store: one file,
/// &lt;project&gt;/Editor/editor.project.settings.xml, holding typed, versioned sections: the dock's
/// layout, the favourites, the open pages, the asset browser view mode. Other modules add their own
/// sections to the same store through EditorContext.ProjectEditorSettings; their types must be
/// registered before the app loads it.
public static class ProjectEditorSettings
{
    /// The one per-project editor-state file, hand-editable XML like every settings store.
    public const string FileName = "editor.project.settings.xml";

    /// The dock's layout into the store, a copy: the dock goes on changing without it.
    public static void CaptureDockLayout(DockController dock, SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(dock);
        ArgumentNullException.ThrowIfNull(store);
        EditorDockLayoutSettings section = store.Section<EditorDockLayoutSettings>();
        section.Document.Layout.Set(dock.Layout);
        section.Captured = true;
        store.MarkChanged<EditorDockLayoutSettings>();
    }

    /// The store's layout into the dock: its registered panels placed where the layout says, the
    /// rest at their defaults. NotFound when none was captured (the caller keeps its default
    /// layout); InvalidArgument when the dock refuses it (a layout that breaks the dock's rules, a
    /// file edited by hand), said in the log, the dock as it was.
    public static Result ApplyDockLayout(DockController dock, SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(dock);
        ArgumentNullException.ThrowIfNull(store);
        EditorDockLayoutSettings? section = store.Find<EditorDockLayoutSettings>();
        if ((section == null) || !section.Captured)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        DockOutcome outcome = dock.Adopt(section.Document.Layout);
        if (!outcome.Ok)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: the saved dock layout was refused ({outcome.Refused}); the default stands");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        return Result.Ok;
    }

    /// The panels a restored layout names that nothing provides once the project's pages have
    /// reopened (a Game tab, which no project reopens; a page whose asset is gone) let go, docked
    /// or closed, so the dock shows no placeholder for them: as the old dock did, which skipped a
    /// saved panel it had none for.
    public static void ForgetUnprovidedPanels(DockController dock)
    {
        ArgumentNullException.ThrowIfNull(dock);
        DockLayout layout = new DockLayout();
        layout.Set(dock.Layout);
        List<string> gone = [];
        foreach (DockNode node in layout.Nodes)
        {
            if (!node.IsStack)
            {
                continue;
            }

            foreach (string panel in node.Panels)
            {
                if (dock.Describe(panel) == null)
                {
                    gone.Add(panel);
                }
            }
        }

        foreach (string panel in gone)
        {
            _ = layout.Close(panel);
        }

        foreach (DockHidden hidden in layout.Hidden)
        {
            if (dock.Describe(hidden.Panel) == null)
            {
                gone.Add(hidden.Panel);
            }
        }

        if (gone.Count == 0)
        {
            return;
        }

        foreach (string panel in gone)
        {
            _ = layout.Forget(panel);
        }

        _ = dock.Adopt(layout);
    }

    public static void CaptureFavorites(EditorContext context, SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(store);
        EditorFavoritesSettings section = store.Section<EditorFavoritesSettings>();
        section.Favorites.Clear();
        section.Favorites.AddRange(context.Favorites);
        store.MarkChanged<EditorFavoritesSettings>();
    }

    public static void ApplyFavorites(EditorContext context, SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(store);
        EditorFavoritesSettings? section = store.Find<EditorFavoritesSettings>();
        if (section != null)
        {
            context.SetFavorites(section.Favorites);
        }
    }

    public static void CaptureOpenPages(SettingsStore store, ReadOnlySpan<Guid> pages,
        Guid activePage)
    {
        ArgumentNullException.ThrowIfNull(store);
        EditorOpenPagesSettings section = store.Section<EditorOpenPagesSettings>();
        section.Pages.Clear();
        foreach (Guid page in pages)
        {
            section.Pages.Add(page);
        }

        section.Active = activePage;
        store.MarkChanged<EditorOpenPagesSettings>();
    }

    /// NotFound when no page set was ever saved: a first launch, the caller opens the default
    /// document.
    public static Result ApplyOpenPages(SettingsStore store, List<Guid> outPages,
        out Guid outActivePage)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(outPages);
        outActivePage = Guid.Empty;
        EditorOpenPagesSettings? section = store.Find<EditorOpenPagesSettings>();
        if (section == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        outPages.Clear();
        outPages.AddRange(section.Pages);
        outActivePage = section.Active;
        return Result.Ok;
    }

    /// Loads the per-project store from &lt;directory&gt;/editor.project.settings.xml. NotFound when
    /// absent (a fresh project): the store stays empty and every section reads as its defaults.
    /// Section types must be registered first.
    public static Result Load(SettingsStore store, string directory)
    {
        NativeFileSystem root = new NativeFileSystem(directory);
        return EditorSettingsStore.Load(root, store, FileName);
    }

    /// Persists the per-project store.
    public static Result Save(SettingsStore store, string directory)
    {
        NativeFileSystem root = new NativeFileSystem(directory);
        return EditorSettingsStore.Save(root, store, FileName);
    }
}
