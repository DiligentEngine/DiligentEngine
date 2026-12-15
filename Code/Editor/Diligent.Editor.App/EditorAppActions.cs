using System;
using System.Globalization;
using Diligent.Editor.Core;

namespace Diligent.Editor.App;

/// What File's actions run. One hook left null keeps its action out.
public sealed class FileActions
{
    /// Where Save Layout says it is done. Borrowed; null says nothing.
    public EditorContext? Context;

    /// Saves the subject page (never null: the action is off without one).
    public System.Action<EditorPage>? Save { get; set; }

    /// Saves the subject page as a new source asset.
    public System.Action<EditorPage>? SaveAs { get; set; }

    /// Captures the panel layout and the open pages and writes them.
    public System.Action? SaveLayout { get; set; }

    /// Only when the manager launched the editor: one opened from the command line keeps its
    /// single-project lifecycle, Exit being the way out.
    public System.Action? CloseProject { get; set; }

    /// Asks the user about unsaved pages, then exits.
    public System.Action? Exit { get; set; }
}

/// What Edit's actions run (undo, redo and discard work on the subject page itself).
public sealed class EditActions
{
    /// Discard Changes goes through it (EditorContext.DiscardPage, which drops the page's live
    /// asset edits too, and the user is told when it could not); null discards on the page alone.
    public EditorContext? Context;

    /// Opens the per-user preferences dialog.
    public System.Action? Preferences { get; set; }

    /// Opens the export templates manager.
    public System.Action? ExportTemplates { get; set; }
}

/// What Project's actions run; most need a project open in Context.
public sealed class ProjectActions
{
    /// Whether a project is open, and the resources Report Resource Memory reports. Borrowed; null
    /// is never a project, and the report then says no resource manager.
    public EditorContext? Context;

    /// Opens the project settings dialog.
    public System.Action? Settings { get; set; }

    /// Opens the export presets panel.
    public System.Action? ExportPresets { get; set; }

    /// Opens the project's Code folder where the Code Editor preference says.
    public System.Action? OpenCodeFolder { get; set; }

    /// Asks which parts of the game's package to scaffold, then scaffolds them.
    public System.Action? AddNativeCode { get; set; }

    /// Builds the project's own editor and player, its packages linked in, on the build lane.
    public System.Action? BuildProject { get; set; }

    /// Opens the project in its own build's editor, and this editor exits.
    public System.Action? OpenWithThisBuild { get; set; }

    /// Builds the project's own code again and reloads it in this editor.
    public System.Action? ReloadCode { get; set; }
}

/// What Game's actions run; they need a project open in Context.
public sealed class GameActions
{
    /// Borrowed; null is never a project.
    public EditorContext? Context;

    /// Plays in the primary Game page.
    public System.Action? Play { get; set; }

    /// Plays in a fresh Game page.
    public System.Action? PlayNewInstance { get; set; }

    /// Shows play in editor's saves folder in the file manager.
    public System.Action? OpenSaves { get; set; }

    /// Asks, then deletes play in editor's saves: a new game.
    public System.Action? ClearSaves { get; set; }
}

/// What View's actions run.
public sealed class ViewActions
{
    /// Where Reset Layout says it is done. Borrowed; null says nothing.
    public EditorContext? Context;

    /// Puts the panels back in the default layout.
    public System.Action? ResetLayout { get; set; }

    /// Brings the Assets panel back, or to the front.
    public System.Action? Assets { get; set; }

    /// Brings the Console panel back, or to the front.
    public System.Action? Console { get; set; }

    /// Likewise the MCP panel.
    public System.Action? Mcp { get; set; }

    /// Shows the Profiler page.
    public System.Action? Profiler { get; set; }

    /// Whether the profiler is recording: Profiler Record's checked state; null is never.
    public Func<bool>? ProfilerRecording { get; set; }

    /// Shows the Profiler page and starts or stops its recording.
    public System.Action? ProfilerRecord { get; set; }

