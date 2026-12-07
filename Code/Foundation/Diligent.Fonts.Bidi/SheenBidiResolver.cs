using System;

using static SheenBidi.SheenBidiNative;
using SBCodepointSequence = SheenBidi.SBCodepointSequence;
using SBLevel = SheenBidi.SBLevel;
using SBStringEncoding = SheenBidi.SBStringEncoding;

namespace Diligent.Fonts.Bidi;

/// The Unicode bidirectional algorithm behind IBidiResolver: SheenBidi resolves a paragraph's
/// levels from UTF-32, one level per character as clusters count them, making and releasing its
/// objects per call so one resolver serves every shaper and thread. No SheenBidi type crosses
/// this interface.
public sealed unsafe class SheenBidiResolver : IBidiResolver
{
    public void Resolve(ReadOnlySpan<uint> codepoints, TextDirection baseDirection,
        BidiLevels outLevels)
    {
        ArgumentNullException.ThrowIfNull(outLevels);

        outLevels.Levels.Clear();
        outLevels.ParagraphLevel = (baseDirection == TextDirection.RightToLeft) ? (byte)1 : (byte)0;
        if (codepoints.IsEmpty)
        {
            return;
        }

        fixed (uint* buffer = codepoints)
        {
            SBCodepointSequence sequence = new SBCodepointSequence
            {
                stringEncoding = SBStringEncoding.UTF32,
                stringBuffer = buffer,
                stringLength = (nuint)codepoints.Length,
            };

            void* algorithm = SBAlgorithmCreate(&sequence);
            if (algorithm == null)
            {
                return;
            }

            try
            {
                SBLevel baseLevel = baseDirection switch
                {
                    TextDirection.LeftToRight => 0,
                    TextDirection.RightToLeft => (SBLevel)1,
                    _ => SBLevel.DefaultLtr,
                };

                void* paragraph = SBAlgorithmCreateParagraph(algorithm, 0,
                    (nuint)codepoints.Length, baseLevel);
                if (paragraph == null)
                {
                    return;
                }

                try
                {
                    outLevels.ParagraphLevel = (byte)SBParagraphGetBaseLevel(paragraph);
                    int length = (int)SBParagraphGetLength(paragraph);
                    byte* levels = SBParagraphGetLevelsPtr(paragraph);
                    for (int i = 0; i < codepoints.Length; i++)
                    {
                        // Past the paragraph's own length (a separator inside the text, which
                        // this interface says there is not): the paragraph's level stands.
                        outLevels.Levels.Add((i < length) ? levels[i] : outLevels.ParagraphLevel);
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
}

/// Installs the SheenBidi resolver behind BidiResolverFactory.
public static class BidiAlgorithm
{
    private static readonly SheenBidiResolver s_resolver = new SheenBidiResolver();

    public static bool IsInstalled => ReferenceEquals(BidiResolverFactory.Resolver, s_resolver);

    /// The resolver itself (one per process, stateless), for a caller that resolves levels.
    public static IBidiResolver Resolver => s_resolver;

    /// Installs the resolver (idempotent): lines shaped after this reorder by their levels.
    public static void Install() => BidiResolverFactory.Install(s_resolver);

    /// Removes it: a line is one run in its request's direction again.
    public static void Uninstall() => BidiResolverFactory.Remove(s_resolver);
}
