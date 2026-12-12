using System;
using System.Collections.Generic;
using Diligent.GUI;
using Diligent.Runtime;
using Xunit;
using Panel = Diligent.GUI.Panel;

namespace Diligent.Editor.App.Tests;

/// Add Native Code's dialog: the parts of the game's package asked for, a box each.
public class NativeCodeDialogTests
{
    /// A package not made yet: Engine starts checked, every box can change, and Add makes what
    /// is checked, in load order, then closes.
    [Fact]
    public void ANewPackageStartsWithEngineAndAddMakesTheCheckedPartsInLoadOrder()
    {
        Bed bed = new Bed();
        NativeCodeDialog dialog = bed.Open([]);
        Assert.Equal("Add Native Code", dialog.Window.Title);

        Label what = (Label)dialog.Window.FindElement("native-code-what")!;
        Button add = (Button)dialog.Window.FindElement("native-code-add")!;
        Assert.True(Box(dialog, PluginPartKind.Engine).Checked);
        Assert.True(Box(dialog, PluginPartKind.Engine).Enabled);
        Assert.False(Box(dialog, PluginPartKind.Pipeline).Checked);
        Assert.False(Box(dialog, PluginPartKind.Tooling).Checked);
        Assert.False(Box(dialog, PluginPartKind.Editor).Checked);
        Assert.True(add.Enabled);
        Assert.Equal("Makes Plugins/Game with its Engine part, and enables it.", what.Text);

        Assert.True(Box(dialog, PluginPartKind.Editor).HandleActivate());
        Assert.True(Box(dialog, PluginPartKind.Pipeline).HandleActivate());
        Assert.Equal("Makes Plugins/Game with its Engine, Pipeline, Editor parts, and enables it.",
            what.Text);

        // Unchecked: a package may lack an Engine part.
        Assert.True(Box(dialog, PluginPartKind.Engine).HandleActivate());
        Assert.True(Box(dialog, PluginPartKind.Pipeline).HandleActivate());
        Assert.True(Box(dialog, PluginPartKind.Editor).HandleActivate());
        Assert.False(add.Enabled);
        Assert.Equal("Check a part the package does not have yet.", what.Text);

        // Add waits with nothing checked.
        Assert.True(add.HandleActivate());
        Assert.Equal(0, bed.Answers);
        Assert.True(dialog.IsOpen);

        Assert.True(Box(dialog, PluginPartKind.Tooling).HandleActivate());
        Assert.True(Box(dialog, PluginPartKind.Engine).HandleActivate());
        Assert.True(add.HandleActivate());
        Assert.False(dialog.IsOpen);
        Assert.Equal(1, bed.Answers);
        Assert.Equal(2, bed.Accepted.Count);
        Assert.Equal(PluginPartKind.Engine, bed.Accepted[0]);
        Assert.Equal(PluginPartKind.Tooling, bed.Accepted[1]);
    }

    /// A package already there: its parts show checked and fixed, Add waits until a part it
    /// lacks is checked and hands only those.
    [Fact]
    public void APackagesOwnPartsAreFixedAndAddHandsOnlyTheNewOnes()
    {
        Bed bed = new Bed();
        NativeCodeDialog dialog = bed.Open([PluginPartKind.Engine]);
        Assert.Equal("Add Native Code Parts", dialog.Window.Title);

        Label what = (Label)dialog.Window.FindElement("native-code-what")!;
        Button add = (Button)dialog.Window.FindElement("native-code-add")!;
        Assert.True(Box(dialog, PluginPartKind.Engine).Checked);
        Assert.False(Box(dialog, PluginPartKind.Engine).Enabled);
        Assert.False(add.Enabled);
        Assert.Equal("Check a part the package does not have yet.", what.Text);

        Assert.True(Box(dialog, PluginPartKind.Tooling).HandleActivate());
        Assert.Equal("Adds the Tooling part to Plugins/Game.", what.Text);
        Assert.True(add.HandleActivate());
        Assert.Single(bed.Accepted);
        Assert.Equal(PluginPartKind.Tooling, bed.Accepted[0]);

        // Markup without its parts opens nothing.
        Assert.Null(NativeCodeDialog.Open(bed.Root, new Panel(), new NativeCodeRequest()));
    }

    private static CheckBox Box(NativeCodeDialog dialog, PluginPartKind kind) =>
        (CheckBox)dialog.Window.FindElement(NativeCodeDialog.BoxId(kind))!;

    /// A GUI scene of 800 by 600.
    private sealed class Bed
    {
        internal Bed() => Root = GuiFixtures.NewScene(800.0f, 600.0f);

        internal SceneRoot Root { get; }

        internal List<PluginPartKind> Accepted { get; } = [];

        internal int Answers { get; private set; }

        internal NativeCodeDialog Open(ReadOnlySpan<PluginPartKind> existing)
        {
            NativeCodeRequest request = new NativeCodeRequest
            {
                Path = "Plugins/Game",
            };

            foreach (PluginPartKind kind in existing)
            {
                request.Existing.Add(kind);
            }

            request.Accepted = (ReadOnlySpan<PluginPartKind> parts) =>
            {
                Accepted.Clear();
                foreach (PluginPartKind kind in parts)
                {
                    Accepted.Add(kind);
                }

                Answers++;
            };

            NativeCodeDialog? dialog = NativeCodeDialog.Open(Root,
                MarkupFixtures.LoadMarkup(NativeCodeDialog.MarkupPath), request);
            Assert.NotNull(dialog);
            Root.UpdateLayout();
            Root.UpdateLayout();
            return dialog;
        }
    }
}
