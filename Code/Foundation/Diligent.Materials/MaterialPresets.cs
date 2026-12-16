using System;
using Diligent.Core;
using Diligent.Shaders;

namespace Diligent.Materials;

/// The builtin shaders a material may be drawn with (MaterialPresets.BuiltinShadings).
public enum BuiltinShading : byte
{
    Pbr,
    Unlit,
    Phong,
}

/// How a builtin is known.
public readonly struct BuiltinShadingInfo
{
    public BuiltinShadingInfo(BuiltinShading shading, string shaderName, string shortName,
        string label, ShaderFlags vertexVariants)
    {
        Shading = shading;
        ShaderName = shaderName;
        ShortName = shortName;
        Label = label;
        VertexVariants = vertexVariants;
    }

    public BuiltinShading Shading { get; }

    /// The material source's ShaderName.
    public string ShaderName { get; }

    /// "pbr", "unlit", "phong".
    public string ShortName { get; }

    /// "PBR", "Unlit", "Phong".
    public string Label { get; }

    /// What the builtin's vertex stage declares: the effects a material on it may carry where no
    /// shader system is at hand to ask (a material moved between shaders in the editor keeps its
    /// Wind group when both declare WIND).
    public ShaderFlags VertexVariants { get; }
}

/// The material shapes the importers build, so an imported model does not depend on whichever
/// importer happened to declare its properties.
public static class MaterialPresets
{
    public const int BuiltinShadingCount = 3;

    /// What every builtin's vertex stage declares (its `// variants` line, which the tests pin
    /// against the shader files). The PBR one declares MATERIAL_TABLE beside them.
    public const ShaderFlags BuiltinVertexVariants =
        ShaderFlags.Skinned | ShaderFlags.Instanced | ShaderFlags.Wind | ShaderFlags.NoMotion;

    /// The builtin shaders a material may be drawn with, and how each is known: by its shader's
    /// name (what a material source stores), a short name (what an agent types) and a label (what
    /// the editor shows), in BuiltinShading's order. The one list every place that offers or
    /// recognises a builtin reads.
    private static readonly BuiltinShadingInfo[] Builtins =
    [
        new BuiltinShadingInfo(BuiltinShading.Pbr, "forward", "pbr", "PBR",
            BuiltinVertexVariants | ShaderFlags.MaterialTable),
        new BuiltinShadingInfo(BuiltinShading.Unlit, "unlit", "unlit", "Unlit",
            BuiltinVertexVariants),
        new BuiltinShadingInfo(BuiltinShading.Phong, "phong", "phong", "Phong",
            BuiltinVertexVariants),
    ];

    /// The Beef exposed the table as a public fixed array, which a caller could write to. A
    /// ReadOnlySpan over a static readonly array is the same zero-copy read without that.
    public static ReadOnlySpan<BuiltinShadingInfo> BuiltinShadings => Builtins;

    /// The standard physically based material: the three factors, the five maps, and one sampler,
    /// IN THE ORDER the forward pass's bind group contract expects.
    ///
    /// An unset map is not an error: the renderer substitutes a neutral texture, which is what
    /// lets an importer assign only the maps its source file actually had.
    /// The Beef defaulted baseColor to opaque WHITE. A C# optional parameter takes only a
    /// constant, and the only Float4 constant is its zero value, so the default lives in an
    /// OVERLOAD rather than in a sentinel the body unpicks: a caller passing nothing gets white,
    /// and a caller wanting transparent black can still say so.
    public static Material CreatePbr(string name, float metallic = 0.0f, float roughness = 0.5f,
        string shaderName = "forward") =>
        CreatePbr(name, new Float4(1, 1, 1, 1), metallic, roughness, shaderName);

    /// <inheritdoc cref="CreatePbr(string, float, float, string)"/>
    public static Material CreatePbr(string name, Float4 baseColor, float metallic = 0.0f,
        float roughness = 0.5f, string shaderName = "forward")
    {
        MaterialBuilder builder = new MaterialBuilder(name);
        return builder
            .Shader(shaderName)
            .VertexLayout(VertexLayoutType.Mesh)
            .Color("BaseColor", baseColor)
            .Float("Metallic", metallic)
            .Float("Roughness", roughness)

            // Offsets 24 and 60 are padding (forward.ps.hlsl's `_materialPad*`): the cbuffer packs
            // EmissiveColor at 32 and stays sixty four bytes. The wind, which once lived there, is
            // an effect with a buffer of its own (the material's Wind group,
            // MaterialBuilder.Effect).
            // Black means none: the emissive map multiplies through this, times the intensity in w
            // (a glow above white).
            .ColorHdr("EmissiveColor", new Float4(0, 0, 0, 1))
            .Float("OcclusionStrength", 1.0f)
            .Float("NormalScale", 1.0f)
            .Float("AlphaCutoff", 0.5f)
            .Texture("AlbedoMap")
            .Texture("NormalMap")
            .Texture("MetallicRoughnessMap")
            .Texture("OcclusionMap")
            .Texture("EmissiveMap")
            .Sampler("MainSampler")
            .Build();
    }

