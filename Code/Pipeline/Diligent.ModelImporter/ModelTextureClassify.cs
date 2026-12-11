using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Models;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter;

/// Working out what each of a model's textures is FOR, which decides how it is cooked.
internal static class ModelTextureClassify
{
    /// Marks every texture that must stay LINEAR.
    ///
    /// A data map, being a normal, a metal and roughness pair packed or separate, or an occlusion
    /// map, carries values rather than colour: decoding one as sRGB corrupts it, a flat normal's
    /// half becoming about a fifth. Colour maps are sRGB encoded and stay that way.
    ///
    /// A texture referenced BOTH ways classifies as linear, which is rare and is the safer of the
    /// two mistakes: correctness of data beats correctness of colour.
    public static void LinearTextures(Models.Model model, List<bool> outLinear)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(outLinear);

        outLinear.Clear();
        CollectionsMarshal.SetCount(outLinear, model.Textures.Length);

        foreach (ModelMaterial material in model.Materials)
        {
            if (material == null)
            {
                continue;
            }

            Mark(outLinear, material.NormalTextureIndex);
            Mark(outLinear, material.MetallicRoughnessTextureIndex);
            Mark(outLinear, material.SeparateRoughnessTextureIndex);
            Mark(outLinear, material.SeparateMetalnessTextureIndex);
            Mark(outLinear, material.OcclusionTextureIndex);
        }

        static void Mark(List<bool> linear, int index)
        {
            if ((index >= 0) && (index < linear.Count))
            {
                linear[index] = true;
            }
        }
    }

    /// Marks every texture a material binds in its NORMAL slot.
    ///
    /// That is the usage a file backed texture asset carries; the other linear slots, the packed or
    /// separate metal and roughness ones and occlusion, are data masks instead.
    public static void NormalTextures(Models.Model model, List<bool> outNormal)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(outNormal);

        outNormal.Clear();
        CollectionsMarshal.SetCount(outNormal, model.Textures.Length);

        foreach (ModelMaterial material in model.Materials)
        {
            if (material == null)
            {
                continue;
            }

            int index = material.NormalTextureIndex;
            if ((index >= 0) && (index < outNormal.Count))
            {
                outNormal[index] = true;
            }
        }
    }

    /// A transmissive (glass) surface that is otherwise opaque: the engine does not refract, so it
    /// draws blended, its base colour's alpha carrying the opacity (ModelMaterialBuild).
    public static bool DrawsTransmissive(ModelMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);

        return (material.Transmission > 0.0f) && (material.AlphaMode == AlphaMode.Opaque)
            && (material.Shading == ShadingModel.Pbr);
    }

    /// The alpha a cutoff compares against, in the 1/255 steps the cook keeps coverage in. 0: a
    /// cutoff everything passes, which has no coverage to keep.
    public static byte AlphaCutoffStep(float cutoff) =>
        (byte)((Clamp(cutoff, 0.0f, 1.0f) * 255.0f) + 0.5f);

    /// How a material reads its base colour's alpha: tested against its cutoff (Mask), blended
    /// (Blend, or a transmissive surface the engine draws blended), or not at all (opaque).
    public static BaseAlphaUse BaseColorAlphaUse(ModelMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);

        if (material.AlphaMode == AlphaMode.Mask)
        {
            return (AlphaCutoffStep(material.AlphaCutoff) > 0)
                ? BaseAlphaUse.Tested
                : BaseAlphaUse.Ignored;
        }

        if ((material.AlphaMode == AlphaMode.Blend) || DrawsTransmissive(material))
        {
            return BaseAlphaUse.Blended;
        }

        return BaseAlphaUse.Ignored;
    }

    /// Per texture, what the materials taking it as their base colour need of its alpha
    /// (TextureAlphaUses), parallel to the model's textures.
    public static void ClassifyBaseColorAlpha(Models.Model model, List<TextureAlphaUses> outUses)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(outUses);

        outUses.Clear();
        for (int i = 0; i < model.Textures.Length; i++)
        {
            outUses.Add(new TextureAlphaUses());
        }

        foreach (ModelMaterial material in model.Materials)
        {
            if ((material == null) || (material.BaseColorTextureIndex < 0)
                || (material.BaseColorTextureIndex >= outUses.Count))
            {
                continue;
            }

            TextureAlphaUses uses = outUses[material.BaseColorTextureIndex];
            switch (BaseColorAlphaUse(material))
            {
                case BaseAlphaUse.Tested:
                    byte step = AlphaCutoffStep(material.AlphaCutoff);
                    int at = 0;
                    while ((at < uses.Cutoffs.Count) && (uses.Cutoffs[at] < step))
                    {
                        at++;
                    }

                    if ((at == uses.Cutoffs.Count) || (uses.Cutoffs[at] != step))
                    {
                        uses.Cutoffs.Insert(at, step);
                    }

                    break;
                case BaseAlphaUse.Blended:
                    uses.Blended = true;
                    break;
                case BaseAlphaUse.Ignored:
                default:
                    break;
            }
        }
    }

    /// The key of a texture's copy that keeps `cutoff`'s coverage (TextureAlphaUses).
    public static ulong AlphaCopyKey(int textureIndex, byte cutoff) =>
        ((ulong)textureIndex << 8) | cutoff;

    /// The name suffix of that copy: the cutoff in thousandths, distinct for distinct steps.
    public static string AlphaCopySuffix(byte cutoff) =>
        $"_cutoff{(((uint)cutoff * 1000) + 127) / 255}";
}

/// How a material reads its base colour's alpha.
internal enum BaseAlphaUse
{
    Ignored,
    Tested,
    Blended,
}

/// What the materials taking a texture as their base colour need of its alpha: the cutoffs they
/// test it at (distinct AlphaCutoffStep values, ascending), each needing mipmaps that keep that
/// cutoff's coverage (TextureAsset.PreserveAlphaCoverage), or leaves and grass thin out and vanish
/// with distance; and whether one blends with it, which needs the alpha as authored. An opaque
/// material reads no alpha and takes any of them.
internal sealed class TextureAlphaUses
{
    public List<byte> Cutoffs { get; } = [];

    public bool Blended;

    /// The cutoff whose coverage the texture's own asset keeps (0: none): the first tested one,
    /// unless a material blends with it, which keeps the plain asset. Every other cutoff gets an
    /// asset of its own.
    public byte OwnCutoff => (!Blended && (Cutoffs.Count != 0)) ? Cutoffs[0] : (byte)0;
}
