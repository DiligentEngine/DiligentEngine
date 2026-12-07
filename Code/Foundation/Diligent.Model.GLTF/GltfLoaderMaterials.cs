using System;
using System.Runtime.InteropServices;
using Cgltf;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Image.DDS;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Models;

using static Cgltf.CgltfNative;

namespace Diligent.Model.GLTF;

/// Materials, textures, samplers and the images behind them.
public sealed unsafe partial class GltfLoader
{
    // -------------------------------------------------------------- materials

    private void LoadMaterials(Diligent.Models.Model model)
    {
        for (nuint i = 0; i < m_data->materials_count; i++)
        {
            cgltf_material* source = &m_data->materials[i];
            ModelMaterial material = new ModelMaterial();

            material.Name = (source->name is not null)
                ? FromCString(source->name)
                : $"m_texture{i}";

            // KHR_materials_unlit: its colour as it is, no light (the built-in Unlit). The colour
            // and its map come from the metallic-roughness block as the extension says; the rest
            // is not read.
            if (source->unlit != 0)
            {
                material.Shading = ShadingModel.Unlit;
            }

            if (source->has_pbr_metallic_roughness != 0)
            {
                cgltf_pbr_metallic_roughness* pbr = &source->pbr_metallic_roughness;

                material.BaseColorFactor = SrgbFactor(pbr->base_color_factor[0],
                    pbr->base_color_factor[1], pbr->base_color_factor[2],
                    pbr->base_color_factor[3]);

                if (pbr->base_color_texture.texture is not null)
                {
                    material.BaseColorTextureIndex =
                        (int)cgltf_texture_index(m_data, pbr->base_color_texture.texture);
                }

                material.MetallicFactor = pbr->metallic_factor;
                material.RoughnessFactor = pbr->roughness_factor;

                if (pbr->metallic_roughness_texture.texture is not null)
                {
                    material.MetallicRoughnessTextureIndex =
                        (int)cgltf_texture_index(m_data, pbr->metallic_roughness_texture.texture);
                }
            }
            else if (source->has_pbr_specular_glossiness != 0)
            {
                // KHR_materials_pbrSpecularGlossiness, which is what a Lumberyard export ships:
                // the diffuse map and factor stand in for the base colour, the glossiness inverts
                // to roughness, and the surface is taken as dielectric. The specular map is NOT
                // converted, a true specular gloss to metal rough conversion being a step of its
                // own. Only reached when the material carries no metallic roughness block, which
                // is the one the standard prefers.
                cgltf_pbr_specular_glossiness* sg = &source->pbr_specular_glossiness;
                material.BaseColorFactor = SrgbFactor(sg->diffuse_factor[0],
                    sg->diffuse_factor[1], sg->diffuse_factor[2], sg->diffuse_factor[3]);
                if (sg->diffuse_texture.texture is not null)
                {
                    material.BaseColorTextureIndex =
                        (int)cgltf_texture_index(m_data, sg->diffuse_texture.texture);
                }

                material.MetallicFactor = 0.0f;
                material.RoughnessFactor = 1.0f - sg->glossiness_factor;
            }

            if (source->normal_texture.texture is not null)
            {
                material.NormalTextureIndex =
                    (int)cgltf_texture_index(m_data, source->normal_texture.texture);
                material.NormalScale = source->normal_texture.scale;
            }

            // glTF spells occlusion strength as the texture view's scale.
            if (source->occlusion_texture.texture is not null)
            {
                material.OcclusionTextureIndex =
                    (int)cgltf_texture_index(m_data, source->occlusion_texture.texture);
                material.OcclusionStrength = source->occlusion_texture.scale;
            }

            Float4 emissive = SrgbFactor(source->emissive_factor[0], source->emissive_factor[1],
                source->emissive_factor[2], 1.0f);
            material.EmissiveFactor = new Float3(emissive.X, emissive.Y, emissive.Z);
            if (source->has_emissive_strength != 0)
            {
                material.EmissiveIntensity = source->emissive_strength.emissive_strength;
            }

            if (source->emissive_texture.texture is not null)
            {
                material.EmissiveTextureIndex =
                    (int)cgltf_texture_index(m_data, source->emissive_texture.texture);
            }

            // KHR_materials_transmission: glass, a lens, a wrap (its factor; the texture is not
            // read).
            if (source->has_transmission != 0)
            {
                material.Transmission = source->transmission.transmission_factor;
            }

            material.AlphaMode = source->alpha_mode switch
            {
                cgltf_alpha_mode.cgltf_alpha_mode_mask => AlphaMode.Mask,
                cgltf_alpha_mode.cgltf_alpha_mode_blend => AlphaMode.Blend,
                _ => AlphaMode.Opaque,
            };

            material.AlphaCutoff = source->alpha_cutoff;
            material.DoubleSided = source->double_sided != 0;

            _ = model.AddMaterial(material);
        }
    }

