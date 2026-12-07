using Xunit;

namespace Diligent.Fonts.Bidi.Tests;

/// The SheenBidi resolver behind IBidiResolver.
///
/// THE BEEF HAD NO SUITE FOR THIS MODULE. It is written here rather than left out, because a
/// module ported with no test is the gap this ledger has already had to correct twice: what the
/// resolver answers is the whole of what the module contributes, and a wrong level reorders a
/// line on screen without failing anything else.
///
/// The binding's own suite pins that SheenBidi works. These pin the engine's side of it: one
/// level per character whatever the paragraph's length, the paragraph level reported, Auto taking
/// its direction from the first strong character, and the install that a shaper reads through.
[Collection(BidiResolverGlobal.Name)]
public class SheenBidiResolverTests
{
    /// U+0627 U+0628 U+062C: alef, beh, jeem.
    private const uint Alef = 0x0627;
    private const uint Beh = 0x0628;
    private const uint Jeem = 0x062C;

    [Fact]
    public void MixedLatinAndArabicResolveOneLevelPerCharacter()
    {
        BidiLevels levels = new BidiLevels();
        uint[] text = ['a', 'b', 'c', ' ', Alef, Beh, Jeem];
        BidiAlgorithm.Resolver.Resolve(text, TextDirection.LeftToRight, levels);

        Assert.Equal(text.Length, levels.Levels.Count);
        Assert.Equal(0, levels.ParagraphLevel);

        // "abc " reads left to right; the Arabic that follows is one level in.
        Assert.Equal<byte[]>([0, 0, 0, 0, 1, 1, 1], [.. levels.Levels]);
    }

    /// Auto has no direction of its own: it takes the first strong character's. That is the
    /// case a resolver gets wrong by defaulting to left to right.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void AutoTakesItsDirectionFromTheFirstStrongCharacter(bool arabicFirst,
        byte paragraph)
    {
        BidiLevels levels = new BidiLevels();
        uint[] text = arabicFirst ? [Alef, Beh, ' ', 'a', 'b'] : ['a', 'b', ' ', Alef, Beh];
        BidiAlgorithm.Resolver.Resolve(text, TextDirection.Auto, levels);

        Assert.Equal(paragraph, levels.ParagraphLevel);
        Assert.Equal(text.Length, levels.Levels.Count);
    }

    /// A right-to-left paragraph of Latin: the paragraph is right to left and the Latin sits one
    /// level in, which is the mirror of the mixed case above.
    [Fact]
    public void ARightToLeftParagraphOfLatinPutsTheLatinOneLevelIn()
    {
        BidiLevels levels = new BidiLevels();
        uint[] text = ['a', 'b', 'c'];
        BidiAlgorithm.Resolver.Resolve(text, TextDirection.RightToLeft, levels);

        Assert.Equal(1, levels.ParagraphLevel);
        Assert.Equal<byte[]>([2, 2, 2], [.. levels.Levels]);
    }

    /// Nothing to resolve: the levels are empty and the paragraph takes the direction asked for,
    /// which is what a shaper reads when a line has no text yet.
    [Theory]
    [InlineData(TextDirection.LeftToRight, 0)]
    [InlineData(TextDirection.RightToLeft, 1)]
    public void NoCodepointsResolveToNoLevelsAndTheDirectionAsked(TextDirection direction,
        byte paragraph)
    {
        BidiLevels levels = new BidiLevels();
        BidiAlgorithm.Resolver.Resolve([], direction, levels);

        Assert.Empty(levels.Levels);
        Assert.Equal(paragraph, levels.ParagraphLevel);
    }

    /// Resolving into a REUSED levels object replaces what was there, which is the whole hazard
    /// of a caller that keeps one per line.
    [Fact]
    public void ResolvingIntoAUsedLevelsObjectReplacesIt()
    {
        BidiLevels levels = new BidiLevels();
        levels.Levels.Add(99);
        levels.ParagraphLevel = 99;

        BidiAlgorithm.Resolver.Resolve(['a', 'b'], TextDirection.LeftToRight, levels);
        Assert.Equal<byte[]>([0, 0], [.. levels.Levels]);
        Assert.Equal(0, levels.ParagraphLevel);
    }

    /// Install puts it where a shaper looks, and Uninstall takes it back: a line shaped with
    /// none installed is one run in its request's direction.
    [Fact]
    public void InstallingAndRemovingItIsWhatAShaperReadsThrough()
    {
        BidiAlgorithm.Uninstall();
        Assert.False(BidiAlgorithm.IsInstalled);
        Assert.Null(BidiResolverFactory.Resolver);

        BidiAlgorithm.Install();
        try
        {
            Assert.True(BidiAlgorithm.IsInstalled);
            Assert.Same(BidiAlgorithm.Resolver, BidiResolverFactory.Resolver);

            // Idempotent: installing again leaves the one resolver there.
            BidiAlgorithm.Install();
            Assert.Same(BidiAlgorithm.Resolver, BidiResolverFactory.Resolver);
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }

        Assert.False(BidiAlgorithm.IsInstalled);
        Assert.Null(BidiResolverFactory.Resolver);
    }
}

/// The resolver slot is process-wide, so the cases that install and remove it cannot run beside
/// each other, nor beside anything else that reads it.
[CollectionDefinition(BidiResolverGlobal.Name)]
public sealed class BidiResolverGlobal
{
    public const string Name = "bidi resolver";
}
