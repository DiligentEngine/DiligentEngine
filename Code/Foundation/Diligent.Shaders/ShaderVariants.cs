namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;

/// The variant model: what a stage declares, and what a request collapses to.
///
/// A shipped build has NO compiler, so every variant the runtime can ask for must exist in
/// the cooked pack BY CONSTRUCTION. That works because:
///
///   Authoring    one line per stage, "// variants: SKINNED INSTANCED", names the flags the
///                stage actually branches on. Absent means single variant, which is most
///                shaders.
///   Canonical    a request is intersected with the declared mask, in development AND in a
///                shipped build identically, so asking for a flag the stage ignores lands on
///                a variant that exists.
///   Cook         the POWER SET of the declared mask is built, so every canonical request
///                has somewhere to land. A miss in a shipped build is impossible rather than
///                merely loud.
///   Drift lint   a stage that #ifdefs a flag it did not declare is a bug, because
///                canonicalization would silently strip it and the visuals would be wrong.
///                The cook fails on used-but-undeclared.
public static class ShaderVariants
{
    private const string Tag = "variants:";

    private const string PreserveTag = "preserve-interface";

    /// Reads the "// variants: A B C" directive out of a stage's HLSL.
    ///
    /// The tag may sit anywhere on a line after the "//"; tokens are whitespace separated
    /// define names. An unknown token is IGNORED rather than an error, so a shader may name a
    /// flag that does not exist yet without breaking the cook. tag is the directive's text
    /// (ParseStageVariantDirective passes a stage's tagged form).
    public static VariantDirective ParseVariantDirective(ReadOnlySpan<char> source,
        ReadOnlySpan<char> tag = default)
    {
        if (tag.IsEmpty)
        {
            tag = Tag;
        }

        VariantDirective result = default;

        int length = source.Length;
        for (int i = 0; i < length; ++i)
        {
            if ((i + tag.Length > length) || !source.Slice(i, tag.Length).SequenceEqual(tag))
            {
                continue;
            }

            result.Present = true;
            int at = i + tag.Length;
            while ((at < length) && (source[at] != '\n'))
            {
                while ((at < length) && ((source[at] == ' ') || (source[at] == '\t')
                    || (source[at] == '\r')))
                {
                    at++;
                }

                int start = at;
                while ((at < length) && (source[at] != ' ') && (source[at] != '\t')
                    && (source[at] != '\r') && (source[at] != '\n'))
                {
                    at++;
                }

                if (at > start)
                {
                    result.Mask |= ShaderFlagNames.FlagFromName(source[start..at]);
                }
            }

            return result;
        }

        return result;
    }

    /// Whether a stage carries the "// preserve-interface" directive.
    ///
    /// It keeps EVERY declared stage input and output in the SPIR-V interface even where the
    /// body never reads one, which optimisation otherwise strips. A fragment stage declaring
    /// another family's whole output struct to read one member of it needs this, the interface
    /// being matched by LOCATION: a shorter input list is a mismatch, not a subset.
    public static bool ParsePreserveInterfaceDirective(ReadOnlySpan<char> source) =>
        source.IndexOf(PreserveTag, StringComparison.Ordinal) >= 0;

    /// A one file shader declares each stage's lattice: "// variants(vertex): SKINNED
    /// INSTANCED" and "// variants(fragment): GBUFFER ALPHA_TEST" (also compute). A stage with
    /// no tagged line takes the untagged "// variants:" (the corpus's form, every stage of its
    /// file), else none.
    public static VariantDirective ParseStageVariantDirective(ReadOnlySpan<char> source,
        ShaderStage stage)
    {
        string tag = stage switch
        {
            ShaderStage.Vertex => "variants(vertex):",
            ShaderStage.Fragment => "variants(fragment):",
            ShaderStage.Compute => "variants(compute):",
            _ => string.Empty,
        };

        if (tag.Length != 0)
        {
            VariantDirective tagged = ParseVariantDirective(source, tag);
            if (tagged.Present)
            {
                return tagged;
            }
        }

        return ParseVariantDirective(source);
    }

