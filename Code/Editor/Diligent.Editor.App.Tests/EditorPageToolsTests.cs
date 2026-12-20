using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using static Diligent.Editor.App.Tests.McpCalls;

namespace Diligent.Editor.App.Tests;

/// The asset the page tools' pages edit. An Asset, so its file name is its source name: the
/// Beef set the record's source directly through `using internal`, where the port writes the
/// object as any asset does.
[Serialized]
public sealed partial class PageToolsAsset : Asset
{
    public override bool IsCode =>
        SourcePath.AfterFolder(FileName.Value, SourceGroups.Code, out _);
}

/// The page tools over a real EditorContext with a test page factory: the list, opening by guid
/// (and focusing an already open page), the in place reload through the page's own hook, the
/// unsaved changes refusals of reload and close and the arguments that override them, and the
/// identity every tool returns.
public class EditorPageToolsTests
{
    [Fact]
    public void ListOpenFocusAndTheDirtyRefusalsOfReloadAndClose()
    {
        const string Dir = "mcp_page_tools_project";
        _ = FileSystem.RemoveDirectoryRecursive(Dir);
        try
        {
            EditorAppTestSerializables.RegisterAll();
            Assert.True(EditorProject.Create(Dir, "Pages").IsOk);
            using EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);

            Instance one = Written(project, "One", "Content/One.asset");
            Instance two = Written(project, "Two", "Content/Two.asset");

            EditorContext context = new EditorContext();
            TestPageFactory factory = new TestPageFactory();
            context.Pages.Register(factory);

            // The seams a case supplies: the context's own open and close (no panels here).
            int closes = 0;
            McpServer server = new McpServer();
            EditorPageTools.Register(server, new PageToolSeams
            {
                Context = context,
                OpenPage = id =>
                {
                    Instance? instance = project.SourceDb.GetInstance(id);
                    return (instance != null) ? context.OpenPage(instance) : null;
                },

                ClosePage = page =>
                {
                    closes++;
                    context.ClosePage(page);
                },
            });

            Assert.Equal(EditorPageTools.PageToolCount, server.ToolCount);

            // Nothing open yet.
            Answer listed = Call(server, "page_list", "{}");
            Assert.True(listed.Ok, listed.Error);
            Assert.Equal(0, listed.Payload!.Get("pages")!.Count);

            // Open by guid: created once, active, clean; opening again focuses instead of
            // recreating.
            string oneGuid = GuidArgument(one.Id, string.Empty);
            string twoGuid = GuidArgument(two.Id, string.Empty);

            Answer opened = Call(server, "page_open", oneGuid);
            Assert.True(opened.Ok, opened.Error);
            Assert.Equal("One", opened.Payload!.Get("title")!.AsString());
            Assert.True(opened.Payload.Get("active")!.AsBool());
            Assert.False(opened.Payload.Get("dirty")!.AsBool());
            Assert.Equal(1, factory.Created);

            _ = Call(server, "page_open", twoGuid);
            Assert.Equal(two.Id, context.ActivePage!.InstanceId);

            EditorPage? revealed = null;
            context.OnRevealPage = shown => revealed = shown;

            Answer again = Call(server, "page_open", oneGuid);
            Assert.True(again.Ok, again.Error);

            // Focused, not recreated, and its tab raised: a background tab stays hidden
            // otherwise.
            Assert.Equal(2, factory.Created);
            Assert.Equal(one.Id, context.ActivePage!.InstanceId);
            Assert.Same(context.ActivePage, revealed);

            listed = Call(server, "page_list", "{}");
            Assert.True(listed.Ok, listed.Error);
            Assert.Equal(2, listed.Payload!.Get("pages")!.Count);

            // Unknown guids and a malformed one are refusals, not pages.
            Answer unknown = Call(server, "page_open",
                "{\"guid\":\"00000000-0000-0000-0000-000000000000\"}");
            Assert.False(unknown.Ok);
            Assert.StartsWith("no asset with guid", unknown.Error, StringComparison.Ordinal);

            Answer malformed = Call(server, "page_open", "{\"guid\":\"nope\"}");
            Assert.False(malformed.Ok);
            Assert.StartsWith("invalid guid", malformed.Error, StringComparison.Ordinal);

            // A clean page reloads in place: the same page object, refreshed through its hook,
            // never closed or recreated.
            TestPage pageOne = (TestPage)context.ActivePage!;
            Answer reload = Call(server, "page_reload", oneGuid);
            Assert.True(reload.Ok, reload.Error);
            Assert.Equal(1, pageOne.Reloads);
            Assert.Equal(0, closes);
            Assert.Equal(2, factory.Created);
            Assert.Same(pageOne, context.ActivePage);

            // A dirty page refuses reload and close; force discards THEN refreshes.
            pageOne.MarkDirty();
            reload = Call(server, "page_reload", oneGuid);
            Assert.False(reload.Ok);
            Assert.StartsWith("page 'One' has unsaved changes", reload.Error,
                StringComparison.Ordinal);
            Assert.Equal(1, pageOne.Reloads);

            reload = Call(server, "page_reload", GuidArgument(one.Id, ",\"force\":true"));
            Assert.True(reload.Ok, reload.Error);
            Assert.Equal(2, pageOne.Reloads);
            Assert.False(pageOne.IsDirty);
            Assert.Equal(0, closes);
            Assert.Equal(2, factory.Created);
            Assert.False(reload.Payload!.Get("dirty")!.AsBool());
            Assert.True(reload.Payload.Get("active")!.AsBool());
            Assert.Equal(2, context.OpenPages.Count);

            // A file that does not read cannot be gone back to: the changes stay, and the call
            // says so.
            pageOne.Readable = false;
            pageOne.MarkDirty();
            reload = Call(server, "page_reload", GuidArgument(one.Id, ",\"force\":true"));
            Assert.False(reload.Ok);
            Assert.Contains("could not be discarded", reload.Error, StringComparison.Ordinal);
            Assert.True(pageOne.IsDirty);
            Assert.Equal(2, pageOne.Reloads);
            pageOne.Readable = true;

            pageOne.MarkDirty();
            Answer close = Call(server, "page_close", oneGuid);
            Assert.False(close.Ok);
            Assert.StartsWith("page 'One' has unsaved changes", close.Error,
                StringComparison.Ordinal);

            close = Call(server, "page_close", GuidArgument(one.Id, ",\"discard\":true"));
            Assert.True(close.Ok, close.Error);
            Assert.True(close.Payload!.Get("closed")!.AsBool());
            Assert.Equal(1, closes);
            Assert.Single(context.OpenPages);

            // Reloading a page that is not open is a refusal that points at the tools to use.
            reload = Call(server, "page_reload", oneGuid);
            Assert.False(reload.Ok);
            Assert.StartsWith("no open page for guid", reload.Error, StringComparison.Ordinal);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }

