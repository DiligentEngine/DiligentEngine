using System;
using Diligent.Textures.Compression;

namespace Diligent.Textures.Pipeline;

/// Guessing what a texture is FOR from the name conventions texture packs share.
public static class TextureUsageInference
{
    /// ambientCG glues the map's convention on ("Rock030_NormalGL", "_NormalDX"), which the boundary
    /// rule would otherwise read as an ordinary word.
    private static readonly string[] NormalTokens =
        ["_normal", "_normalgl", "_normaldx", "_norm", "_nrm", "_nor", "_ddn", "normalmap"];

    private static readonly string[] MaskTokens =
        ["_disp", "_height", "_mask", "_rough", "_ao", "_orm", "_arm", "_metal"];

    /// Case insensitive, matched anywhere in the stem, and only where what FOLLOWS the token is the
    /// end, an underscore or a digit.
    ///
    /// That boundary rule is what keeps ordinary words out: "foo_nor_gl_4k" is a normal map and
    /// "my_armor" is not a mask. A name matching nothing infers colour, which is the default and the
    /// least destructive guess.
    public static TextureUsage Infer(string stem) => Infer(stem, out _);

    /// <inheritdoc cref="Infer(string)"/>
    ///
    /// `outToken` is the token that decided it, empty for colour.
    public static TextureUsage Infer(string stem, out string outToken)
    {
        ArgumentNullException.ThrowIfNull(stem);

        outToken = string.Empty;
        string lower = stem.ToLowerInvariant();

        foreach (string token in NormalTokens)
        {
            if (HasToken(lower, token))
            {
                outToken = token;
                return TextureUsage.Normal;
            }
        }

        foreach (string token in MaskTokens)
        {
            if (HasToken(lower, token))
            {
                outToken = token;
                return TextureUsage.Mask;
            }
        }

        return TextureUsage.Color;
    }

    private static bool HasToken(string haystack, string token)
    {
        if (haystack.Length < token.Length)
        {
            return false;
        }

        for (int at = 0; (at + token.Length) <= haystack.Length; at++)
        {
            if (!haystack.AsSpan(at, token.Length).SequenceEqual(token))
            {
                continue;
            }

            int next = at + token.Length;
            if ((next >= haystack.Length) || (haystack[next] == '_')
                || ((haystack[next] >= '0') && (haystack[next] <= '9')))
            {
                return true;
            }
        }

        return false;
    }
}