    // --------------------------------------------------------------- textures

    private static TextureWrap WrapFrom(cgltf_wrap_mode mode) => mode switch
    {
        cgltf_wrap_mode.cgltf_wrap_mode_clamp_to_edge => TextureWrap.ClampToEdge,
        cgltf_wrap_mode.cgltf_wrap_mode_mirrored_repeat => TextureWrap.MirroredRepeat,
        _ => TextureWrap.Repeat,
    };

    private static TextureMinFilter MinFilterFrom(cgltf_filter_type filter) => filter switch
    {
        cgltf_filter_type.cgltf_filter_type_nearest => TextureMinFilter.Nearest,
        cgltf_filter_type.cgltf_filter_type_linear => TextureMinFilter.Linear,
        cgltf_filter_type.cgltf_filter_type_nearest_mipmap_nearest =>
            TextureMinFilter.NearestMipmapNearest,
        cgltf_filter_type.cgltf_filter_type_linear_mipmap_nearest =>
            TextureMinFilter.LinearMipmapNearest,
        cgltf_filter_type.cgltf_filter_type_nearest_mipmap_linear =>
            TextureMinFilter.NearestMipmapLinear,
        cgltf_filter_type.cgltf_filter_type_linear_mipmap_linear =>
            TextureMinFilter.LinearMipmapLinear,
        _ => TextureMinFilter.Nearest,
    };

    private static TextureMagFilter MagFilterFrom(cgltf_filter_type filter) => filter switch
    {
        cgltf_filter_type.cgltf_filter_type_nearest
            or cgltf_filter_type.cgltf_filter_type_nearest_mipmap_nearest
            or cgltf_filter_type.cgltf_filter_type_nearest_mipmap_linear
            => TextureMagFilter.Nearest,
        cgltf_filter_type.cgltf_filter_type_linear
            or cgltf_filter_type.cgltf_filter_type_linear_mipmap_nearest
            or cgltf_filter_type.cgltf_filter_type_linear_mipmap_linear
            => TextureMagFilter.Linear,
        _ => TextureMagFilter.Nearest,
    };

    private void LoadTextures(Diligent.Models.Model model)
    {
        for (nuint i = 0; i < m_data->textures_count; i++)
        {
            cgltf_texture* source = &m_data->textures[i];
            ModelTexture texture = new ModelTexture();

            if (source->name is not null)
            {
                texture.Name = FromCString(source->name);
            }
            else if ((source->image is not null) && (source->image->name is not null))
            {
                texture.Name = FromCString(source->image->name);
            }

            if (source->sampler is not null)
            {
                texture.SamplerIndex = (int)cgltf_sampler_index(m_data, source->sampler);
            }

            // MSFT_texture_dds: the texture names a PNG or a JPEG source for readers without DDS,
            // and the GPU ready DDS in the extension. The DDS is preferred where both are
            // shipped, which is what a Lumberyard export does.
            cgltf_image* preferred = source->image;
            for (nuint e = 0; e < source->extensions_count; e++)
            {
                cgltf_extension ext = source->extensions[e];
                if ((ext.name is null) || (ext.data is null)
                    || (FromCString(ext.name) != "MSFT_texture_dds"))
                {
                    continue;
                }

                int ddsIndex = ParseExtensionSource(ext.data);
                if ((ddsIndex >= 0) && ((nuint)ddsIndex < m_data->images_count))
                {
                    preferred = &m_data->images[ddsIndex];
                }
            }

            if (preferred is not null)
            {
                LoadTextureImage(preferred, texture);
            }

            _ = model.AddTexture(texture);
        }

        for (nuint i = 0; i < m_data->samplers_count; i++)
        {
            cgltf_sampler* source = &m_data->samplers[i];
            TextureSampler sampler = new TextureSampler
            {
                WrapS = WrapFrom(source->wrap_s),
                WrapT = WrapFrom(source->wrap_t),
                MinFilter = MinFilterFrom(source->min_filter),
                MagFilter = MagFilterFrom(source->mag_filter),
            };
            _ = model.AddSampler(sampler);
        }

        // A texture with no sampler of its own gets the glTF default, which is repeat on both
        // axes. Leaving the index at -1 would push the decision onto every renderer.
        foreach (ModelTexture texture in model.Textures)
        {
            if (texture.SamplerIndex < 0)
            {
                texture.SamplerIndex = model.AddSampler(new TextureSampler());
            }
        }
    }

