using Xunit;

namespace Diligent.Shell.Web.Tests;

/// The DOM code to KeyCode table, which is 122 lines of mapping and the one part of this shell
/// where a mistake is SILENT: a wrong entry binds the wrong key and nothing reports it.
///
/// The runs are checked at both ends and in the middle rather than exhaustively, because what can
/// break is the arithmetic (a wrong base, an off by one); the named keys are checked one by one,
/// because each is its own table entry and nothing relates them.
public sealed class WebKeyMapTests
{
    [Theory]
    [InlineData("KeyA", KeyCode.A)]
    [InlineData("KeyM", KeyCode.M)]
    [InlineData("KeyZ", KeyCode.Z)]
    public void ALetterRunMapsFromItsBase(string code, KeyCode expected) =>
        Assert.Equal(expected, WebKeyMap.FromDom(code));

    [Theory]
    [InlineData("Digit0", KeyCode.Num0)]
    [InlineData("Digit5", KeyCode.Num5)]
    [InlineData("Digit9", KeyCode.Num9)]
    public void ADigitRunMapsFromItsBase(string code, KeyCode expected) =>
        Assert.Equal(expected, WebKeyMap.FromDom(code));

    [Theory]
    [InlineData("Numpad0", KeyCode.Keypad0)]
    [InlineData("Numpad7", KeyCode.Keypad7)]
    [InlineData("Numpad9", KeyCode.Keypad9)]
    public void AKeypadDigitRunMapsFromItsBase(string code, KeyCode expected) =>
        Assert.Equal(expected, WebKeyMap.FromDom(code));

    /// The function keys are the only run with a VARIABLE LENGTH name, so one and two digit
    /// forms both have to parse and the two digit one must not be read as the one digit one.
    [Theory]
    [InlineData("F1", KeyCode.F1)]
    [InlineData("F9", KeyCode.F9)]
    [InlineData("F10", KeyCode.F10)]
    [InlineData("F12", KeyCode.F12)]
    [InlineData("F24", KeyCode.F24)]
    public void AFunctionKeyParsesOneOrTwoDigits(string code, KeyCode expected) =>
        Assert.Equal(expected, WebKeyMap.FromDom(code));

    /// Past the end of each run, and the shapes that look like a run but are not: every one is
    /// Unknown rather than something adjacent, which is what a wrong bound would give.
    [Theory]
    [InlineData("")]
    [InlineData("F0")]
    [InlineData("F25")]
    [InlineData("F100")]
    [InlineData("Key")]
    [InlineData("Key1")]
    [InlineData("Keya")]
    [InlineData("KeyAA")]
    [InlineData("DigitA")]
    [InlineData("Digit10")]
    [InlineData("NumpadA")]
    [InlineData("Enter2")]
    [InlineData("nonsense")]
    public void WhatIsNotAKeyIsUnknown(string code) =>
        Assert.Equal(KeyCode.Unknown, WebKeyMap.FromDom(code));

