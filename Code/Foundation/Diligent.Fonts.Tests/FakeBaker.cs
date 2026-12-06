using System;
using Diligent.Core;

namespace Diligent.Fonts.Tests;

/// A baker that claims ".fake" and bakes anything into a StubAtlas.
public sealed class FakeBaker : IFontAtlasBaker, IDisposable
{
    private static readonly string[] Extensions = [".fake"];

    public int Disposals { get; private set; }

    public ReadOnlySpan<string> SupportedExtensions => Extensions;

    public bool SupportsExtension(ReadOnlySpan<char> fileExtension) =>
        fileExtension.SequenceEqual(".fake");

    public bool CanBake(IFont font) => true;

    public Result<IFontAtlas, FontLoadResult> Bake(IFont font, FontLoadOptions options) =>
        Result<IFontAtlas, FontLoadResult>.Ok(new StubAtlas());

    public void Dispose() => Disposals++;
}