    private void LoadTextureImage(cgltf_image* image, ModelTexture texture)
    {
        if (image->mime_type is not null)
        {
            texture.MimeType = FromCString(image->mime_type);
        }

        if (image->uri is not null)
        {
            string uri = FromCString(image->uri);
            texture.Uri = uri;

            if (uri.StartsWith("data:", StringComparison.Ordinal))
            {
                // A base64 payload carried inline, which is how a single file glTF ships its
                // images.
                Imaging.Image decoded = new Imaging.Image();
                if (LoadImageFromDataUri(image->uri, decoded))
                {
                    StoreImageData(decoded, texture);
                }
            }
            else
            {
                string imagePath = Path.Join(m_basePath, uri);

                // A DDS stays UNDECODED: it is GPU ready, and the pipeline passes its levels
                // through from the file rather than re-encoding them.
                if (Dds.IsDdsFile(imagePath))
                {
                    texture.SourceFile = imagePath;
                }
                else
                {
                    Imaging.Image external = new Imaging.Image();
                    if (ImageIO.LoadImage(imagePath, external).IsOk)
                    {
                        StoreImageData(external, texture);
                    }
                }
            }
        }
        else if (image->buffer_view is not null)
        {
            // Embedded in a buffer, which is how a GLB carries its images.
            byte* bufferData = cgltf_buffer_view_data(image->buffer_view);
            int size = (int)image->buffer_view->size;
            if ((bufferData is not null) && (size > 0))
            {
                Imaging.Image embedded = new Imaging.Image();
                if (ImageIO.LoadImageFromMemory(new ReadOnlySpan<byte>(bufferData, size),
                    embedded).IsOk)
                {
                    StoreImageData(embedded, texture);
                }
            }
        }
    }

    // ----------------------------------------------------------------- images

    private static TexturePixelFormat PixelFormatFrom(PixelFormat format) => format switch
    {
        PixelFormat.R8 => TexturePixelFormat.R8,
        PixelFormat.RG8 => TexturePixelFormat.RG8,
        PixelFormat.RGB8 => TexturePixelFormat.RGB8,
        PixelFormat.RGBA8 => TexturePixelFormat.RGBA8,
        PixelFormat.BGR8 => TexturePixelFormat.BGR8,
        PixelFormat.BGRA8 => TexturePixelFormat.BGRA8,
        _ => TexturePixelFormat.Unknown,
    };

    private static void StoreImageData(Imaging.Image image, ModelTexture texture)
    {
        texture.Width = (int)image.Width;
        texture.Height = (int)image.Height;
        texture.PixelFormat = PixelFormatFrom(image.Format);

        Span<byte> pixels = image.PixelData;
        if (!pixels.IsEmpty)
        {
            texture.SetData(pixels);
        }
    }

    /// The `source` integer of a `{"source": N}` extension body, cgltf handing an extension over
    /// as raw JSON, or minus one when there is none.
    private static int ParseExtensionSource(byte* json)
    {
        string text = FromCString(json);
        int key = text.IndexOf("\"source\"", StringComparison.Ordinal);
        if (key < 0)
        {
            return -1;
        }

        int at = key + 8;
        while ((at < text.Length)
            && ((text[at] == ' ') || (text[at] == ':') || (text[at] == '\t')
                || (text[at] == '\n') || (text[at] == '\r')))
        {
            at++;
        }

        if ((at >= text.Length) || (text[at] < '0') || (text[at] > '9'))
        {
            return -1;
        }

        int value = 0;
        while ((at < text.Length) && (text[at] >= '0') && (text[at] <= '9'))
        {
            value = (value * 10) + (text[at] - '0');
            at++;
        }

        return value;
    }

    /// Decodes a `data:` URI into an image.
    ///
    /// cgltf's own base64 decoder is used rather than a second one, so a payload it can read here
    /// is one it could read anywhere else in the file.
    private static bool LoadImageFromDataUri(byte* dataUri, Imaging.Image outImage)
    {
        // The shape is data:image/png;base64,<payload>, and only the payload matters.
        ReadOnlySpan<byte> text = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(dataUri);
        int comma = text.IndexOf((byte)',');
        if (comma < 0)
        {
            return false;
        }

        byte* payload = dataUri + comma + 1;
        int payloadLength = text.Length - comma - 1;

        // Four base64 characters carry three bytes. Padding makes this an over estimate by at most
        // two, which decodes fine and only leaves a couple of unread bytes.
        nuint estimatedSize = (nuint)((payloadLength * 3) / 4);

        void* decoded = null;
        cgltf_options options = default;
        if (cgltf_load_buffer_base64(&options, estimatedSize, payload, &decoded)
            != cgltf_result.cgltf_result_success)
        {
            return false;
        }

        try
        {
            return ImageIO.LoadImageFromMemory(
                new ReadOnlySpan<byte>(decoded, (int)estimatedSize), outImage).IsOk;
        }
        finally
        {
            // cgltf allocated it with its default allocator, which is malloc; the Beef freed it
            // the same way.
            NativeMemory.Free(decoded);
        }
    }
}