    /// Each named key is its own table entry, so each is its own row. The DOM's own spelling,
    /// which differs from ours in several places: Enter is Return, Equal is Equals, Quote is
    /// Apostrophe, Backquote is Grave.
    [Theory]
    [InlineData("Space", KeyCode.Space)]
    [InlineData("Enter", KeyCode.Return)]
    [InlineData("Escape", KeyCode.Escape)]
    [InlineData("Backspace", KeyCode.Backspace)]
    [InlineData("Tab", KeyCode.Tab)]
    [InlineData("Minus", KeyCode.Minus)]
    [InlineData("Equal", KeyCode.Equals)]
    [InlineData("BracketLeft", KeyCode.LeftBracket)]
    [InlineData("BracketRight", KeyCode.RightBracket)]
    [InlineData("Backslash", KeyCode.Backslash)]
    [InlineData("Semicolon", KeyCode.Semicolon)]
    [InlineData("Quote", KeyCode.Apostrophe)]
    [InlineData("Backquote", KeyCode.Grave)]
    [InlineData("Comma", KeyCode.Comma)]
    [InlineData("Period", KeyCode.Period)]
    [InlineData("Slash", KeyCode.Slash)]
    [InlineData("CapsLock", KeyCode.CapsLock)]
    [InlineData("ArrowRight", KeyCode.Right)]
    [InlineData("ArrowLeft", KeyCode.Left)]
    [InlineData("ArrowDown", KeyCode.Down)]
    [InlineData("ArrowUp", KeyCode.Up)]
    [InlineData("Insert", KeyCode.Insert)]
    [InlineData("Home", KeyCode.Home)]
    [InlineData("PageUp", KeyCode.PageUp)]
    [InlineData("Delete", KeyCode.Delete)]
    [InlineData("End", KeyCode.End)]
    [InlineData("PageDown", KeyCode.PageDown)]
    [InlineData("ContextMenu", KeyCode.Menu)]
    [InlineData("BrowserBack", KeyCode.Back)]
    [InlineData("NumpadEnter", KeyCode.KeypadEnter)]
    [InlineData("NumpadAdd", KeyCode.KeypadPlus)]
    [InlineData("NumpadSubtract", KeyCode.KeypadMinus)]
    [InlineData("NumpadMultiply", KeyCode.KeypadMultiply)]
    [InlineData("NumpadDivide", KeyCode.KeypadDivide)]
    [InlineData("NumpadDecimal", KeyCode.KeypadDecimal)]
    [InlineData("PrintScreen", KeyCode.PrintScreen)]
    [InlineData("ScrollLock", KeyCode.ScrollLock)]
    [InlineData("Pause", KeyCode.Pause)]
    [InlineData("NumLock", KeyCode.NumLock)]
    public void ANamedKeyMapsToItsOwnCode(string code, KeyCode expected) =>
        Assert.Equal(expected, WebKeyMap.FromDom(code));

    /// The sided modifiers, which are the only named keys the DOM DOES distinguish sides for,
    /// unlike the modifier FLAGS below.
    [Theory]
    [InlineData("ControlLeft", KeyCode.LeftCtrl)]
    [InlineData("ControlRight", KeyCode.RightCtrl)]
    [InlineData("ShiftLeft", KeyCode.LeftShift)]
    [InlineData("ShiftRight", KeyCode.RightShift)]
    [InlineData("AltLeft", KeyCode.LeftAlt)]
    [InlineData("AltRight", KeyCode.RightAlt)]
    [InlineData("MetaLeft", KeyCode.LeftGui)]
    [InlineData("MetaRight", KeyCode.RightGui)]
    public void ASidedModifierKeepsItsSide(string code, KeyCode expected) =>
        Assert.Equal(expected, WebKeyMap.FromDom(code));

    [Fact]
    public void NoModifierHeldIsNone() =>
        Assert.Equal(KeyModifiers.None, WebKeyMap.Modifiers(false, false, false, false));

    /// The DOM reports the modifier FLAGS without sides, so each one sets its unsided bit and a
    /// binding asking for a specific side cannot be served at all. That is the documented
    /// limitation, so it is asserted rather than left to a comment.
    [Theory]
    [InlineData(true, false, false, false, KeyModifiers.Ctrl)]
    [InlineData(false, true, false, false, KeyModifiers.Shift)]
    [InlineData(false, false, true, false, KeyModifiers.Alt)]
    [InlineData(false, false, false, true, KeyModifiers.Gui)]
    public void EachModifierFlagSetsItsOwnBit(bool ctrl, bool shift, bool alt, bool meta,
        KeyModifiers expected) =>
        Assert.Equal(expected, WebKeyMap.Modifiers(ctrl, shift, alt, meta));

    [Fact]
    public void ModifiersCombine()
    {
        KeyModifiers all = WebKeyMap.Modifiers(true, true, true, true);
        Assert.Equal(
            KeyModifiers.Ctrl | KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Gui, all);
    }
}
