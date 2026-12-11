using Diligent.Runtime;
using Xunit;

namespace Diligent.Engine.Project.Tests;

public sealed class ProjectLayoutTests
{
    /// The save's name, which a Game tab keeps under Editor/ and the player in the user data
    /// directory: the same name in both, so a save copied between them is found.
    [Fact]
    public void TheSaveFileIsNamedForTheProject()
    {
        Assert.Equal("Test Project.saves", ProjectLayout.SavesFolderName("Test Project"));
        Assert.Equal("project.saves", ProjectLayout.SavesFolderName(string.Empty));
    }

    /// A package's name gives a valid plugin id: lower cased, anything else an underscore, and
    /// prefixed when it would not start with a letter.
    [Fact]
    public void APackagesNameGivesAValidPluginId()
    {
        Assert.Equal("nativesample", ProjectLayout.PluginIdFromName("NativeSample"));
        Assert.Equal("old_game_2", ProjectLayout.PluginIdFromName("Old Game-2"));
        Assert.Equal("game_2_fast", ProjectLayout.PluginIdFromName("2 Fast"));
        Assert.Equal("game_", ProjectLayout.PluginIdFromName(string.Empty));
        Assert.True(PluginManifest.IsValidId(ProjectLayout.PluginIdFromName("_x")));
    }

    /// The folders the editor, a cook and an export write are a project's outputs; its own are not.
    [Fact]
    public void TheFoldersTheEditorACookAndAnExportWriteAreItsOutputs()
    {
        foreach (string name in new string[]
        {
            "Cooked", "Cooked-android", "Cooked-web-bc", "Editor", ".cache", "Dist",
        })
        {
            Assert.True(ProjectLayout.IsOutputFolder(name), name);
        }

        foreach (string name in new string[]
        {
            "Content", "Sources", "Plugins", "Branding", "Cookbook",
        })
        {
            Assert.False(ProjectLayout.IsOutputFolder(name), name);
        }
    }
}