    /// Albedo times a base colour, with no lighting.
    ///
    /// The SAME vertex path as the lit one, so an unlit object still casts shadows and still moves
    /// through the post stack normally.
    /// <inheritdoc cref="CreatePbr(string, float, float, string)" path="/summary"/>
    public static Material CreateUnlit(string name, string shaderName = "unlit") =>
        CreateUnlit(name, new Float4(1, 1, 1, 1), shaderName);

    /// Albedo times a base colour, with no lighting.
    public static Material CreateUnlit(string name, Float4 baseColor,
        string shaderName = "unlit")
    {
        MaterialBuilder builder = new MaterialBuilder(name);
        return builder
            .Shader(shaderName)
            .VertexLayout(VertexLayoutType.Mesh)
            .Color("BaseColor", baseColor)
            .Texture("AlbedoMap")
            .Sampler("MainSampler")
            .Build();
    }

    /// The standard PHONG material (the "phong" builtin shader): what a model authored with Phong
    /// or Lambert is made of. Each light shaded Blinn-Phong: the diffuse (BaseColor x AlbedoMap) by
    /// N.L, the specular (SpecularColor x SpecularMap, black: none) as a highlight as tight as
    /// Shininess, its exponent; the scene's diffuse ambient; the emission added. Its colour, map,
    /// emission, normal map and cutoff take the names PBR and Unlit give them, so a material moved
    /// between built-ins keeps them. Same vertex path as forward, so it casts shadows and moves
    /// through the post stack normally. The order lays the cbuffer out in 64 bytes, as
    /// phong.ps.hlsl declares it.
    /// Base colour white and specular opaque BLACK, the Beef's defaults, which neither `default`
    /// can express: black with an alpha of one is not a zero value either.
    public static Material CreatePhong(string name, float shininess = 20.0f,
        string shaderName = "phong") =>
        CreatePhong(name, new Float4(1, 1, 1, 1), new Float4(0, 0, 0, 1), shininess, shaderName);

    /// <inheritdoc cref="CreatePhong(string, float, string)" path="/summary"/>
    public static Material CreatePhong(string name, Float4 baseColor, Float4 specularColor,
        float shininess = 20.0f, string shaderName = "phong")
    {
        MaterialBuilder builder = new MaterialBuilder(name);
        return builder
            .Shader(shaderName)
            .VertexLayout(VertexLayoutType.Mesh)
            .Color("BaseColor", baseColor)
            .Color("SpecularColor", specularColor)

            // Black = none; rgb x EmissiveMap, times the intensity in w (glow above white).
            .ColorHdr("EmissiveColor", new Float4(0, 0, 0, 1))
            .Float("Shininess", shininess)
            .Float("NormalScale", 1.0f)
            .Float("AlphaCutoff", 0.5f)
            .Texture("AlbedoMap")
            .Texture("SpecularMap")
            .Texture("NormalMap")
            .Texture("EmissiveMap")
            .Sampler("MainSampler")
            .Build();
    }

    public static BuiltinShadingInfo BuiltinShadingOf(BuiltinShading shading) =>
        Builtins[(int)shading];

    /// The builtin whose shader is shaderName, or null (a custom shader's name).
    public static BuiltinShadingInfo? FindBuiltinShadingByShader(string shaderName)
    {
        foreach (BuiltinShadingInfo info in Builtins)
        {
            if (string.Equals(info.ShaderName, shaderName, StringComparison.Ordinal))
            {
                return info;
            }
        }

        return null;
    }

    /// The builtin an agent names ("pbr", "unlit", "phong"), or null.
    public static BuiltinShadingInfo? FindBuiltinShadingByShortName(string shortName)
    {
        foreach (BuiltinShadingInfo info in Builtins)
        {
            if (string.Equals(info.ShortName, shortName, StringComparison.Ordinal))
            {
                return info;
            }
        }

        return null;
    }

    /// A material on shading's builtin, its defaults.
    public static Material CreateBuiltin(BuiltinShading shading, string name) =>
        shading switch
        {
            BuiltinShading.Unlit => CreateUnlit(name),
            BuiltinShading.Phong => CreatePhong(name),
            _ => CreatePbr(name),
        };

    /// The builtin template a builtin shader's materials are made from, or null for a custom
    /// shader: what a stored material's property table is checked against.
    public static Material? BuiltinTemplate(string shaderName)
    {
        BuiltinShadingInfo? builtin = FindBuiltinShadingByShader(shaderName);
        return builtin.HasValue
            ? CreateBuiltin(builtin.Value.Shading, "__template")
            : null;
    }
}
