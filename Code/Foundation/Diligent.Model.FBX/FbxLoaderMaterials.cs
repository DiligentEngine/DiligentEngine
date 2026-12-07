using Diligent.Core;
using Diligent.Models;
using Ufbx;

using static Diligent.Core.Math;

namespace Diligent.Model.FBX;

/// Materials: the PBR branch, the legacy Phong and Lambert branch, and the opacity rules.
public sealed unsafe partial class FbxLoader
{
    // -------------------------------------------------------------- materials

    private void LoadMaterials(Diligent.Models.Model model)
    {
        for (int i = 0; i < (int)m_scene->materials.count; i++)
        {
            ufbx_material* source = m_scene->materials.data[i];
            ModelMaterial material = new ModelMaterial
            {
                Name = FromUfbx(source->element.name),
            };

            if (source->features.pbr.enabled != 0)
            {
                ReadPbrMaterial(source, material, model);
            }
            else
            {
                ReadLegacyMaterial(source, material, model);
            }

            // FBX does not reliably carry a double sided flag out of the tools, so an unstated one
            // is taken as TRUE. Culling a surface that should not have been culled leaves a
            // visible hole; drawing a back face that could have been skipped only costs a little
            // fill.
            material.DoubleSided = (source->features.double_sided.is_explicit != 0)
                ? source->features.double_sided.enabled != 0
                : true;

            ApplyOpacity(source, material);

            int index = model.AddMaterial(material);
            m_materialToIndex[source->element.typed_id] = index;
        }
    }

    /// Only the SCALAR opacity. Alpha carried in a texture is decided after the textures have been
    /// read, which is what DetectAlphaFromTextures is for. The opacity rides the base colour's
    /// alpha, which the blend reads. A classic material (Lambert, Phong, or a shading model ufbx
    /// does not know) is as see-through as its TransparencyFactor says (ufbx enables no opacity
    /// feature for it); a PBR shader by its opacity.
    private static void ApplyOpacity(ufbx_material* source, ModelMaterial material)
    {
        bool classic = (source->shader_type == ufbx_shader_type.UFBX_SHADER_FBX_LAMBERT)
            || (source->shader_type == ufbx_shader_type.UFBX_SHADER_FBX_PHONG)
            || (source->shader_type == ufbx_shader_type.UFBX_SHADER_UNKNOWN);

        if (classic)
        {
            if ((source->fbx.transparency_factor.has_value != 0)
                && ((float)source->fbx.transparency_factor.value.value_real > 0.0f))
            {
                material.AlphaMode = AlphaMode.Blend;
                material.BaseColorFactor.W *= 1.0f - Clamp(
                    (float)source->fbx.transparency_factor.value.value_real, 0.0f, 1.0f);
            }
        }
        else if (source->features.opacity.enabled != 0)
        {
            if ((source->pbr.opacity.has_value != 0)
                && ((float)source->pbr.opacity.value.value_real < 1.0f))
            {
                material.AlphaMode = AlphaMode.Blend;
                material.BaseColorFactor.W *= Clamp(
                    (float)source->pbr.opacity.value.value_real, 0.0f, 1.0f);
            }
            else if ((source->fbx.transparency_factor.has_value != 0)
                && ((float)source->fbx.transparency_factor.value.value_real > 0.0f))
            {
                material.AlphaMode = AlphaMode.Blend;
                material.BaseColorFactor.W *= 1.0f - Clamp(
                    (float)source->fbx.transparency_factor.value.value_real, 0.0f, 1.0f);
            }
        }

        // Transmission (glass), as a PBR shader means it: Standard Surface's, 3ds Max Physical's,
        // a glTF material's. ufbx maps a classic material's TransparencyFactor there too, but that
        // is its opacity (above), not glass.
        if (!classic && (source->pbr.transmission_factor.has_value != 0))
        {
            material.Transmission = Clamp(
                (float)source->pbr.transmission_factor.value.value_real, 0.0f, 1.0f);
        }
    }

    private void ReadPbrMaterial(ufbx_material* source, ModelMaterial material,
        Diligent.Models.Model model)
    {
        if (source->pbr.base_color.has_value != 0)
        {
            ufbx_vec4 c = source->pbr.base_color.value.value_vec4;
            material.BaseColorFactor = SrgbColor(c.x, c.y, c.z, c.w);
        }

        if (source->pbr.base_color.texture is not null)
        {
            material.BaseColorTextureIndex = TextureIndex(source->pbr.base_color.texture, model);

            // Reset to white. With the Blender PBR mapping the base colour is often the legacy
            // diffuse grey, and leaving it would darken the texture by a fifth.
            material.BaseColorFactor = new Float4(1, 1, 1, 1);
        }

        if (source->pbr.metalness.has_value != 0)
        {
            material.MetallicFactor = (float)source->pbr.metalness.value.value_real;
        }

        if (source->pbr.roughness.has_value != 0)
        {
            material.RoughnessFactor = (float)source->pbr.roughness.value.value_real;
        }

        // FBX authors metalness and roughness as SEPARATE greyscale maps where glTF packs them
        // into one texture's green and blue. Kept apart here and packed downstream by the
        // importer, because packing needs both to be present and one may be missing.
        if (source->pbr.metalness.texture is not null)
        {
            material.SeparateMetalnessTextureIndex =
                TextureIndex(source->pbr.metalness.texture, model);
        }

        if (source->pbr.roughness.texture is not null)
        {
            material.SeparateRoughnessTextureIndex =
                TextureIndex(source->pbr.roughness.texture, model);
        }

        if (source->pbr.normal_map.texture is not null)
        {
            material.NormalTextureIndex = TextureIndex(source->pbr.normal_map.texture, model);
            material.NormalScale = 1.0f;
        }

        if (source->pbr.ambient_occlusion.texture is not null)
        {
            material.OcclusionTextureIndex =
                TextureIndex(source->pbr.ambient_occlusion.texture, model);
            material.OcclusionStrength = 1.0f;
        }

        if (source->pbr.emission_color.has_value != 0)
        {
            ufbx_vec3 e = source->pbr.emission_color.value.value_vec3;

            // FBX keeps the emissive colour and its strength apart, as the material does: the
            // colour as sRGB, the factor as its intensity (it may pass one).
            Float4 emissive = SrgbColor(e.x, e.y, e.z, 1.0);
            material.EmissiveFactor = new Float3(emissive.X, emissive.Y, emissive.Z);
            material.EmissiveIntensity = (source->pbr.emission_factor.has_value != 0)
                ? (float)source->pbr.emission_factor.value.value_real
                : 1.0f;
        }

        if (source->pbr.emission_color.texture is not null)
        {
            material.EmissiveTextureIndex =
                TextureIndex(source->pbr.emission_color.texture, model);
        }
    }

