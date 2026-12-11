using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Materials;
using Diligent.Materials.Pipeline;
using Diligent.Materials.Resource;
using Diligent.Models;
using Diligent.RHI;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter;

/// A model's material as a material asset on the built-in its shading model names, as its file
/// authored it. Both cooks (the file import's and the direct one) make their materials here.
internal static class ModelMaterialBuild
{
    /// The opacity a fully transmissive surface keeps, drawn blended: enough for a pane of glass to
    /// show its tint, its frame's reflection and its highlights rather than vanish.
    public const float TransmissiveMinOpacity = 0.15f;

    /// `material` into `asset`, named `name`: PBR its factors and its five maps (a format's separate
    /// metal and rough maps baked into one packed map by `packedMetallicRoughness`, the caller's, as
    /// each cook makes textures its own way); Phong its diffuse and highlight, Lambert its diffuse
    /// alone, each with its normal and emissive maps; Unlit its colour and map. Then the authored
    /// pipeline state and the samplers. Every texture the material reads is wired into its source,
    /// so a material picked on its own draws fully textured.
    public static void Build(Models.Model model, ModelMaterial material, string name,
        List<Guid> textureGuids, Func<int, int, Guid>? packedMetallicRoughness,
        MaterialAsset asset)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(textureGuids);
        ArgumentNullException.ThrowIfNull(asset);

        // A transmissive surface (glass) that is otherwise opaque: the engine does not refract, so
        // it draws blended, as see-through as it transmits (down to TransmissiveMinOpacity), its
        // base colour's alpha carrying the opacity.
        bool transmissive = ModelTextureClassify.DrawsTransmissive(material);
        Float4 baseColor = material.BaseColorFactor;
        if (transmissive)
        {
            baseColor.W *= 1.0f
                - (Clamp(material.Transmission, 0.0f, 1.0f) * (1.0f - TransmissiveMinOpacity));
        }

        Material built;
        switch (material.Shading)
        {
            case ShadingModel.Phong:
            case ShadingModel.Lambert:
                bool highlight = material.Shading == ShadingModel.Phong;
                Float4 specular = highlight
                    ? new Float4(material.SpecularColor.X, material.SpecularColor.Y,
                        material.SpecularColor.Z, 1.0f)
                    : new Float4(0.0f, 0.0f, 0.0f, 1.0f);
                built = MaterialPresets.CreatePhong(name, material.BaseColorFactor, specular,
                    material.Shininess);
                break;
            case ShadingModel.Unlit:
                built = MaterialPresets.CreateUnlit(name, material.BaseColorFactor);
                break;
            default:
                built = MaterialPresets.CreatePbr(name, baseColor, material.MetallicFactor,
                    material.RoughnessFactor);
                built.SetDefaultFloat("OcclusionStrength", material.OcclusionStrength);
                break;
        }

        // What the built-ins share by name (a property a built-in lacks is passed by). A ColorHdr:
        // the sRGB colour, the intensity in w.
        built.SetDefaultColor("EmissiveColor", new Float4(material.EmissiveFactor.X,
            material.EmissiveFactor.Y, material.EmissiveFactor.Z, material.EmissiveIntensity));
        built.SetDefaultFloat("NormalScale", material.NormalScale);
        built.SetDefaultFloat("AlphaCutoff", material.AlphaCutoff);

        // No shader id: the built-in by name.
        MaterialSource.FromMaterial(built, Guid.Empty, asset.Source);
        asset.Source.ShaderName = built.ShaderName;

        MaterialSource source = asset.Source;

        Wire(source, textureGuids, material.BaseColorTextureIndex, "AlbedoMap");
        if (material.Shading != ShadingModel.Unlit)
        {
            Wire(source, textureGuids, material.NormalTextureIndex, "NormalMap");
            Wire(source, textureGuids, material.EmissiveTextureIndex, "EmissiveMap");
        }

        if (material.Shading == ShadingModel.Phong)
        {
            Wire(source, textureGuids, material.SpecularTextureIndex, "SpecularMap");
        }

        if (material.Shading == ShadingModel.Pbr)
        {
            Wire(source, textureGuids, material.OcclusionTextureIndex, "OcclusionMap");
            if (material.MetallicRoughnessTextureIndex >= 0)
            {
                // Already packed, which is what most formats supply.
                Wire(source, textureGuids, material.MetallicRoughnessTextureIndex,
                    "MetallicRoughnessMap");
            }
            else if (((material.SeparateRoughnessTextureIndex >= 0)
                    || (material.SeparateMetalnessTextureIndex >= 0))
                && (packedMetallicRoughness != null))
            {
                // Two grayscale maps: feeding either into the packed slot as it stands would bleed
                // one channel's data across the others, so the pair bakes into a packed one.
                Guid packed = packedMetallicRoughness(material.SeparateRoughnessTextureIndex,
                    material.SeparateMetalnessTextureIndex);
                if (packed != Guid.Empty)
                {
                    source.TextureSlots.Add("MetallicRoughnessMap");
                    source.TextureIds.Add(packed);
                }
            }
        }

        // The authored pipeline state. A masked material is an alpha tested cutout, which also
        // gives its shadow holes; a blended one, or a transmissive opaque one, goes to the
        // transparent pass.
        if (material.AlphaMode == AlphaMode.Mask)
        {
            source.BlendMode = BlendMode.Masked;
        }
        else if ((material.AlphaMode == AlphaMode.Blend) || transmissive)
        {
            source.BlendMode = BlendMode.AlphaBlend;
        }

        if (material.DoubleSided)
        {
            source.CullMode = CullModeConfig.None;
        }

        ModelSamplerModes.For(model, material, out AddressMode samplerU, out AddressMode samplerV);
        source.SamplerU = (byte)samplerU;
        source.SamplerV = (byte)samplerV;
    }

    private static void Wire(MaterialSource source, List<Guid> textureGuids, int index,
        string slot)
    {
        if ((index < 0) || (index >= textureGuids.Count) || (textureGuids[index] == Guid.Empty))
        {
            return;
        }

        source.TextureSlots.Add(slot);
        source.TextureIds.Add(textureGuids[index]);
    }
}
