using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;
using Path = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Project.Tests;

/// A project's MCP folders: the folders outside it its tools work in, each reached only once the
/// user approved it for that project. The answers are the user's, in their data, never the
/// project's.
public sealed class McpFoldersTests
{
    /// A project file could name any folder; opened, it widened what an agent might touch with no
    /// one asked. A listed folder is unanswered until the user answers, and only a yes approves it.
    [Fact]
    public void AListedFolderIsUnansweredUntilTheUserAnswersAndOnlyAYesApprovesIt()
    {
        string cwd = FileSystem.CurrentDirectory;
        using Scratch answers = new Scratch("scratch_mcp_folders_answers");
        Assert.True(FileSystem.CreateDirectory(answers.Path));
        string project = IoPath.Join(cwd, "scratch_mcp_folders_project");
        ProjectSettings settings = new ProjectSettings();
        settings.McpFolders.Add("../Game");
        settings.McpFolders.Add("../Art");

        // Each relative to the project, made absolute.
        List<string> listed = [];
        McpFolders.Resolve(project, settings, listed);
        Assert.Equal(2, listed.Count);

        // Normalised as the path checks compare them (on Windows that is not the joined spelling).
        Assert.Equal(Path.NormalizeLexically(IoPath.Join(cwd, "Game")), listed[0]);
        Assert.Equal(Path.NormalizeLexically(IoPath.Join(cwd, "Art")), listed[1]);

        // No answers yet: both unanswered, none approved.
        {
            McpFolderStanding standing = new McpFolderStanding();
            McpFolders.Stand(answers.Path, project, settings, standing);
            Assert.Empty(standing.Approved);
            Assert.Equal(2, standing.Unanswered.Count);
        }

        // Yes to one, no to the other, kept in the user's file.
        {
            SettingsStore store = new SettingsStore();
            McpFolderAnswers recorded = store.Section<McpFolderAnswers>();
            string projectKey = McpFolders.ProjectKey(project);
            recorded.Record(projectKey, listed[0], true);
            recorded.Record(projectKey, listed[1], false);
            Assert.True(McpFolders.Save(new NativeFileSystem(answers.Path), store).IsOk);
        }

        {
            McpFolderStanding standing = new McpFolderStanding();
            McpFolders.Stand(answers.Path, project, settings, standing);
            Assert.Single(standing.Approved);
            Assert.Equal(listed[0], standing.Approved[0]);
            Assert.Empty(standing.Unanswered);
        }

        // The answers are this project's: another project listing the same folder is asked afresh.
        string other = IoPath.Join(cwd, "scratch_mcp_folders_other");
        ProjectSettings otherSettings = new ProjectSettings();

        // Absolute, the same folder.
        otherSettings.McpFolders.Add(listed[0]);
        {
            McpFolderStanding standing = new McpFolderStanding();
            McpFolders.Stand(answers.Path, other, otherSettings, standing);
            Assert.Empty(standing.Approved);
            Assert.Single(standing.Unanswered);
        }
    }

    /// An answers file that does not read approves nothing: whatever was read before it failed is
    /// not trusted.
    [Fact]
    public void AnUnreadableAnswersFileApprovesNothing()
    {
        using Scratch answers = new Scratch("scratch_mcp_folders_broken");
        Assert.True(FileSystem.CreateDirectory(answers.Path));
        System.IO.File.WriteAllText(IoPath.Join(answers.Path, McpFolders.FileName),
            "this is not xml");
        ProjectSettings settings = new ProjectSettings();
        settings.McpFolders.Add("../Game");
        McpFolderStanding standing = new McpFolderStanding();
        McpFolders.Stand(answers.Path, IoPath.Join(FileSystem.CurrentDirectory, "p"), settings,
            standing);
        Assert.Empty(standing.Approved);
        Assert.Single(standing.Unanswered);
    }

    /// An empty entry is skipped, and an absolute one stands as it is.
    [Fact]
    public void AnEmptyEntryIsSkippedAndAnAbsoluteOneStands()
    {
        ProjectSettings settings = new ProjectSettings();
        settings.McpFolders.Add(string.Empty);
        string absolute = Path.NormalizeLexically(IoPath.Join(FileSystem.CurrentDirectory, "Art"));
        settings.McpFolders.Add(absolute);
        List<string> listed = [];
        McpFolders.Resolve(IoPath.Join(FileSystem.CurrentDirectory, "p"), settings, listed);
        Assert.Single(listed);
        Assert.Equal(absolute, listed[0]);
    }

    /// A scratch folder under the working directory, gone at the end of the case.
    private sealed class Scratch : IDisposable
    {
        public Scratch(string name)
        {
            Path = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Path);
        }

        public string Path { get; }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(Path);
    }
}
