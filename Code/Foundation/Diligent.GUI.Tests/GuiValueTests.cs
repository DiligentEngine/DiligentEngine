using Xunit;

namespace Diligent.GUI.Tests;

/// Reading a loose value and coercing it to what a reflected property wants: the three Beef
/// helpers that came out of DataModel so the generated setters would not have to wait for the
/// cycle.
///
/// NOT PORTED FROM A BEEF SUITE. The Beef checks these through DataModelTests and BindingTests,
/// both of which build a scene. Every generated setter in the module runs through TryCoerce, so a
/// rounding or a parse that goes wrong here goes wrong everywhere, and it is checked directly.
public class GuiValueTests
{
    private enum Size
    {
        Small,
        Large,
    }

    [Fact]
    public void ANumberIsReadFromAnyOfTheNumericTypes()
    {
        Assert.True(GuiValue.TryNumber(2.5, out double fromDouble));
        Assert.Equal(2.5, fromDouble);

        Assert.True(GuiValue.TryNumber(0.5f, out double fromFloat));
        Assert.Equal(0.5, fromFloat);

        Assert.True(GuiValue.TryNumber(7, out double fromInt));
        Assert.Equal(7.0, fromInt);

        Assert.True(GuiValue.TryNumber(7L, out double fromLong));
        Assert.Equal(7.0, fromLong);

        Assert.True(GuiValue.TryNumber(7u, out double fromUint));
        Assert.Equal(7.0, fromUint);

        Assert.True(GuiValue.TryNumber(7ul, out double fromUlong));
        Assert.Equal(7.0, fromUlong);

        // A bool counts as one or nothing, which is what lets a checkbox bind to an int.
        Assert.True(GuiValue.TryNumber(true, out double fromTrue));
        Assert.Equal(1.0, fromTrue);
        Assert.True(GuiValue.TryNumber(false, out double fromFalse));
        Assert.Equal(0.0, fromFalse);

        // Text is not a number until something parses it, and nothing is not a number at all.
        Assert.False(GuiValue.TryNumber("7", out double fromText));
        Assert.Equal(0.0, fromText);
        Assert.False(GuiValue.TryNumber(null, out _));
        Assert.False(GuiValue.TryNumber(Size.Large, out _));
    }

    [Fact]
    public void AValueFormatsForDisplay()
    {
        Assert.Equal("hello", GuiValue.Format("hello"));
        Assert.Equal("true", GuiValue.Format(true));
        Assert.Equal("false", GuiValue.Format(false));
        Assert.Equal("12", GuiValue.Format(12));
        Assert.Equal("-12", GuiValue.Format(-12L));

        // A whole number carries no fraction, however it was typed.
        Assert.Equal("3", GuiValue.Format(3.0));
        Assert.Equal("3", GuiValue.Format(3.0f));

        // A float renders in ITS OWN shortest form, not its widening's: 0.4f read as a double is
        // 0.4000000059604645, and that is not what a sheet should show.
        Assert.Equal("0.4", GuiValue.Format(0.4f));
        Assert.Equal("0.5", GuiValue.Format(0.5));

        Assert.Equal(string.Empty, GuiValue.Format(null));
        Assert.Equal(string.Empty, GuiValue.Format(Size.Large));
    }

    [Fact]
    public void AnythingCoercesToText()
    {
        Assert.True(GuiValue.TryCoerce(12, typeof(string), out object? text));
        Assert.Equal("12", text);

        Assert.True(GuiValue.TryCoerce(0.4f, typeof(string), out object? number));
        Assert.Equal("0.4", number);

        Assert.True(GuiValue.TryCoerce(true, typeof(string), out object? flag));
        Assert.Equal("true", flag);
    }

