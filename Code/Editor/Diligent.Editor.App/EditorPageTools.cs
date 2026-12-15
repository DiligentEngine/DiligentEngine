using System;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.VFS;

namespace Diligent.Editor.App;

/// The live editor the page tools see. The context lists the pages; the application supplies the two
/// actions that involve a page's panel, which the context does not own.
public sealed class PageToolSeams
{
    public EditorContext? Context;

    /// Open (or focus) the page for a source asset. Null when there is no such asset, or no page
    /// for its type; the reason is in the log.
    public Func<Guid, EditorPage?>? OpenPage { get; set; }

    /// Close a page for good, panel and all.
    public System.Action<EditorPage>? ClosePage { get; set; }

    /// Whether a project is open (null: one is); page_open refuses without one.
    public Func<bool>? HasProject { get; set; }

    /// Opens a file on disk at a line and column (1-based; 0 the start) where the Code Editor
    /// preference says, the project's Code folder when the file is empty. False when nothing
    /// opened.
    public Func<string, uint, uint, bool>? OpenCode { get; set; }

    /// Starts a build and reload of the project's code: the request's number, or 0 with why there
    /// is nothing to reload.
    public CodeReloadStart? ReloadCode { get; set; }

    /// Whether a reload request has been answered: whether new code went in, and what was said.
    public CodeReloadAnswer? ReloadAnswered { get; set; }
}

public delegate int CodeReloadStart(out string why);

public delegate bool CodeReloadAnswer(int request, out bool loaded, out string message);

/// The MCP tools over the editor's open PAGES, what only the editor host can serve: page_list,
/// page_open, page_reload and page_close, over the context's page list and the two actions the
/// application owns (opening a source asset's page, closing a page with its panel); code_open,
/// which opens code where the user's Code Editor preference says; and code_reload, which builds the
/// project's code and reloads it, answering once the reload has ended. Reload and close are refused while
/// the page has unsaved changes unless the agent says so explicitly (force, discard): a tool never
/// waits for a human, so the destructive decision is an argument, and the refusal tells the agent to
/// ask the user.
public static class EditorPageTools
{
    /// How many tools Register registers; a tripwire like EngineTools.EngineToolCount.
    public const int PageToolCount = 6;

