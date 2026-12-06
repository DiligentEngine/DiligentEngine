using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;

namespace Diligent.Fonts;

/// The registered parsers, and dispatch to them by file extension.
///
/// Process global on purpose: a backend registers itself once at startup and every font load in
/// the process routes through the same table, which is what lets Fonts name no format and a game
/// link only the formats it ships.
///
/// The registry OWNS what is registered, which here means Shutdown DISPOSES what it still holds:
/// a parser wraps a native rasteriser's state, and the Beef deleted them. Unregister hands
/// ownership back, so Shutdown must not dispose what was taken out.
public static class FontParserFactory
{
    private static readonly List<IFontParser> Parsers = [];

    public static int ParserCount => Parsers.Count;

    public static bool HasParsers => Parsers.Count > 0;

    /// Registering the same parser twice is ignored rather than an error, so a module brought up
    /// twice does not get consulted twice, and does not get disposed twice.
    public static void RegisterParser(IFontParser? parser)
    {
        if (parser is null)
        {
            return;
        }

        foreach (IFontParser existing in Parsers)
        {
            if (ReferenceEquals(existing, parser))
            {
                return;
            }
        }

        Parsers.Add(parser);
    }

    /// Takes a parser back out AND gives ownership back: the caller disposes it.
    ///
    /// Returns whether it was actually in the table, which is how a caller knows ownership came
    /// back. False means somebody already emptied the registry, which disposed it, and disposing
    /// again is the caller's own business rather than this registry's.
    public static bool UnregisterParser(IFontParser parser)
    {
        for (int i = 0; i < Parsers.Count; i++)
        {
            if (ReferenceEquals(Parsers[i], parser))
            {
                Parsers.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    /// The FIRST parser claiming the extension, so a later registration is consulted only where no
    /// earlier one handles the format.
    public static IFontParser? GetParserForExtension(ReadOnlySpan<char> fileExtension)
    {
        foreach (IFontParser parser in Parsers)
        {
            if (parser.SupportsExtension(fileExtension))
            {
                return parser;
            }
        }

        return null;
    }

    public static Result<IFont, FontLoadResult> ParseFromFile(string filePath,
        FontLoadOptions options)
    {
        IFontParser? parser = GetParserForExtension(Path.Extension(filePath));
        if (parser is null)
        {
            return FontLoadResult.UnsupportedFormat;
        }

        return parser.ParseFromFile(filePath, options);
    }

    /// From memory there is no path to take an extension from, so the caller states the format.
    public static Result<IFont, FontLoadResult> ParseFromMemory(ReadOnlySpan<byte> data,
        ReadOnlySpan<char> formatHint, FontLoadOptions options)
    {
        IFontParser? parser = GetParserForExtension(formatHint);
        if (parser is null)
        {
            return FontLoadResult.UnsupportedFormat;
        }

        return parser.ParseFromMemory(data, options);
    }

    public static Result<IFont, FontLoadResult> ParseFromStream(IStream stream,
        ReadOnlySpan<char> formatHint, FontLoadOptions options)
    {
        IFontParser? parser = GetParserForExtension(formatHint);
        if (parser is null)
        {
            return FontLoadResult.UnsupportedFormat;
        }

        return parser.ParseFromStream(stream, options);
    }

    /// Empties the registry and disposes the parsers it still owns.
    public static void Shutdown()
    {
        foreach (IFontParser parser in Parsers)
        {
            (parser as IDisposable)?.Dispose();
        }

        Parsers.Clear();
    }
}
