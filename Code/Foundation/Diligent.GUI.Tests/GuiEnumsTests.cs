using System;
using Xunit;

namespace Diligent.GUI.Tests;

/// The cycle's enums: the values something outside the module wrote down, the sentinel that sizes
/// an array, and DialogRole's two members, which are the only behaviour among the 66.
///
/// HOW THE TRANSCRIPTION ITSELF WAS CHECKED, because a count written here cannot do it. The 65
/// enums that were lifted mechanically were read back out of the .bf and out of the .cs by two
/// readers sharing no code, and compared case for case in order, all 527 of them. Had the lifter
/// dropped a case, a count in this file would have been wrong the same way and agreed with it.
/// What the counts below are for is the NEXT edit: they say how many cases there are supposed to
/// be, for the enums where a case is most easily lost.
public class GuiEnumsTests
{
    [Fact]
    public void ADialogRoleNamesItsClassAndIsFoundByThatName()
    {
        Assert.Equal("normal", DialogRole.Normal.Name());
        Assert.Equal("primary", DialogRole.Primary.Name());
        Assert.Equal("cancel", DialogRole.Cancel.Name());
        Assert.Equal("destructive", DialogRole.Destructive.Name());

        Assert.Equal(DialogRole.Primary, DialogRoles.Named("primary"));
        Assert.Equal(DialogRole.Cancel, DialogRoles.Named("cancel"));
        Assert.Equal(DialogRole.Destructive, DialogRoles.Named("destructive"));

        // Anything else is Normal, which is what a sheet naming a class nobody defined gets.
        Assert.Equal(DialogRole.Normal, DialogRoles.Named("normal"));
        Assert.Equal(DialogRole.Normal, DialogRoles.Named("nonsense"));
        Assert.Equal(DialogRole.Normal, DialogRoles.Named(string.Empty));

        // The Beef compared the bytes of two views, so the match is exact: a sheet writes the
        // class in lower case.
        Assert.Equal(DialogRole.Normal, DialogRoles.Named("Primary"));

        // Every role answers to its own name, which is the round trip a sheet depends on.
        foreach (DialogRole role in Enum.GetValues<DialogRole>())
        {
            Assert.Equal(role, DialogRoles.Named(role.Name()));
        }
    }

    [Fact]
    public void ThePinnedValuesAreTheOnesSomethingElseWroteDown()
    {
        // TextRuns keeps these in a plain byte and masks it, so they are BITS and not positions:
        // `EffectParts |= (byte)TextEffectPart.TextEffectOutline`.
        Assert.Equal(1, (int)TextEffectPart.TextEffectOutline);
        Assert.Equal(2, (int)TextEffectPart.TextEffectShadow);
        Assert.Equal(4, (int)TextEffectPart.TextEffectGlow);

        // A key event carries its code as a number and the Shell bridge maps platform key codes
        // onto these, so Unknown is pinned at nothing and the rest follow it in order. A case
        // inserted among them would silently remap every key after it.
        Assert.Equal(0, (int)KeyCode.Unknown);
        Assert.Equal(1, (int)KeyCode.Return);
        Assert.Equal(16, (int)KeyCode.A);
        Assert.Equal(117, (int)KeyCode.Back);
    }

    [Fact]
    public void ASentinelCountsTheCasesBeforeIt()
    {
        // The Beef sized its array of overrides by this, so it has to be the number of real ones:
        // up, down, left, right, next and previous.
        Assert.Equal(6, (int)Node.NavOverride.Count);
        Assert.Equal(0, (int)Node.NavOverride.Up);
        Assert.Equal(5, (int)Node.NavOverride.Previous);

        // The Beef spelt these NavOverrideUp and so on, inside an enum already called
        // NavOverride. C# scopes a case under its type, so the prefix only said it twice, and
        // CA1712 refuses it.
        Assert.Equal(7, Enum.GetValues<Node.NavOverride>().Length);
    }

    [Fact]
    public void TheLongEnumsCarryEveryCase()
    {
        Assert.Equal(118, Enum.GetValues<KeyCode>().Length);
        Assert.Equal(46, Enum.GetValues<EventType>().Length);
        Assert.Equal(38, Enum.GetValues<TextEditCommand>().Length);
        Assert.Equal(32, Enum.GetValues<AccessRole>().Length);
        Assert.Equal(22, Enum.GetValues<MediaFeatureType>().Length);
        Assert.Equal(20, Enum.GetValues<Cursor>().Length);
    }

    [Fact]
    public void TheWidthsAreTheBeefsOwn()
    {
        // A key code travels as a 32 bit number and a mouse button with it; most of the rest are
        // bytes, and the few the Beef left unsized are ints as C# makes them.
        Assert.Equal(typeof(uint), Enum.GetUnderlyingType(typeof(KeyCode)));
        Assert.Equal(typeof(uint), Enum.GetUnderlyingType(typeof(EventType)));
        Assert.Equal(typeof(uint), Enum.GetUnderlyingType(typeof(MouseButton)));
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(DialogRole)));
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(Cursor)));
        Assert.Equal(typeof(int), Enum.GetUnderlyingType(typeof(SortOrder)));
    }
}
