using Xunit;

namespace Diligent.GUI.Tests;

/// A GUI's commands by id, each observable: the set itself, apart from the dispatcher and the
/// markup.
///
/// Ported from the Beef's CommandSetTests. Its sibling CommandTests, which checks the capture and
/// bubble walk, needs UIWidget and Button and so waits for the cycle.
public class CommandSetTests
{
    [Fact]
    public void ACommandIsDefinedOnceItsLabelTheIdUntilOneIsSet()
    {
        CommandSet commands = new CommandSet();
        Command save = commands.Define("save");
        Assert.Equal("save", save.Id);
        Assert.Equal("save", save.Label);
        Assert.True(save.Enabled);
        Assert.False(save.Checked);
        Assert.Same(save, commands.Define("save"));
        Assert.Same(save, commands.Find("save"));
        Assert.Null(commands.Find("load"));
    }

    [Fact]
    public void AControlsBindingFollowsTheCommandAndTheSet()
    {
        CommandSet commands = new CommandSet();
        Command save = commands.Define("save");
        bool lit = false;
        int definitions = 0;
        using Effect effect = new Effect(() =>
        {
            commands.TrackChanges();
            definitions++;
            lit = save.Enabled;
        });

        Assert.True(lit);

        save.Enabled = false;
        save.DisabledReason = "Nothing to save";
        Assert.False(lit);
        Assert.Equal("Nothing to save", save.DisabledReason);

        int before = definitions;
        commands.Define("load");
        Assert.Equal(before + 1, definitions);
        Assert.True(effect.RunCount >= 3);
    }
}
