using System;
using System.Buffers;
using System.IO;
using Diligent.Core.IO;
using Diligent.Core;

namespace Diligent.Fonts.TrueType;

/// Parses TrueType, OpenType and collection files into a queryable font.
public sealed class TrueTypeFontParser : IFontParser
{
    public ReadOnlySpan<string> SupportedExtensions => TrueTypeCommon.Extensions;

    public bool SupportsExtension(ReadOnlySpan<char> fileExtension)
        => TrueTypeCommon.IsSupportedExtension(fileExtension);

    /// The canonical entry point. Reads the WHOLE stream: stb_truetype indexes into the bytes
    /// rather than streaming them, so there is nothing to gain by reading in pieces and the font
    /// would have to hold the stream open for its whole life.
    public Result<IFont, FontLoadResult> ParseFromStream(IStream stream, FontLoadOptions options)
    {
        if (stream is null)
        {
            return Result<IFont, FontLoadResult>.Fail(FontLoadResult.FileNotFound);
        }

        long size = stream.Size();
        if (size <= 0)
        {
            return Result<IFont, FontLoadResult>.Fail(FontLoadResult.InvalidFormat);
        }

        // Rented rather than allocated: the font copies what it keeps, so this buffer is dead
        // the moment Adopt returns and a font file is large enough to be worth not collecting.
        byte[] buffer = ArrayPool<byte>.Shared.Rent((int)size);
        try
        {
            if (stream.Read(buffer.AsSpan(0, (int)size)) != (int)size)
            {
                return Result<IFont, FontLoadResult>.Fail(FontLoadResult.CorruptedData);
            }

            return Adopt(buffer.AsSpan(0, (int)size), options);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public Result<IFont, FontLoadResult> ParseFromMemory(ReadOnlySpan<byte> data,
        FontLoadOptions options)
    {
        if (data.IsEmpty)
        {
            return Result<IFont, FontLoadResult>.Fail(FontLoadResult.InvalidFormat);
        }

        return Adopt(data, options);
    }

    /// Straight from disk, which only a tool or a test should be doing.
    public Result<IFont, FontLoadResult> ParseFromFile(string filePath, FontLoadOptions options)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            return Result<IFont, FontLoadResult>.Fail(FontLoadResult.FileNotFound);
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(filePath);
        }
        catch (IOException)
        {
            return Result<IFont, FontLoadResult>.Fail(FontLoadResult.FileNotFound);
        }
        catch (UnauthorizedAccessException)
        {
            return Result<IFont, FontLoadResult>.Fail(FontLoadResult.FileNotFound);
        }

        return Adopt(bytes, options);
    }

    /// Hands the bytes to a font, which COPIES them into memory of its own.
    ///
    /// The Beef passed ownership of a heap list and freed it again on every rejected file, which
    /// was the one thing this method had to get right. Nothing is owned here, so a failure
    /// disposes the half-built font and there is no buffer left behind.
    private static Result<IFont, FontLoadResult> Adopt(ReadOnlySpan<byte> bytes,
        FontLoadOptions options)
    {
        TrueTypeFont font = new TrueTypeFont();
        FontLoadResult result = font.Initialize(bytes, options.PixelHeight);
        if (result != FontLoadResult.Success)
        {
            font.Dispose();
            return Result<IFont, FontLoadResult>.Fail(result);
        }

        return Result<IFont, FontLoadResult>.Ok(font);
    }
}