    /// The variant a request actually resolves to: only the bits the stage declared survive.
    ///
    /// Applied in development and in a shipped build identically, which is what makes the two
    /// behave the same and what dedupes variants: a pixel shader that ignores SKINNED stops
    /// recompiling once per skinned mesh.
    public static ShaderFlags CanonicalizeFlags(ShaderFlags requested, ShaderFlags declared) =>
        requested & declared;

    /// Every variant the cook must build for a declared mask, which is its power set.
    ///
    /// Always includes None. A mask with k bits yields 2^k entries, and k is at most 8, so at
    /// most 256.
    public static void EnumerateVariants(ShaderFlags declared, List<ShaderFlags> outVariants)
    {
        ArgumentNullException.ThrowIfNull(outVariants);

        Span<uint> bits = stackalloc uint[8];
        uint count = 0;
        foreach (ShaderFlagName entry in ShaderFlagNames.Table)
        {
            if (declared.HasFlag(entry.Flag) && (count < 8))
            {
                bits[(int)count] = (uint)entry.Flag;
                count++;
            }
        }

        uint total = 1u << (int)count;
        for (uint subset = 0; subset < total; ++subset)
        {
            uint flags = 0;
            for (uint b = 0; b < count; ++b)
            {
                if ((subset & (1u << (int)b)) != 0)
                {
                    flags |= bits[(int)b];
                }
            }

            outVariants.Add((ShaderFlags)flags);
        }
    }

    /// Flag names the source branches on but did not declare.
    ///
    /// These are the drift bugs canonicalization would silently strip. Only lines that BEGIN
    /// with a #if family directive are scanned, because a bare search for the name would fail
    /// the cook on a comment that merely mentions a flag. Matching is whole word, which also
    /// covers a defined(FLAG) operand on such a line.
    ///
    /// An empty result is clean.
    public static void FindUndeclaredFlagUses(string source, ShaderFlags declared,
        List<string> outUses)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outUses);

        int length = source.Length;
        int lineStart = 0;
        while (lineStart <= length)
        {
            int lineEnd = lineStart;
            while ((lineEnd < length) && (source[lineEnd] != '\n'))
            {
                lineEnd++;
            }

            ReadOnlySpan<char> line = source.AsSpan(lineStart, lineEnd - lineStart);
            if (IsConditionalLine(line))
            {
                CollectUndeclaredOnLine(line, declared, outUses);
            }

            if (lineEnd >= length)
            {
                break;
            }

            lineStart = lineEnd + 1;
        }
    }

    /// Whether the line is a preprocessor conditional.
    ///
    /// Whitespace between the "#" and the keyword is legal preprocessor syntax and accepted.
    private static bool IsConditionalLine(ReadOnlySpan<char> line)
    {
        int at = 0;
        while ((at < line.Length) && ((line[at] == ' ') || (line[at] == '\t')))
        {
            at++;
        }

        if ((at >= line.Length) || (line[at] != '#'))
        {
            return false;
        }

        int keyword = at + 1;
        while ((keyword < line.Length) && ((line[keyword] == ' ') || (line[keyword] == '\t')))
        {
            keyword++;
        }

        ReadOnlySpan<char> rest = line[keyword..];
        return rest.StartsWith("if", StringComparison.Ordinal)
            || rest.StartsWith("elif", StringComparison.Ordinal);
    }

    private static void CollectUndeclaredOnLine(ReadOnlySpan<char> line, ShaderFlags declared,
        List<string> outUses)
    {
        foreach (ShaderFlagName entry in ShaderFlagNames.Table)
        {
            if (declared.HasFlag(entry.Flag))
            {
                continue;
            }

            ReadOnlySpan<char> define = entry.Define;
            for (int p = 0; p + define.Length <= line.Length; ++p)
            {
                if (!line.Slice(p, define.Length).SequenceEqual(define))
                {
                    continue;
                }

                bool leftOk = (p == 0) || !IsWordChar(line[p - 1]);
                int after = p + define.Length;
                bool rightOk = (after == line.Length) || !IsWordChar(line[after]);
                if (leftOk && rightOk)
                {
                    // Reported once per line: a flag named twice on one #if is one bug.
                    outUses.Add(entry.Define);
                    break;
                }
            }
        }
    }

    private static bool IsWordChar(char c) => char.IsAsciiLetterOrDigit(c) || (c == '_');
}