    /// Writes the main window to a PNG under &lt;user-data&gt;/screenshots.
    public System.Action? Screenshot { get; set; }

    /// Opens the command palette over the registry.
    public System.Action? CommandPalette { get; set; }
}

/// What Help's actions run.
public sealed class HelpActions
{
    /// Shows the editor's version.
    public System.Action? About { get; set; }
}

/// The editor-wide actions (File, Edit, Project, Build, Game, View, Help), out of the application:
/// one registration per menu, each declaration as the menu bar, the shortcuts, the palette and the
/// MCP bridge read it. Called in menu order, before the domains register theirs: the bar lists menus
/// in the order their names first appear. An action runs what the application gives it; one it gives
/// nothing for (a dialog not on the GUI yet) is left out until it is, so a surface never offers what
/// cannot run. What the context itself reaches (the cook, the resources) the actions call directly.
public static class EditorAppActions
{
    /// File's actions.
    public static void RegisterFileActions(EditorActionRegistry actions, FileActions run)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(run);
        EditorContext? context = run.Context;
        if (run.Save != null)
        {
            System.Action<EditorPage> save = run.Save;
            actions.Register(new EditorActionDeclaration("file.save", "Save",
                "Save the active page to its source asset", "File/Save", 100)
            {
                Enabled = static page => (page != null) && page.IsDirty,
                Shortcut = EditorShortcut.Of("ctrl-s"),
                Execute = page => save(page!),
            });
        }

        if (run.SaveAs != null)
        {
            System.Action<EditorPage> saveAs = run.SaveAs;
            actions.Register(new EditorActionDeclaration("file.saveAs", "Save As...",
                "Save the active page as a new source asset", "File/Save As...", 101)
            {
                Enabled = static page => page != null,
                Execute = page => saveAs(page!),
            });
        }

        if (run.SaveLayout != null)
        {
            System.Action saveLayout = run.SaveLayout;
            actions.Register(new EditorActionDeclaration("file.saveLayout", "Save Layout",
                "Save the panel layout as the default for this editor", "File/Save Layout", 200)
            {
                Execute = page =>
                {
                    saveLayout();
                    context?.SetStatus("Layout saved.");
                },
            });
        }