    public static void Register(McpServer server, PageToolSeams seams)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(seams);
        server.RegisterTool("page_list",
            "The pages the editor has open: each one's asset guid, title, whether it has unsaved changes, and which is active. A page is the live, editable view of an asset; the scene and prefab tools read and write the asset's SOURCE, which a page reloads from disk only through page_reload.",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                JsonValue pages = JsonValue.MakeArray();
                foreach (EditorPage page in seams.Context!.OpenPages)
                {
                    pages.Add(Identity(seams.Context, page));
                }

                outResult.Set("pages", pages);
                return ToolOutcome.Answered;
            });

        SchemaBuilder openSchema = new SchemaBuilder();
        _ = openSchema.Str("guid", "the source asset to open", true);
        server.RegisterTool("page_open",
            "Open the page for a source asset (by guid) and make it the active one, or focus it when it is already open. Returns the page's identity. Fails when no asset has that guid or its type has no page.",
            openSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(OpenPage(seams, arguments, outResult, out outError)));

        SchemaBuilder reloadSchema = new SchemaBuilder();
        _ = reloadSchema.Str("guid", "the open page's asset", true);
        _ = reloadSchema.Boolean("force", "discard the page's unsaved changes (default false)");
        server.RegisterTool("page_reload",
            "Reload an open page from its asset's source on disk, after scene_write or prefab_write changed what the page shows. The page stays open and refreshes in place (its undo history goes). REFUSED while the page has unsaved changes unless `force` is true, which discards them first. Returns the page's identity.",
            reloadSchema.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(ReloadPage(seams, arguments, outResult, out outError)));

        SchemaBuilder closeSchema = new SchemaBuilder();
        _ = closeSchema.Str("guid", "the open page's asset", true);
        _ = closeSchema.Boolean("discard", "drop the page's unsaved changes (default false)");
        server.RegisterTool("page_close",
            "Close an open page. REFUSED while it has unsaved changes unless `discard` is true, which drops them. Returns {closed, guid}.",
            closeSchema.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(ClosePage(seams, arguments, outResult, out outError)));

        SchemaBuilder codeSchema = new SchemaBuilder();
        _ = codeSchema.Str("guid", "a code asset");
        _ = codeSchema.Str("path", "a file in the project's Code folder, as Code/...");
        _ = codeSchema.Integer("line", "the line to open at, 1-based");
        _ = codeSchema.Integer("column", "the column to open at, 1-based");
        server.RegisterTool("code_open",
            "Open code where the user's Code Editor preference says (an outside editor such as VS Code, or the built-in code page), as the Assets panel's Open does: a code asset by `guid`, or a file by `path` in the project's Code folder (as `Code/...`), at `line` and `column` (1-based; omitted: the start). With neither, opens the Code folder. Use page_open to look at a script's page yourself. Returns {opened, file}.",
            codeSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(OpenCode(seams, arguments, outResult, out outError)));

        server.RegisterTool("code_reload",
            "Build the project's own code (its game and its own plugin packages) and reload it in the editor, as Project > Build and Reload Code does, and answer once the reload has ended: after writing code, to see it run. A game running in the editor stops first, and each open scene is kept, unsaved edits included. Returns {loaded, message}: loaded false when the build failed (its errors are in log_read at their source lines, and the last code that built still runs). A build takes from seconds to a couple of minutes.",
            new SchemaBuilder().Build(), ToolAnnotations.Adjusts,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                ReloadCode(seams, call, outResult, out outError));
    }

    private static ToolOutcome ReloadCode(PageToolSeams seams, ToolCall call, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if ((seams.ReloadCode == null) || (seams.ReloadAnswered == null))
        {
            outError = "this editor cannot reload code";
            return ToolOutcome.Failed;
        }

        if (!call.IsReentry)
        {
            if ((seams.HasProject != null) && !seams.HasProject())
            {
                outError = McpTools.NoProject;
                return ToolOutcome.Failed;
            }

            int request = seams.ReloadCode(out string why);
            if (request == 0)
            {
                outError = why;
                return ToolOutcome.Failed;
            }

            call.State = request;
            return ToolOutcome.NotFinished;
        }

        if (!seams.ReloadAnswered((int)call.State!, out bool loaded, out string message))
        {
            return ToolOutcome.NotFinished;
        }

        outResult.Set("loaded", JsonValue.MakeBool(loaded));
        outResult.Set("message", JsonValue.MakeString(message));
        return ToolOutcome.Answered;
    }

    private static bool OpenPage(PageToolSeams seams, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if ((seams.HasProject != null) && !seams.HasProject())
        {
            outError = McpTools.NoProject;
            return false;
        }

        string text = McpTools.ArgString(arguments, "guid");
        StringBuilder error = new StringBuilder();
        if (!McpTools.ParseGuid(text, error, out Guid id))
        {
            outError = error.ToString();
            return false;
        }

        EditorPage? page = FindOpenPage(seams.Context!, id) ?? seams.OpenPage?.Invoke(id);
        if (page == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no asset with guid '{text}', or its type has no page (see log_read, category Editor)");
            return false;
        }

        // To front: a background tab's viewport never renders.
        seams.Context!.RevealPage(page);
        CopyIdentity(seams.Context, page, outResult);
        return true;
    }

    private static bool ReloadPage(PageToolSeams seams, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        string text = McpTools.ArgString(arguments, "guid");
        StringBuilder error = new StringBuilder();
        if (!McpTools.ParseGuid(text, error, out Guid id))
        {
            outError = error.ToString();
            return false;
        }

        EditorPage? page = FindOpenPage(seams.Context!, id);
        if (page == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no open page for guid '{text}' (page_list shows the open ones; page_open opens one)");
            return false;
        }

        if (page.IsDirty)
        {
            if (!McpTools.ArgBool(arguments, "force"))
            {
                outError = UnsavedChangesRefusal(page, "force");
                return false;
            }

            // The page's own discard, then the refresh a clean page takes: a page refreshes only
            // when clean (an apply to prefab or a re-import leaves a dirty page alone with a
            // warning), so the discard comes first.
            if (!seams.Context!.DiscardPage(page))
            {
                outError =
                    "the page's unsaved changes could not be discarded: its file did not read (the Console says why), so they are kept";
                return false;
            }
        }

        page.OnAssetExternallyModified();
        CopyIdentity(seams.Context!, page, outResult);
        return true;
    }

    private static bool ClosePage(PageToolSeams seams, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        string text = McpTools.ArgString(arguments, "guid");
        StringBuilder error = new StringBuilder();
        if (!McpTools.ParseGuid(text, error, out Guid id))
        {
            outError = error.ToString();
            return false;
        }

        EditorPage? page = FindOpenPage(seams.Context!, id);
        if (page == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no open page for guid '{text}'");
            return false;
        }

        if (page.IsDirty && !McpTools.ArgBool(arguments, "discard"))
        {
            outError = UnsavedChangesRefusal(page, "discard");
            return false;
        }

        seams.ClosePage?.Invoke(page);
        outResult.Set("closed", JsonValue.MakeBool(true));
        outResult.Set("guid", JsonValue.MakeString(text));
        return true;
    }

    private static bool OpenCode(PageToolSeams seams, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        EditorProject? project = seams.Context!.Project;
        if (project == null)
        {
            outError = McpTools.NoProject;
            return false;
        }

        string guidText = McpTools.ArgString(arguments, "guid");
        string source = McpTools.ArgString(arguments, "path");
        bool byGuid = guidText.Length > 0;
        bool byPath = source.Length > 0;
        if (byGuid && byPath)
        {
            outError = "give guid or path, not both";
            return false;
        }

        long line = (long)McpTools.ArgNumber(arguments, "line");
        long column = (long)McpTools.ArgNumber(arguments, "column");
        if ((line < 0) || (column < 0))
        {
            outError = "line and column are 1-based";
            return false;
        }

        // The source path (Code/...) the file has, which must be in the Code folder.
        if (byGuid)
        {
            StringBuilder error = new StringBuilder();
            if (!McpTools.ParseGuid(guidText, error, out Guid id))
            {
                outError = error.ToString();
                return false;
            }

            Instance? instance = project.SourceDb.GetInstance(id);
            if (instance == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"no asset with guid '{guidText}'");
                return false;
            }

            source = instance.SourceName;
        }
        else if (byPath)
        {
            source = source.Replace('\\', '/');
        }

        string file = string.Empty;
        if (byGuid || byPath)
        {
            if (!SourcePath.AfterFolder(source, SourceGroups.Code,
                    out ReadOnlySpan<char> rest)
                || rest.IsEmpty || source.Contains("..", StringComparison.Ordinal))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{source}' is not in the project's Code folder");
                return false;
            }

            file = project.SourceFile(source);
            if (!FileSystem.FileExists(file))
            {
                outError = string.Create(CultureInfo.InvariantCulture, $"no file '{source}'");
                return false;
            }
        }

        if ((seams.OpenCode == null) || !seams.OpenCode(file, (uint)line, (uint)column))
        {
            outError = "nothing opened (see log_read, category Editor)";
            return false;
        }

        outResult.Set("opened", JsonValue.MakeBool(true));
        outResult.Set("file", JsonValue.MakeString((byGuid || byPath)
            ? source
            : SourceGroups.Code));
        return true;
    }

    /// {guid, title, dirty, active}.
    private static JsonValue Identity(EditorContext context, EditorPage page)
    {
        JsonValue identity = JsonValue.MakeObject();
        CopyIdentity(context, page, identity);
        return identity;
    }

    private static void CopyIdentity(EditorContext context, EditorPage page,
        JsonValue outIdentity)
    {
        outIdentity.Set("guid", McpTools.GuidToJson(page.InstanceId));
        outIdentity.Set("title", JsonValue.MakeString(page.Title));
        outIdentity.Set("dirty", JsonValue.MakeBool(page.IsDirty));
        outIdentity.Set("active", JsonValue.MakeBool(context.ActivePage == page));
    }

    private static EditorPage? FindOpenPage(EditorContext context, Guid id)
    {
        foreach (EditorPage page in context.OpenPages)
        {
            if (page.InstanceId == id)
            {
                return page;
            }
        }

        return null;
    }

    private static string UnsavedChangesRefusal(EditorPage page, string argument) =>
        string.Create(CultureInfo.InvariantCulture,
            $"page '{page.Title}' has unsaved changes - ask the user to save or discard them, or pass {argument}:true to discard them yourself");
}
