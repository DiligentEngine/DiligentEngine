using Diligent.Editor.Core;
using Diligent.Editor.Project;

namespace Diligent.Editor.Main;

/// The starter content a new project gets: ProjectSeed, with the editor's data root.
public static class EditorSeed
{
    /// The engine data root the baseline assets come from.
    public static string DataRoot { get; set; } = string.Empty;

    /// Seeds a project the manager just created: ProjectSeed, the one function the MCP
    /// project_create runs too.
    public static void SeedNewProject(EditorContext ctx, EditorProject project) =>
        ProjectSeed.SeedStarterContent(project, DataRoot);
}