    /// A Lambert or Phong material from before PBR, and a classic OBJ .mtl: imported as authored.
    /// Phong and the .mtl's Kd/Ks/Ns keep their highlight, Lambert has none; a legacy material of
    /// another kind (a shader the engine has no built-in for) stays the PBR approximation.
    /// Blender's exports are their own kind (it labels every material Phong) and take the PBR
    /// branch.
    private void ReadLegacyMaterial(ufbx_material* source, ModelMaterial material,
        Diligent.Models.Model model)
    {
        bool phong = (source->shader_type == ufbx_shader_type.UFBX_SHADER_FBX_PHONG)
            || (source->shader_type == ufbx_shader_type.UFBX_SHADER_WAVEFRONT_MTL);
        if (phong || (source->shader_type == ufbx_shader_type.UFBX_SHADER_FBX_LAMBERT))
        {
            material.Shading = phong ? ShadingModel.Phong : ShadingModel.Lambert;
        }

        if (phong)
        {
            if (source->fbx.specular_color.has_value != 0)
            {
                // The colour times its factor, as the file lights it, then as sRGB.
                ufbx_vec4 c = source->fbx.specular_color.value.value_vec4;
                double factor = (source->fbx.specular_factor.has_value != 0)
                    ? source->fbx.specular_factor.value.value_real
                    : 1.0;
                Float4 specular = SrgbColor(c.x * factor, c.y * factor, c.z * factor, 1.0);
                material.SpecularColor = new Float3(specular.X, specular.Y, specular.Z);
            }

            if (source->fbx.specular_color.texture is not null)
            {
                material.SpecularTextureIndex =
                    TextureIndex(source->fbx.specular_color.texture, model);
            }

            if (source->fbx.specular_exponent.has_value != 0)
            {
                material.Shininess = (float)source->fbx.specular_exponent.value.value_real;
            }
        }

        if (source->fbx.diffuse_color.has_value != 0)
        {
            ufbx_vec4 c = source->fbx.diffuse_color.value.value_vec4;

            // The colour alone: DiffuseFactor is ignored, as glTF has none. Blender writes its
            // legacy 0.8 there, which made an FBX a fifth darker than the same model's glTF.
            material.BaseColorFactor = SrgbColor(c.x, c.y, c.z, 1.0);
        }

        if (source->fbx.diffuse_color.texture is not null)
        {
            material.BaseColorTextureIndex =
                TextureIndex(source->fbx.diffuse_color.texture, model);
            material.BaseColorFactor = new Float4(1, 1, 1, 1);
        }

        if (source->fbx.normal_map.texture is not null)
        {
            material.NormalTextureIndex = TextureIndex(source->fbx.normal_map.texture, model);
            material.NormalScale = 1.0f;
        }

        if (source->fbx.emission_color.has_value != 0)
        {
            ufbx_vec3 e = source->fbx.emission_color.value.value_vec3;

            // The colour as sRGB, the factor as its intensity (it may pass one).
            Float4 emissive = SrgbColor(e.x, e.y, e.z, 1.0);
            material.EmissiveFactor = new Float3(emissive.X, emissive.Y, emissive.Z);
            material.EmissiveIntensity = (source->fbx.emission_factor.has_value != 0)
                ? (float)source->fbx.emission_factor.value.value_real
                : 1.0f;
        }

        if (source->fbx.emission_color.texture is not null)
        {
            material.EmissiveTextureIndex =
                TextureIndex(source->fbx.emission_color.texture, model);
        }

        // The PBR approximation's (what a legacy material of another kind is drawn as): a material
        // that predates PBR says nothing about metalness, and a default of one would make every
        // old asset a mirror.
        material.MetallicFactor = 0.0f;
        material.RoughnessFactor = 0.8f;
    }

    /// The model index for a ufbx texture, creating the entry if this is the first mention.
    ///
    /// Materials are read BEFORE textures, so a material naming a texture has to be able to point
    /// at one that has no pixels yet. LoadTextures fills these in afterwards.
    private int TextureIndex(ufbx_texture* texture, Diligent.Models.Model model)
    {
        if (texture is null)
        {
            return -1;
        }

        uint typedId = texture->element.typed_id;
        if (m_textureToIndex.TryGetValue(typedId, out int existing))
        {
            return existing;
        }

        ModelTexture modelTexture = new ModelTexture
        {
            Name = FromUfbx(texture->element.name),
        };
        int index = model.AddTexture(modelTexture);
        m_textureToIndex[typedId] = index;
        return index;
    }
}
