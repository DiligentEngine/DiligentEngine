using System;
using Diligent.Core.IO;
using Diligent.Image.DDS;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Models;
using Ufbx;

namespace Diligent.Model.FBX;

/// Textures: their images, where those images actually live, and what their alpha says about
/// blending.
public sealed unsafe partial class FbxLoader
{
    // --------------------------------------------------------------- textures

    private void LoadTextures(Diligent.Models.Model model)
    {
        for (int i = 0; i < (int)m_scene->textures.count; i++)
        {
            ufbx_texture* source = m_scene->textures.data[i];
            uint typedId = source->element.typed_id;

            // A material may already have created the entry; otherwise this is its first mention
            // and it gets one now.
            ModelTexture texture;
            if (m_textureToIndex.TryGetValue(typedId, out int existing))
            {
                texture = model.Textures[existing];
            }
            else
            {
                texture = new ModelTexture { Name = FromUfbx(source->element.name) };
                m_textureToIndex[typedId] = model.AddTexture(texture);
            }

            if ((source->content.size > 0) && (source->content.data is not null))
            {
                // Carried inside the file, which is how a single file FBX ships.
                Imaging.Image embedded = new Imaging.Image();
                if (ImageIO.LoadImageFromMemory(
                    new ReadOnlySpan<byte>(source->content.data, (int)source->content.size),
                    embedded).IsOk)
                {
                    StoreImageData(embedded, texture);
                }
            }
            else if (source->has_file != 0)
            {
                ResolveExternalImage(source, texture);
            }

            // Every texture gets its own sampler, because FBX carries the wrap mode on the texture
            // rather than on a shared sampler the way glTF does.
            TextureSampler sampler = new TextureSampler
            {
                WrapS = WrapFrom(source->wrap_u),
                WrapT = WrapFrom(source->wrap_v),
            };
            texture.SamplerIndex = model.AddSampler(sampler);
        }
    }

    /// Finds an image the file points at, which is rarely where it says it is.
    ///
    /// An FBX records the path the artist's machine used, so the recorded path, the bare filename
    /// beside the model, and then a walk up the parent directories are all tried. Content moves
    /// between machines and the reference does not follow it; refusing to look would mean most FBX
    /// files load untextured.
    private void ResolveExternalImage(ufbx_texture* source, ModelTexture texture)
    {
        string relative = FromUfbx(source->relative_filename);

        // A file that records no relative name at all still has the absolute one below.
        if (relative.Length > 0)
        {
            // As recorded, relative to the model.
            if (TryLoadInto(Path.Join(m_basePath, relative), texture))
            {
                return;
            }

            // Just the filename, beside the model: the usual case when a project has been copied
            // and the directories above it differ.
            string filename = new string(Path.Filename(relative));
            if ((filename.Length > 0)
                && TryLoadInto(Path.Join(m_basePath, filename), texture))
            {
                return;
            }

            // Then upwards, a few levels: a textures directory beside the models directory is the
            // common layout, and the recorded path is relative to the project root.
            string searchDir = m_basePath;
            for (int depth = 0; depth < ParentSearchDepth; depth++)
            {
                string parent = new string(Path.Parent(searchDir));
                if ((parent.Length == 0) || (parent == searchDir))
                {
                    break;
                }

                if (TryLoadInto(Path.Join(parent, relative), texture))
                {
                    return;
                }

                searchDir = parent;
            }
        }

        // Last, the absolute name. ufbx resolves the recorded path against the file it came from
        // and normalises it, so this is usually the one that lands when the content sits where the
        // model says it does and only the separators were foreign.
        string absolute = FromUfbx(source->filename);
        if (absolute.Length > 0)
        {
            _ = TryLoadInto(absolute, texture);
        }
    }

