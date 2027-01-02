namespace Diligent.Render;

using Diligent.Materials;

/// The BUILT IN render categories, and the limits the registry works within.
///
/// A category is a plain number rather than an enum so a subsystem outside this module can claim
/// one without editing anything here: particles and world space UI are extensions, and an enum
/// would make every extension a change to the core.
public static class RenderCategories
{
    /// Depth sorted front to back, which is what makes early depth rejection work.
    public const ushort Opaque = 0;

    /// Alpha tested, and sorted like the opaque ones.
    public const ushort Masked = 1;

    /// Depth sorted BACK TO FRONT, because blending is order dependent.
    public const ushort Transparent = 2;

    public const ushort Sky = 3;

    public const ushort Decal = 4;

    public const ushort Light = 5;

    public const ushort ReflectionProbe = 6;

    public const ushort GUI = 7;

    public const ushort Particle = 8;

    /// After tone mapping and depth tested, which is what a world space panel needs to keep its
    /// authored colours and still be occluded.
    public const ushort WorldUI = 9;

    /// Writes screen offsets rather than colour, sorted back to front like the blended work.
    public const ushort Distortion = 10;

    public const ushort BuiltinCount = 11;

    /// The registry's table size, with room for extensions.
    public const ushort MaxCategories = 64;

    /// The category a material draws in, the dispatch and sort key: Masked for an alpha tested
    /// cut-out, or for an opaque material whose shader moves its vertices (it draws its depth with
    /// a program of its own, Material.DepthShaderName, compiled apart from its forward one: the
    /// forward pass's equal test against the camera depth prepass would flicker where they differ,
    /// so it stays out of the prepass, as a fading mesh does); Distortion for a material that
    /// moves the picture behind it; Transparent for another blend; else Opaque.
    public static ushort CategoryForMaterial(Material? material)
    {
        if (material == null)
        {
            return Opaque;
        }

        switch (material.Pipeline.BlendMode)
        {
            case BlendMode.Opaque:
                return string.IsNullOrEmpty(material.DepthShaderName) ? Opaque : Masked;
            case BlendMode.Masked:
                return Masked;
            case BlendMode.Distortion:
                return Distortion;
            default:
                return Transparent;
        }
    }

    /// The category a mesh's slot draws in: its material's, an opaque one Masked while the mesh
    /// fades (the screen door dither keeps it out of the depth prepass, whose depth would hide what
    /// shows through it).
    public static ushort MeshSlotCategory(Material? material, float fade)
    {
        ushort category = CategoryForMaterial(material);
        return ((fade > 0.0f) && (category == Opaque)) ? Masked : category;
    }
}