    [Fact]
    public void AValueOfTheTypeAskedForPassesThrough()
    {
        Assert.True(GuiValue.TryCoerce(2.5f, typeof(float), out object? same));
        Assert.Equal(2.5f, same);

        // Including an enum, which is the only way an enum property is set: markup names a case
        // in text and the case is looked up in the property's own list, rather than guessed at
        // from a number here. That is the Beef's behaviour and not an omission.
        Assert.True(GuiValue.TryCoerce(Size.Large, typeof(Size), out object? size));
        Assert.Equal(Size.Large, size);
        Assert.False(GuiValue.TryCoerce(1, typeof(Size), out _));
        Assert.False(GuiValue.TryCoerce("Large", typeof(Size), out _));
    }

    [Fact]
    public void NumbersCoerceAmongTheNumericTypesAndRoundToTheNearest()
    {
        Assert.True(GuiValue.TryCoerce(2.5, typeof(float), out object? asFloat));
        Assert.Equal(2.5f, asFloat);

        Assert.True(GuiValue.TryCoerce(2, typeof(double), out object? asDouble));
        Assert.Equal(2.0, asDouble);

        // To the nearest rather than toward zero, away from zero on each side.
        Assert.True(GuiValue.TryCoerce(2.6, typeof(int), out object? up));
        Assert.Equal(3, up);
        Assert.True(GuiValue.TryCoerce(2.4, typeof(int), out object? down));
        Assert.Equal(2, down);
        Assert.True(GuiValue.TryCoerce(-2.6, typeof(int), out object? negative));
        Assert.Equal(-3, negative);

        Assert.True(GuiValue.TryCoerce(5.0, typeof(long), out object? asLong));
        Assert.Equal(5L, asLong);

        // An unsigned target takes nothing below zero, as the Beef clamped it.
        Assert.True(GuiValue.TryCoerce(-5.0, typeof(uint), out object? asUint));
        Assert.Equal(0u, asUint);
        Assert.True(GuiValue.TryCoerce(-5.0, typeof(ulong), out object? asUlong));
        Assert.Equal(0ul, asUlong);
        Assert.True(GuiValue.TryCoerce(5.0, typeof(uint), out object? positive));
        Assert.Equal(5u, positive);

        // And a number is a bool by whether it is anything.
        Assert.True(GuiValue.TryCoerce(2, typeof(bool), out object? set));
        Assert.Equal(true, set);
        Assert.True(GuiValue.TryCoerce(0, typeof(bool), out object? clear));
        Assert.Equal(false, clear);
    }

    [Fact]
    public void TextCoercesToANumberOrABool()
    {
        // The double 0.4 narrows to the nearest float, which is 0.4f exactly.
        Assert.True(GuiValue.TryCoerce("0.4", typeof(float), out object? parsed));
        Assert.Equal(0.4f, parsed);

        // Surrounding space is trimmed, as an attribute's value tends to carry it.
        Assert.True(GuiValue.TryCoerce("  7  ", typeof(int), out object? spaced));
        Assert.Equal(7, spaced);

        Assert.True(GuiValue.TryCoerce("true", typeof(bool), out object? yes));
        Assert.Equal(true, yes);
        Assert.True(GuiValue.TryCoerce(" false ", typeof(bool), out object? no));
        Assert.Equal(false, no);

        // Only those two words, and a number that does not parse is not a number.
        Assert.False(GuiValue.TryCoerce("yes", typeof(bool), out _));
        Assert.False(GuiValue.TryCoerce("a word", typeof(int), out _));
    }

    [Fact]
    public void NothingCoercesToNothingAndAnUnknownTargetFails()
    {
        // A null value converts to nothing at all, text included, which is where the Beef
        // returned an empty Variant and its caller read HasValue.
        Assert.False(GuiValue.TryCoerce(null, typeof(string), out object? fromNull));
        Assert.Null(fromNull);
        Assert.False(GuiValue.TryCoerce(null, typeof(int), out _));

        Assert.False(GuiValue.TryCoerce(7, typeof(GuiValueTests), out object? unknown));
        Assert.Null(unknown);
    }
}