    /// code_open hands a code asset, a Code/ file or the Code folder to the code opener at the
    /// line asked, and refuses what is not the project's code.
    [Fact]
    public void CodeOpenHandsCodeToTheOpenerAndRefusesWhatIsNotTheProjectsCode()
    {
        const string Dir = "mcp_code_open_project";
        _ = FileSystem.RemoveDirectoryRecursive(Dir);
        EditorContext context = new EditorContext();
        try
        {
            EditorAppTestSerializables.RegisterAll();
            Assert.True(EditorProject.Create(Dir, "Code").IsOk);
            using EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);

            Instance script = Written(project, "Player", "Code/Scripts/Player.as");
            Instance level = Written(project, "Level", "Levels/Level.scene");

            string file = project.SourceFile("Code/Scripts/Player.as");
            _ = FileSystem.CreateDirectory(new string(CorePath.Parent(file)));
            Assert.True(FileSystem.WriteFile(file, "void Main() {}"u8).IsOk);

            // A file beside the Code folder, which a path up from it would reach.
            string escape = project.SourceFile("Code/../escape.as");
            Assert.True(FileSystem.WriteFile(escape, "void Main() {}"u8).IsOk);
            Assert.True(FileSystem.FileExists(escape));

            List<string> openedFiles = [];
            List<(uint Line, uint Column)> openedAt = [];
            McpServer server = new McpServer();
            EditorPageTools.Register(server, new PageToolSeams
            {
                Context = context,
                OpenCode = (path, line, column) =>
                {
                    openedFiles.Add(path);
                    openedAt.Add((line, column));
                    return true;
                },
            });

            // With no project in the editor, nothing opens.
            Assert.False(Call(server, "code_open", "{}").Ok);
            context.SetProject(project);

            // A code asset at a line and column: the opener gets its file on disk.
            Answer answer = Call(server, "code_open", string.Create(CultureInfo.InvariantCulture,
                $"{{\"guid\":\"{script.Id}\",\"line\":12,\"column\":3}}"));
            Assert.True(answer.Ok, answer.Error);
            Assert.Equal("Code/Scripts/Player.as", answer.Payload!.Get("file")!.AsString());
            Assert.Single(openedFiles);
            Assert.True(ProjectFixtures.SamePath(file, openedFiles[0]));
            Assert.Equal(12u, openedAt[0].Line);
            Assert.Equal(3u, openedAt[0].Column);

            // The same file by its path, at the start.
            answer = Call(server, "code_open", "{\"path\":\"Code/Scripts/Player.as\"}");
            Assert.True(answer.Ok, answer.Error);
            Assert.Equal(2, openedFiles.Count);
            Assert.True(ProjectFixtures.SamePath(file, openedFiles[1]));
            Assert.Equal(0u, openedAt[1].Line);

            // Neither: the Code folder, as an empty file.
            answer = Call(server, "code_open", "{}");
            Assert.True(answer.Ok, answer.Error);
            Assert.Equal("Code", answer.Payload!.Get("file")!.AsString());
            Assert.Equal(3, openedFiles.Count);
            Assert.Equal(string.Empty, openedFiles[2]);

            // Refused, nothing opened: an asset that is not code, a path out of the Code folder
            // or up from it, a file not there, an unknown guid, both at once, a negative line.
            string[] refused =
            [
                string.Create(CultureInfo.InvariantCulture, $"{{\"guid\":\"{level.Id}\"}}"),
                "{\"path\":\"Levels/Level.scene\"}",
                "{\"path\":\"Code/../escape.as\"}",
                "{\"path\":\"Code/Missing.as\"}",
                "{\"guid\":\"00000000-0000-0000-0000-00000000c0de\"}",
                string.Create(CultureInfo.InvariantCulture,
                    $"{{\"guid\":\"{script.Id}\",\"path\":\"Code/Scripts/Player.as\"}}"),
                "{\"path\":\"Code/Scripts/Player.as\",\"line\":-1}",
            ];

            foreach (string arguments in refused)
            {
                Assert.False(Call(server, "code_open", arguments).Ok, arguments);
            }

            Assert.Equal(3, openedFiles.Count);
        }
        finally
        {
            // Before the project goes.
            context.SetProject(null);
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }

