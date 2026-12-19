using System.Globalization;
using Diligent.Engine.Project;
using Diligent.GUI;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// Help > About: the box shows the engine's name and the build's identity, and Copy Version hands
/// that line to the clipboard's caller; OK copies nothing.
public class AboutBoxTests
{
    [Fact]
    public void CopyVersionHandsOverTheEnginesNameAndTheBuildsIdentityOkCopiesNothing()
    {
        SceneRoot root = GuiFixtures.NewScene(900.0f, 700.0f);

        const string Identity = "0.1.0-beta (build 3, 2026-11-05T15:03:00Z)";
        string line = AboutBox.Line(Identity);
        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture,
                $"{EngineVersion.ProductName} {Identity}"),
            line);

        string copied = string.Empty;
        int copies = 0;
        MessageBox about = AboutBox.Make(Identity, string.Empty, text =>
        {
            copied = text;
            copies++;
        });

        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"About {EngineVersion.ProductName}"),
            about.Title);
        Assert.Equal(line, about.Message);

        about.OpenModal(root);
        Assert.True(about.IsOpen);
        Assert.Equal(2, about.ButtonCount);
        Assert.Equal("Copy Version", about.ButtonAt(1)!.Text);
        Assert.True(about.ButtonAt(1)!.HandleActivate());
        Assert.Equal(1, copies);
        Assert.Equal(line, copied);
        Assert.False(about.IsOpen);

        MessageBox again = AboutBox.Make(Identity, string.Empty, _ => copies++);
        again.OpenModal(root);
        Assert.True(again.ButtonAt(0)!.HandleActivate());
        Assert.Equal(1, copies);
        Assert.False(again.IsOpen);

        // No copy given: Copy Version only closes the box.
        MessageBox none = AboutBox.Make(Identity, string.Empty, null);
        none.OpenModal(root);
        Assert.True(none.ButtonAt(1)!.HandleActivate());
        Assert.False(none.IsOpen);
    }

    /// What the build runs on sits on a line of its own, and Copy Version takes it along: a report
    /// says whether it ran Debug, on which API and adapter.
    [Fact]
    public void TheBuildsConfigurationApiAndAdapterAreShownAndCopied()
    {
        Assert.Equal("Debug, Vulkan, NVIDIA GeForce RTX 2060",
            AboutBox.BuildLine("Debug", "Vulkan", "NVIDIA GeForce RTX 2060"));
        Assert.Equal("Release", AboutBox.BuildLine("Release", string.Empty, string.Empty));

        const string Identity = "0.1.0-dev (local build)";
        string build = AboutBox.BuildLine("Debug", "Vulkan", "NVIDIA GeForce RTX 2060");
        string copied = string.Empty;
        MessageBox about = AboutBox.Make(Identity, build, text => copied = text);
        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture,
                $"{EngineVersion.ProductName} {Identity}\nDebug, Vulkan, NVIDIA GeForce RTX 2060"),
            about.Message);

        about.OpenModal(GuiFixtures.NewScene(900.0f, 700.0f));
        Assert.True(about.ButtonAt(1)!.HandleActivate());
        Assert.Equal(about.Message, copied);
    }
}
