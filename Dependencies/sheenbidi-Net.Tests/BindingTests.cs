using Xunit;

using static SheenBidi.SheenBidiNative;

namespace SheenBidi.Tests;

/// Drives the binding end to end against the real library.
///
/// The Beef's probe checked two things and they are both here: "abc " then three Arabic letters
/// resolve to a left-to-right paragraph whose Arabic sits at level 1, and a paragraph with no
/// strong character takes whichever base level it was given. Those two between them prove the
/// library linked, the sequence struct's layout matches, and the levels pointer is read right.
///
/// The rest is what a binding should pin that a probe would not bother with: the handles are
/// released in the right order, a paragraph shorter than the text stops where it is told, and
/// a run of pure Arabic is right to left throughout.
public unsafe class BindingTests
{
    /// U+0627 U+0628 U+062C: alef, beh, jeem.
    private static readonly uint[] Arabic = [0x0627, 0x0628, 0x062C];

    [Fact]
    public void MixedLatinAndArabicResolveToTheLevelsTheAlgorithmSays()
    {
        uint[] text = ['a', 'b', 'c', ' ', Arabic[0], Arabic[1], Arabic[2]];
        fixed (uint* buffer = text)
        {
            SBCodepointSequence sequence = new SBCodepointSequence
            {
                stringEncoding = SBStringEncoding.UTF32,
                stringBuffer = buffer,
                stringLength = (nuint)text.Length,
            };

            void* algorithm = SBAlgorithmCreate(&sequence);
            Assert.True(algorithm != null);
            try
            {
                void* paragraph = SBAlgorithmCreateParagraph(algorithm, 0,
                    (nuint)text.Length, SBLevel.DefaultLtr);
                Assert.True(paragraph != null);
                try
                {
                    Assert.Equal((nuint)7, SBParagraphGetLength(paragraph));

                    // A left-to-right paragraph: its base level is even.
                    Assert.Equal(0, (byte)SBParagraphGetBaseLevel(paragraph));

                    byte* levels = SBParagraphGetLevelsPtr(paragraph);
                    Assert.True(levels != null);

                    // "abc " reads left to right; the Arabic that follows is one level in.
                    for (int i = 0; i < 4; i++)
                    {
                        Assert.Equal(0, levels[i]);
                    }

                    for (int i = 4; i < 7; i++)
                    {
                        Assert.Equal(1, levels[i]);
                    }
                }
                finally
                {
                    SBParagraphRelease(paragraph);
                }
            }
            finally
            {
                SBAlgorithmRelease(algorithm);
            }
        }
    }

    /// With no strong character the paragraph has nothing to take its direction from, so the
    /// base level it was given is the one it keeps. That is what the two Default levels are for,
    /// and it is the case a resolver gets wrong by passing a plain 0 or 1.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void ANeutralParagraphTakesTheBaseLevelItIsGiven(bool rightToLeft, byte expected)
    {
        uint[] text = ['7'];
        fixed (uint* buffer = text)
        {
            SBCodepointSequence sequence = new SBCodepointSequence
            {
                stringEncoding = SBStringEncoding.UTF32,
                stringBuffer = buffer,
                stringLength = 1,
            };

            void* algorithm = SBAlgorithmCreate(&sequence);
            try
            {
                void* paragraph = SBAlgorithmCreateParagraph(algorithm, 0, 1,
                    rightToLeft ? SBLevel.DefaultRtl : SBLevel.DefaultLtr);
                try
                {
                    Assert.Equal(expected, (byte)SBParagraphGetBaseLevel(paragraph));
                }
                finally
                {
                    SBParagraphRelease(paragraph);
                }
            }
            finally
            {
                SBAlgorithmRelease(algorithm);
            }
        }
    }

    /// A run of nothing but Arabic is right to left throughout, and its base level says so
    /// without being told.
    [Fact]
    public void PureArabicIsRightToLeftThroughout()
    {
        fixed (uint* buffer = Arabic)
        {
            SBCodepointSequence sequence = new SBCodepointSequence
            {
                stringEncoding = SBStringEncoding.UTF32,
                stringBuffer = buffer,
                stringLength = (nuint)Arabic.Length,
            };

            void* algorithm = SBAlgorithmCreate(&sequence);
            try
            {
                void* paragraph = SBAlgorithmCreateParagraph(algorithm, 0,
                    (nuint)Arabic.Length, SBLevel.DefaultLtr);
                try
                {
                    Assert.Equal(1, (byte)SBParagraphGetBaseLevel(paragraph));
                    byte* levels = SBParagraphGetLevelsPtr(paragraph);
                    for (int i = 0; i < Arabic.Length; i++)
                    {
                        Assert.Equal(1, levels[i]);
                    }
                }
                finally
                {
                    SBParagraphRelease(paragraph);
                }
            }
            finally
            {
                SBAlgorithmRelease(algorithm);
            }
        }
    }

    /// A paragraph asked for fewer code units than the text holds stops where it was told, which
    /// is how a caller walks a text paragraph by paragraph.
    [Fact]
    public void AParagraphStopsAtTheLengthItWasAskedFor()
    {
        uint[] text = ['a', 'b', 'c', '\n', 'd', 'e'];
        fixed (uint* buffer = text)
        {
            SBCodepointSequence sequence = new SBCodepointSequence
            {
                stringEncoding = SBStringEncoding.UTF32,
                stringBuffer = buffer,
                stringLength = (nuint)text.Length,
            };

            void* algorithm = SBAlgorithmCreate(&sequence);
            try
            {
                // The newline ends the paragraph, so the first one is "abc\n".
                void* first = SBAlgorithmCreateParagraph(algorithm, 0, (nuint)text.Length,
                    SBLevel.DefaultLtr);
                try
                {
                    Assert.Equal((nuint)4, SBParagraphGetLength(first));
                }
                finally
                {
                    SBParagraphRelease(first);
                }

                // And the next starts after it.
                void* second = SBAlgorithmCreateParagraph(algorithm, 4, 2, SBLevel.DefaultLtr);
                try
                {
                    Assert.Equal((nuint)2, SBParagraphGetLength(second));
                }
                finally
                {
                    SBParagraphRelease(second);
                }
            }
            finally
            {
                SBAlgorithmRelease(algorithm);
            }
        }
    }
}
