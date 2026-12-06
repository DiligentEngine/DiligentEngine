using System;
using Diligent.Core;
using Diligent.Core.IO;

namespace Diligent.Fonts;

/// Turns the bytes of a source format font (TTF, OTF) into something queryable.
///
/// Half of the backend seam, and the reason Fonts names no format: a backend registers a parser
/// and a baker, and the factories route by extension. A baked `.font` resource skips this
/// entirely, being already a finished font and atlas pair.
public interface IFontParser
{
    /// The extensions this parser claims, WITH their dots.
    ReadOnlySpan<string> SupportedExtensions { get; }

    bool SupportsExtension(ReadOnlySpan<char> fileExtension);

    /// The canonical entry point: a BORROWED stream, not retained past the call. Engine and
    /// packaged game callers should prefer this, since it is the one that goes through the virtual
    /// file system.
    Result<IFont, FontLoadResult> ParseFromStream(IStream stream, FontLoadOptions options);

    Result<IFont, FontLoadResult> ParseFromMemory(ReadOnlySpan<byte> data,
        FontLoadOptions options);

    /// Straight from disk, which only a tool or a test should be doing.
    Result<IFont, FontLoadResult> ParseFromFile(string filePath, FontLoadOptions options);
}
