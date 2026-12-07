using System.Runtime.InteropServices;

namespace SheenBidi;

/*
 * SheenBidi - the Unicode bidirectional algorithm.
 *
 * Source: https://github.com/Tehreer/SheenBidi
 * Version: 3.0.0
 * License: Apache-2.0 (sheenbidi/LICENSE). The project ships no NOTICE file.
 *
 * A C API, bound directly. This declares only what the engine's bidi resolver calls: an
 * algorithm over a codepoint sequence, a paragraph from it, and the paragraph's resolved
 * levels. Nothing above the engine's own bidi interface sees these types.
 *
 * The two handle types are OPAQUE: the Beef declared empty [CRepr] structs and passed pointers
 * to them, and these are the same, declared so a signature says which handle it takes rather
 * than taking any pointer at all.
 */

/// An embedding level: even reads left to right, odd right to left.
public enum SBLevel : byte
{
    Invalid = 0xFF,
    Max = 125,

    /// The base level is 0 (left to right) when the paragraph has no strong character.
    DefaultLtr = 0xFE,

    /// The base level is 1 (right to left) when the paragraph has no strong character.
    DefaultRtl = 0xFD,
}

public enum SBStringEncoding : uint
{
    UTF8 = 0,
    UTF16 = 1,
    UTF32 = 2,
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct SBCodepointSequence
{
    public SBStringEncoding stringEncoding;

    /// BORROWED for the algorithm's lifetime.
    public void* stringBuffer;

    /// In code units of the encoding.
    public nuint stringLength;
}

public static unsafe partial class SheenBidiNative
{
    private const string LibraryName = "sheenbidi";

    [LibraryImport(LibraryName)]
    public static partial void* SBAlgorithmCreate(SBCodepointSequence* codepointSequence);

    [LibraryImport(LibraryName)]
    public static partial void SBAlgorithmRelease(void* algorithm);

    /// The paragraph from `paragraphOffset`, up to `suggestedLength` code units or its end.
    [LibraryImport(LibraryName)]
    public static partial void* SBAlgorithmCreateParagraph(void* algorithm,
        nuint paragraphOffset, nuint suggestedLength, SBLevel baseLevel);

    [LibraryImport(LibraryName)]
    public static partial nuint SBParagraphGetLength(void* paragraph);

    [LibraryImport(LibraryName)]
    public static partial SBLevel SBParagraphGetBaseLevel(void* paragraph);

    /// One level per code unit of the paragraph. BORROWED from the paragraph.
    [LibraryImport(LibraryName)]
    public static partial byte* SBParagraphGetLevelsPtr(void* paragraph);

    [LibraryImport(LibraryName)]
    public static partial void SBParagraphRelease(void* paragraph);
}