        Add(actions, new EditorActionDeclaration("file.closeProject", "Close Project",
            "Close the project and return to the project manager", "File/Close Project", 300),
            run.CloseProject);
        Add(actions, new EditorActionDeclaration("file.exit", "Exit", "Exit the editor",
            "File/Exit", 301), run.Exit);
    }

    /// Edit's actions, the playback actions among them (the pages' transports, kept off the bar).
    public static void RegisterEditActions(EditorActionRegistry actions, EditActions run)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(run);
        actions.Register(new EditorActionDeclaration("edit.undo", "Undo",
            "Undo the active page's last edit", "Edit/Undo", 100)
        {
            Enabled = static page => (page != null) && page.Commands.CanUndo,
            Shortcut = EditorShortcut.Of("ctrl-z"),
            Execute = static page => page!.Commands.Undo(),
        });

        actions.Register(new EditorActionDeclaration("edit.redo", "Redo",
            "Redo the active page's last undone edit", "Edit/Redo", 101)
        {
            Enabled = static page => (page != null) && page.Commands.CanRedo,
            Shortcut = EditorShortcut.Of("ctrl-shift-z"),
            AlternateShortcut = EditorShortcut.Of("ctrl-y"),
            Execute = static page => page!.Commands.Redo(),
        });

        EditorContext? context = run.Context;
        actions.Register(new EditorActionDeclaration("page.discardChanges", "Discard Changes",
            "Revert the page's unsaved edits")
        {
            Enabled = static page => (page != null) && page.IsDirty,
            Execute = page =>
            {
                if (context == null)
                {
                    _ = page!.DiscardChanges();
                }
                else if (!context.DiscardPage(page!))
                {
                    context.Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                        $"'{page!.Title}' could not go back to its last save: its file did not read (see Console). Its changes are kept."));
                }
            },
        });

        PlaybackActions.Register(actions);

        // Per-user, not per-document: the conventional Edit home.
        Add(actions, new EditorActionDeclaration("edit.preferences", "Preferences...",
            "Open the per-user editor preferences", "Edit/Preferences...", 200),
            run.Preferences);

        // The templates are the editor's, shared by every project: beside Preferences.
        Add(actions, new EditorActionDeclaration("edit.exportTemplates", "Export Templates...",
            "Manage the export templates this editor exports with", "Edit/Export Templates...",
            201), run.ExportTemplates);
    }

    /// Project's actions. Report Resource Memory is always there: it reads the context's resources,
    /// which the session sets while a project is open.
    public static void RegisterProjectActions(EditorActionRegistry actions, ProjectActions run)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(run);
        EditorContext? context = run.Context;
        Add(actions, NeedsProject(context, new EditorActionDeclaration("project.settings",
            "Project Settings...", "Open the project settings", "Project/Project Settings...",
            100)), run.Settings);

        EditorActionDeclaration codeFolder = NeedsProject(context,
            new EditorActionDeclaration("project.openCodeFolder", "Open Code Folder",
                "Open the project's Code folder in the outside code editor chosen in Preferences, else in the system's file manager",
                "Project/Open Code Folder", 150));
        codeFolder.ReadOnly = true;
        Add(actions, codeFolder, run.OpenCodeFolder);

        Add(actions, NeedsProject(context, new EditorActionDeclaration("project.addNativeCode",
            "Add Native Code...",
            "Scaffold the game's native code, a plugin package under Plugins/",
            "Project/Add Native Code...", 200)), run.AddNativeCode);
        Add(actions, NeedsProject(context, new EditorActionDeclaration("project.build",
            "Build Project",
            "Build the project's own editor and player, its packages linked in. It starts the build and returns; the build takes minutes and logs 'Build Project: built' when it finishes. Open With This Build then runs it",
            "Project/Build Project", 201)), run.BuildProject);
        Add(actions, NeedsProject(context, new EditorActionDeclaration("project.reloadCode",
            "Build and Reload Code",
            "Build the project's own code and reload it in this editor: its behaviours and its own plugin packages. It starts the build and returns; the editor logs 'the project's code reloaded' when the new code is in, and keeps the last code that built when the build fails",
            "Project/Build and Reload Code", 199)), run.ReloadCode);
        Add(actions, NeedsProject(context, new EditorActionDeclaration("project.openWithBuild",
            "Open With This Build", "Open the project in its own build's editor, closing this one",
            "Project/Open With This Build", 202)), run.OpenWithThisBuild);
        Add(actions, NeedsProject(context, new EditorActionDeclaration("project.export",
            "Export...", "Open the export presets panel", "Project/Export...", 300)),
            run.ExportPresets);

        // What is resident, from the log: counts by product type, unreferenced being the
        // cache-only purge candidates.
        actions.Register(new EditorActionDeclaration("project.reportResourceMemory",
            "Report Resource Memory",
            "Log the resident resources by type (unreferenced = purge candidates)",
            "Project/Report Resource Memory", 400)
        {
            ReadOnly = true,
            Execute = page => EditorExport.ReportResourceMemory(context?.Resources),
        });
    }

    /// Build's actions, cooks through the context's cook request (the session wires it to the cook
    /// service while a project is open); they need a project open. Left out with no context.
    /// `cookPage` and `rebuildPage` cook the page's asset and what it needs (rebuild: again, whether
    /// changed or not), its unsaved changes saved first so the cook reads them; `reimportPage` opens
    /// the import window on the page's asset's file, with the settings it was imported with; each is
    /// left out when null.
    public static void RegisterBuildActions(EditorActionRegistry actions, EditorContext? context,
        System.Action<EditorPage>? cookPage = null,
        System.Action<EditorPage>? rebuildPage = null,
        System.Action<EditorPage>? reimportPage = null)
    {
        ArgumentNullException.ThrowIfNull(actions);
        if (context == null)
        {
            return;
        }

        EditorActionDeclaration cookAll = NeedsProject(context,
            new EditorActionDeclaration("build.cookAll", "Cook All",
                "Cook the dirty assets into the cooked database", "Build/Cook All", 100));
        cookAll.Execute = page => context.RequestCook();
        actions.Register(cookAll);

        EditorActionDeclaration rebuildAll = NeedsProject(context,
            new EditorActionDeclaration("build.rebuildAll", "Rebuild All",
                "Cook every asset again", "Build/Rebuild All", 101));
        rebuildAll.Execute = page => context.RequestCook(true);
        actions.Register(rebuildAll);

        // An asset page's: on its bar, and in Build's menu over the active page. Where the old
        // collision page had its own Cook now, every asset page has these.
        AddPageCook(actions, context, new EditorActionDeclaration("build.cookPage",
            "Cook This Asset", "Save the page's changes, then cook its asset and what it needs",
            "Build/Cook This Asset", 200), cookPage);
        AddPageCook(actions, context, new EditorActionDeclaration("build.rebuildPage",
            "Rebuild This Asset",
            "Save the page's changes, then cook its asset and what it needs again, changed or not",
            "Build/Rebuild This Asset", 201), rebuildPage);
        AddPageCook(actions, context, new EditorActionDeclaration("build.reimportPage",
            "Reimport...",
            "Import the asset's file again, in the import window, with the settings it was imported with",
            "Build/Reimport...", 202), reimportPage);
    }

    /// Game's actions.
    public static void RegisterGameActions(EditorActionRegistry actions, GameActions run)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(run);
        EditorContext? context = run.Context;
        Add(actions, NeedsProject(context, new EditorActionDeclaration("game.play", "Play",
            "Play the project in the Game page", "Game/Play", 100)), run.Play);
        Add(actions, NeedsProject(context, new EditorActionDeclaration("game.playNewInstance",
            "Play New Instance", "Play the project in a fresh Game page",
            "Game/Play New Instance", 101)), run.PlayNewInstance);
        Add(actions, NeedsProject(context, new EditorActionDeclaration("game.openSaves",
            "Open Saves Folder",
            "Show play in editor's saves (the global store and the slots) in the file manager",
            "Game/Open Saves Folder", 200)), run.OpenSaves);
        Add(actions, NeedsProject(context, new EditorActionDeclaration("game.clearSaves",
            "Clear Saves...",
            "Delete play in editor's saves, so the next play starts a new game",
            "Game/Clear Saves...", 201)), run.ClearSaves);
    }

    /// View's actions.
    public static void RegisterViewActions(EditorActionRegistry actions, ViewActions run)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(run);
        EditorContext? context = run.Context;
        if (run.ResetLayout != null)
        {
            System.Action resetLayout = run.ResetLayout;
            actions.Register(new EditorActionDeclaration("view.resetLayout", "Reset Layout",
                "Reset the panel layout to the default", "View/Reset Layout", 100)
            {
                Execute = page =>
                {
                    resetLayout();
                    context?.SetStatus("Layout reset to default.");
                },
            });
        }

        // The closable panels, each shown again where it belongs (or brought to the front) without
        // undoing the rest of the layout, as Reset Layout would. The Project panel cannot be closed.
        EditorActionDeclaration assets = new EditorActionDeclaration("view.assets", "Assets",
            "Show the Assets panel", "View/Assets", 150)
        {
            // Shows a panel; nothing in the project changes.
            ReadOnly = true,
        };
        Add(actions, assets, run.Assets);

        EditorActionDeclaration console = new EditorActionDeclaration("view.console", "Console",
            "Show the Console panel", "View/Console", 160)
        {
            ReadOnly = true,
        };
        Add(actions, console, run.Console);

        EditorActionDeclaration mcp = new EditorActionDeclaration("view.mcp", "MCP",
            "Show the MCP panel: start or stop the host, see what agents did", "View/MCP", 170)
        {
            ReadOnly = true,
        };
        Add(actions, mcp, run.Mcp);

        EditorActionDeclaration profiler = new EditorActionDeclaration("view.profiler",
            "Profiler",
            "Show the Profiler page: record the editor process, open a player's capture",
            "View/Profiler", 210)
        {
            ReadOnly = true,
        };
        Add(actions, profiler, run.Profiler);

        if (run.ProfilerRecord != null)
        {
            Func<bool>? recording = run.ProfilerRecording;
            EditorActionDeclaration record = new EditorActionDeclaration("profiler.record",
                "Profiler Record",
                "Record the editor process in the Profiler page (every page, preview and Play-in-editor run), or stop",
                "View/Profiler Record", 211)
            {
                Kind = EditorActionKind.Toggle,

                // The profiler's state, not the project's.
                ReadOnly = true,
                Checked = page => (recording != null) && recording(),
            };
            Add(actions, record, run.ProfilerRecord);
        }

        EditorActionDeclaration screenshot = new EditorActionDeclaration("view.screenshot",
            "Screenshot Editor",
            "Write the editor's main window, as it looks now, to a PNG under <user-data>/screenshots",
            "View/Screenshot Editor", 300)
        {
            Shortcut = EditorShortcut.Of("f12"),

            // A file outside the project; nothing in it changes.
            ReadOnly = true,
        };
        Add(actions, screenshot, run.Screenshot);

        EditorActionDeclaration palette = new EditorActionDeclaration("view.commandPalette",
            "Command Palette...", "Every action by name: type to filter, Enter runs it",
            "View/Command Palette...", 200)
        {
            Shortcut = EditorShortcut.Of("ctrl-shift-p"),

            // The palette changes nothing itself.
            ReadOnly = true,
        };
        Add(actions, palette, run.CommandPalette);
    }

    /// Help's actions.
    public static void RegisterHelpActions(EditorActionRegistry actions, HelpActions run)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(run);
        EditorActionDeclaration about = new EditorActionDeclaration("help.about", "About",
            "The editor's version", "Help/About", 100)
        {
            ReadOnly = true,
        };
        Add(actions, about, run.About);
    }

    /// Registers `d` running `run`; with no hook, `d` is left out.
    private static void Add(EditorActionRegistry actions, EditorActionDeclaration d,
        System.Action? run)
    {
        if (run == null)
        {
            return;
        }

        d.Execute = page => run();
        actions.Register(d);
    }

    /// Enabled while `context` has a project open.
    private static EditorActionDeclaration NeedsProject(EditorContext? context,
        EditorActionDeclaration d)
    {
        d.Enabled = page => (context != null) && (context.Project != null);
        return d;
    }

    /// Registers `d` running `cook` over the page, on while a project is open and the page shows an
    /// asset (a Game tab shows none); with no hook, `d` is left out.
    private static void AddPageCook(EditorActionRegistry actions, EditorContext context,
        EditorActionDeclaration d, System.Action<EditorPage>? cook)
    {
        if (cook == null)
        {
            return;
        }

        d.Enabled = page => (context.Project != null) && (page != null)
            && (page.InstanceId != Guid.Empty);
        d.DisabledReason = (page, outReason) =>
        {
            if (context.Project == null)
            {
                _ = outReason.Append("Open a project first");
            }
            else
            {
                _ = outReason.Append((page == null)
                    ? "No page is active"
                    : "This page shows no asset");
            }
        };
        d.Execute = page =>
        {
            if (page != null)
            {
                cook(page);
            }
        };
        actions.Register(d);
    }
}