    /// An instance of the tools' asset type named `name`, its object written so the record knows
    /// its source file.
    private static Instance Written(EditorProject project, string name, string source)
    {
        Instance? instance = project.SourceDb.RootGroup.CreateInstance(name,
            typeof(PageToolsAsset).FullName!);
        Assert.NotNull(instance);
        Assert.True(instance.WriteObject(new PageToolsAsset
        {
            FileName = new SourcePath(source),
        }).IsOk);

        return instance;
    }

    private static string GuidArgument(Guid id, string extra) =>
        string.Create(CultureInfo.InvariantCulture, $"{{\"guid\":\"{id}\"{extra}}}");

    private sealed class TestPage : EditorPage
    {
        private readonly string m_title;

        internal TestPage(string title) => m_title = title;

        internal int Reloads { get; private set; }

        /// Discard reads the file again for a change made outside the history.
        internal bool Readable { get; set; } = true;

        public override string Title => m_title;

        public override Result Save()
        {
            ClearDirty();
            return Result.Ok;
        }

        public override void OnAssetExternallyModified() => Reloads++;

        public override bool ReloadFromSource() => Readable;
    }

    private sealed class TestPageFactory : IEditorPageFactory
    {
        internal int Created { get; private set; }

        public Type PrimaryType => typeof(PageToolsAsset);

        public EditorPage CreatePage(EditorContext context, Instance instance)
        {
            Created++;
            return new TestPage(instance.Name);
        }
    }
}
