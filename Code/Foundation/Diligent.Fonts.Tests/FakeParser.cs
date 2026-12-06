using System;
using Diligent.Core;
using Diligent.Core.IO;

namespace Diligent.Fonts.Tests;

/// A parser that claims ".fake" and turns any input at all into a StubFont.
///
/// Standing in for a real backend keeps these tests on the seam itself: registration, extension
/// routing and ownership, with no rasteriser in the way. Disposable, and counting, because
/// ownership is the thing under test: the registry disposes what it still holds and must not touch
/// what was taken back out.
public sealed class FakeParser : IFontParser, IDisposable
{
    private static readonly string[] Extensions = [".fake"];

    public int Disposals { get; private set; }

    public ReadOnlySpan<string> SupportedExtensions => Extensions;

    public bool SupportsExtension(ReadOnlySpan<char> fileExtension) =>
        fileExtension.SequenceEqual(".fake");

    public Result<IFont, FontLoadResult> ParseFromStream(IStream stream, FontLoadOptions options) =>
        Result<IFont, FontLoadResult>.Ok(new StubFont());

    public Result<IFont, FontLoadResult> ParseFromMemory(ReadOnlySpan<byte> data,
        FontLoadOptions options) => Result<IFont, FontLoadResult>.Ok(new StubFont());

    public Result<IFont, FontLoadResult> ParseFromFile(string filePath, FontLoadOptions options) =>
        Result<IFont, FontLoadResult>.Ok(new StubFont());

    public void Dispose() => Disposals++;
}
