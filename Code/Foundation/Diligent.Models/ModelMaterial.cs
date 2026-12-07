using Diligent.Core;

namespace Diligent.Models;

/// A model's material as its file authored it: metal-rough PBR, or the lighting model a legacy
/// format names (Phong, Lambert, unlit), which the import makes the matching built-in material of.
///
/// Texture references are INDICES into the model's texture list, not references, because that is
/// how the source formats express them and it survives the model being moved or serialized.
///
/// Colour factors are AUTHORED sRGB, as every colour is (the material property they become decodes
/// them for the GPU). A loader whose format stores them linear (glTF, FBX) encodes them.
public sealed class ModelMaterial
{
    public string Name = string.Empty;

    /// How it is lit; PBR unless its loader says otherwise.
    public ShadingModel Shading = ShadingModel.Pbr;

    /// Phong's and Lambert's diffuse, Unlit's colour too.
    public Float4 BaseColorFactor = new Float4(1, 1, 1, 1);

    public int BaseColorTextureIndex = -1;

    public float MetallicFactor = 1.0f;
    public float RoughnessFactor = 1.0f;

    /// The glTF style PACKED texture, with roughness in green and metallic in blue.
    public int MetallicRoughnessTextureIndex = -1;

    /// The FBX style SEPARATE greyscale maps. An importer bakes these into a packed texture;
    /// feeding either one straight into the packed slot bleeds one channel's values into the
    /// other two.
    public int SeparateRoughnessTextureIndex = -1;

    public int SeparateMetalnessTextureIndex = -1;

    public float NormalScale = 1.0f;
    public int NormalTextureIndex = -1;

    public float OcclusionStrength = 1.0f;
    public int OcclusionTextureIndex = -1;

    /// sRGB, like BaseColorFactor.
    public Float3 EmissiveFactor = Float3.Zero;

    /// A linear multiplier above the colour (glTF's KHR_materials_emissive_strength, FBX's
    /// emission factor): the intensity a ColorHdr carries in w.
    public float EmissiveIntensity = 1.0f;

    public int EmissiveTextureIndex = -1;

    /// The highlight (Phong): sRGB, times the file's specular factor; black: none.
    public Float3 SpecularColor = Float3.Zero;

    public int SpecularTextureIndex = -1;

    /// The highlight's exponent.
    public float Shininess = 20.0f;

    public AlphaMode AlphaMode = AlphaMode.Opaque;
    public float AlphaCutoff = 0.5f;

    /// The share of light the surface lets through, nought (none) to one (clear glass): glTF
    /// KHR_materials_transmission's factor, an FBX PBR shader's. The engine does not refract; an
    /// import draws a transmissive surface blended.
    public float Transmission;

    public bool DoubleSided;
}