    /// Takes the file at `path`: a DDS stays UNDECODED, being GPU ready, so the pipeline passes its
    /// levels through from the file; anything else decodes here.
    private static bool TryLoadInto(string path, ModelTexture texture)
    {
        if (!FileSystem.FileExists(path))
        {
            return false;
        }

        if (Dds.IsDdsFile(path))
        {
            texture.SourceFile = path;
        }
        else
        {
            Imaging.Image image = new Imaging.Image();
            if (!ImageIO.LoadImage(path, image).IsOk)
            {
                return false;
            }

            StoreImageData(image, texture);
        }

        // Recorded so a later step can tell two textures apart by where they came from, which is
        // how the importer avoids importing one image twice.
        texture.Uri = path;
        return true;
    }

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

    private static TextureWrap WrapFrom(ufbx_wrap_mode mode) => mode switch
    {
        ufbx_wrap_mode.UFBX_WRAP_CLAMP => TextureWrap.ClampToEdge,
        _ => TextureWrap.Repeat,
    };

    // ---------------------------------------------------------- alpha detection

    /// Works out which materials need blending by LOOKING at their base colour texture.
    ///
    /// FBX has no alpha mode the way glTF does, so a cutout leaf and an opaque wall are
    /// indistinguishable from the material alone. Scanning the alpha channel is what other engines
    /// do too, and getting it wrong means either sorting everything (slow) or drawing foliage as
    /// opaque rectangles (visibly wrong).
    private static void DetectAlphaFromTextures(Diligent.Models.Model model)
    {
        foreach (ModelMaterial material in model.Materials)
        {
            // A material that already said what it wants is left alone.
            if (material.AlphaMode != AlphaMode.Opaque)
            {
                continue;
            }

            if ((material.BaseColorTextureIndex < 0)
                || (material.BaseColorTextureIndex >= model.Textures.Length))
            {
                continue;
            }

            ModelTexture texture = model.Textures[material.BaseColorTextureIndex];
            if (!texture.HasEmbeddedData)
            {
                continue;
            }

            // Only a format that HAS an alpha channel can say anything about alpha.
            int bytesPerPixel = BytesPerPixelOf(texture.PixelFormat);
            if (bytesPerPixel != 4)
            {
                continue;
            }

            int alphaOffset = AlphaOffsetOf(texture.PixelFormat);
            if (alphaOffset < 0)
            {
                continue;
            }

            int pixelCount = texture.Width * texture.Height;
            if ((pixelCount * bytesPerPixel) > texture.DataSize)
            {
                continue; // A truncated texture says nothing.
            }

            ReadOnlySpan<byte> data = texture.Data;
            int transparent = 0;
            int gradient = 0;
            for (int p = 0; p < pixelCount; p++)
            {
                byte alpha = data[(p * bytesPerPixel) + alphaOffset];
                if (alpha == 255)
                {
                    continue;
                }

                if (alpha == 0)
                {
                    transparent++;
                }
                else
                {
                    gradient++;
                }
            }

            if ((transparent == 0) && (gradient == 0))
            {
                continue; // Every pixel is opaque, so it is an opaque material.
            }

            // Mostly partial alpha means real translucency, which needs blending and the sorting
            // that comes with it. A hard edge between opaque and clear is a cutout, which masks
            // instead and stays cheap.
            float gradientRatio = gradient / (float)pixelCount;
            if (gradientRatio > 0.25f)
            {
                material.AlphaMode = AlphaMode.Blend;
            }
            else
            {
                material.AlphaMode = AlphaMode.Mask;
                material.AlphaCutoff = 0.2f;
            }
        }
    }

    private static int BytesPerPixelOf(TexturePixelFormat format) => format switch
    {
        TexturePixelFormat.RGBA8 or TexturePixelFormat.BGRA8 => 4,
        TexturePixelFormat.RGB8 or TexturePixelFormat.BGR8 => 3,
        TexturePixelFormat.RG8 => 2,
        TexturePixelFormat.R8 => 1,
        _ => 0,
    };

    /// Where the alpha byte sits, or -1 when the format has none. Both RGBA and BGRA put it last:
    /// only the colour order differs.
    private static int AlphaOffsetOf(TexturePixelFormat format) => format switch
    {
        TexturePixelFormat.RGBA8 or TexturePixelFormat.BGRA8 => 3,
        _ => -1,
    };
}
