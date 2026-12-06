using Xunit;

namespace Diligent.I18N.Tests;

/// Plural rules in CLDR's integer syntax: parsed once, then evaluated per count.
public class PluralRuleTests
{
    [Fact]
    public void EnglishsRuleOneAndOther()
    {
        PluralRule rule = new PluralRule();
        Assert.True(rule.Parse("one: n = 1"));
        Assert.Equal(PluralCategory.Other, rule.CategoryOf(0));
        Assert.Equal(PluralCategory.One, rule.CategoryOf(1));
        Assert.Equal(PluralCategory.Other, rule.CategoryOf(2));
        Assert.True(rule.Uses(PluralCategory.One));
        Assert.True(rule.Uses(PluralCategory.Other));
        Assert.False(rule.Uses(PluralCategory.Few));
    }

    /// Russian's rule, as data.
    [Fact]
    public void ARuleWithModuloRangesAndOr()
    {
        PluralRule rule = new PluralRule();
        Assert.True(rule.Parse("one: n % 10 = 1 and n % 100 != 11; "
            + "few: n % 10 = 2..4 and n % 100 != 12..14; "
            + "many: n % 10 = 0 or n % 10 = 5..9 or n % 100 = 11..14; "
            + "other:"));
        Assert.Equal(PluralCategory.One, rule.CategoryOf(1));
        Assert.Equal(PluralCategory.One, rule.CategoryOf(21));
        Assert.Equal(PluralCategory.Many, rule.CategoryOf(11));
        Assert.Equal(PluralCategory.Few, rule.CategoryOf(2));
        Assert.Equal(PluralCategory.Few, rule.CategoryOf(22));
        Assert.Equal(PluralCategory.Many, rule.CategoryOf(12));
        Assert.Equal(PluralCategory.Many, rule.CategoryOf(5));
        Assert.Equal(PluralCategory.Many, rule.CategoryOf(25));

        // A negative count counts as its magnitude.
        Assert.Equal(PluralCategory.One, rule.CategoryOf(-1));
    }

    [Fact]
    public void AnEmptyRuleCountsEverythingAsOtherAndAListOfValuesAndRanges()
    {
        PluralRule none = new PluralRule();
        Assert.True(none.Parse(""));
        Assert.Equal(PluralCategory.Other, none.CategoryOf(1));

        PluralRule list = new PluralRule();
        Assert.True(list.Parse("few: n = 3, 5..7, 10"));
        Assert.Equal(PluralCategory.Few, list.CategoryOf(3));
        Assert.Equal(PluralCategory.Few, list.CategoryOf(6));
        Assert.Equal(PluralCategory.Few, list.CategoryOf(10));
        Assert.Equal(PluralCategory.Other, list.CategoryOf(4));
    }

    /// Refused with where, and the old rule stays.
    [Fact]
    public void ARuleThatDoesNotParseIsRefused()
    {
        PluralRule rule = new PluralRule();
        Assert.True(rule.Parse("one: n = 1"));
        PluralRuleError error = new PluralRuleError();
        Assert.False(rule.Parse("one: n == 1", error));
        Assert.Equal(8, error.Position); // the second =, where a number was due
        Assert.False(rule.Parse("some: n = 1", error));
        Assert.Equal(0, error.Position);
        Assert.False(rule.Parse("one: x = 1", error));
        Assert.False(rule.Parse("one: n = 4..2", error));
        Assert.False(rule.Parse("one: n = 1; one: n = 2", error));
        Assert.False(rule.Parse("one: n % 0 = 1", error));
        Assert.Equal("one: n = 1", rule.Source); // unchanged
        Assert.Equal(PluralCategory.One, rule.CategoryOf(1));
    }
}
