namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using Diligent.Core;

/// THE flag to define-name table, and everything derived from it.
///
/// One table, so adding a flag reaches every consumer at once: the define emission, the
/// variant directive parser, the drift lint, and the power set enumeration all read this
/// and nothing else. Order is the emission order, which the preprocessor does not care
/// about.
public static class ShaderFlagNames
{
    /// A ReadOnlySpan over a static array, not the Beef's fixed sized array: a caller reads
    /// it and the shape stays a sequence of its own length, while nothing can write to the one
    /// table every consumer shares.
    private static readonly ShaderFlagName[] TableStorage =
    [
        new ShaderFlagName(ShaderFlags.Skinned, "SKINNED"),
        new ShaderFlagName(ShaderFlags.Instanced, "INSTANCED"),
        new ShaderFlagName(ShaderFlags.AlphaTest, "ALPHA_TEST"),
        new ShaderFlagName(ShaderFlags.GBuffer, "GBUFFER"),
        new ShaderFlagName(ShaderFlags.NormalMap, "NORMAL_MAP"),
        new ShaderFlagName(ShaderFlags.Emissive, "EMISSIVE"),
        new ShaderFlagName(ShaderFlags.VertexColors, "VERTEX_COLORS"),
        new ShaderFlagName(ShaderFlags.ReceiveShadows, "RECEIVE_SHADOWS"),
        new ShaderFlagName(ShaderFlags.Wind, "WIND"),
        new ShaderFlagName(ShaderFlags.Holes, "HOLES"),
        new ShaderFlagName(ShaderFlags.Dither, "DITHER"),
        new ShaderFlagName(ShaderFlags.DepthStream, "DEPTH_STREAM"),
        new ShaderFlagName(ShaderFlags.NoMotion, "NO_MOTION"),
        new ShaderFlagName(ShaderFlags.MaterialTable, "MATERIAL_TABLE"),
        new ShaderFlagName(ShaderFlags.EncodedOutput, "ENCODED_OUTPUT"),
    ];

    public static ReadOnlySpan<ShaderFlagName> Table => TableStorage;

    /// A "#define NAME 1" for every set flag.
    public static void AppendDefines(ShaderFlags flags, List<ShaderDefine> outDefines)
    {
        ArgumentNullException.ThrowIfNull(outDefines);
        foreach (ShaderFlagName entry in Table)
        {
            if (flags.HasFlag(entry.Flag))
            {
                outDefines.Add(new ShaderDefine(entry.Define, "1"));
            }
        }
    }

    /// The flag a #define name stands for, or None when the name is not one of ours.
    ///
    /// Case SENSITIVE, matching the preprocessor.
    public static ShaderFlags FlagFromName(ReadOnlySpan<char> name)
    {
        foreach (ShaderFlagName entry in Table)
        {
            if (name.SequenceEqual(entry.Define))
            {
                return entry.Flag;
            }
        }

        return ShaderFlags.None;
    }

    /// A stable hash of a shader's name, which is what keys sources and variants without
    /// storing the name in every key.
    public static ulong ShaderNameHash(ReadOnlySpan<char> name) => Hashing.HashText(name);
}
