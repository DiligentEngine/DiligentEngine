using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.TestSupport;

/// What the editor's and the project manager's suites do to a project on disk.
public static class ProjectFixtures
{
    /// The checkout's game template copied into the data of the editor whose root is
    /// `editorRoot` (a packed editor's or a checkout's), as an editor carries it.
    public static void CopyGameTemplate(string editorRoot) =>
        CopyFolder(CorePath.Join(VFS.DataRoot.FindDataRoot(), ProjectTemplate.GameTemplate),
            ProjectTemplate.GameTemplateIn(editorRoot));

    /// The folder `from` copied to `to`, whole.
    public static void CopyFolder(string from, string to)
    {
        Assert.True(FileSystem.CreateDirectory(to));
        List<(string Name, bool IsDirectory)> entries = [];
        Assert.True(FileSystem.ListDirectory(from,
            (entry, isDirectory) => entries.Add((new string(entry), isDirectory))));
        foreach ((string entry, bool isDirectory) in entries)
        {
            if (isDirectory)
            {
                CopyFolder(CorePath.Join(from, entry), CorePath.Join(to, entry));
                continue;
            }

            List<byte> bytes = [];
            Assert.True(FileSystem.ReadFile(CorePath.Join(from, entry), bytes).IsOk);
            Assert.True(FileSystem.WriteFile(CorePath.Join(to, entry), bytes.ToArray()).IsOk);
        }
    }

    /// The project manifest in `directory` stamped as saved by engine `version`: by a raw text
    /// edit, since a save stamps this engine.
    public static void Stamp(string directory, string version)
    {
        ProjectSettings probed = new ProjectSettings();
        Assert.True(ProjectRegistry.ProbeProject(directory, probed).IsOk);
        Assert.NotEqual(string.Empty, probed.EngineVersion);

        string manifest = CorePath.Join(directory, ProjectLayout.ManifestFile);
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(manifest, bytes).IsOk);

        string text = Encoding.UTF8.GetString([.. bytes])
            .Replace(probed.EngineVersion, version, StringComparison.Ordinal);
        Assert.True(FileSystem.WriteFile(manifest, Encoding.UTF8.GetBytes(text)).IsOk);
    }

    /// Whether two paths name the same folder, whichever joiner wrote them: the editor's
    /// project row joins some paths with System.IO.Path, which on Windows writes '\' where the
    /// engine's own join writes '/'.
    public static bool SamePath(string a, string b) =>
        CorePath.NormalizeLexically(a) == CorePath.NormalizeLexically(b);
}
