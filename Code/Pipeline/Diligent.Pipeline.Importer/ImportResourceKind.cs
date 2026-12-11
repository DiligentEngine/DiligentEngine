namespace Diligent.Pipeline.Importer;

/// What kind of asset an import plan entry would create, which is how the review dialog groups
/// them.
public enum ImportResourceKind : byte
{
    Texture,
    Material,
    Mesh,
    Skeleton,
    AnimationClip,
    Collision,

    /// A single asset importer's one product, being a texture, an image, audio, a font, and so on:
    /// the whole file is the resource.
    Asset,
}

/// What the Beef declared as an `extension` on the enum: C# has extension methods for the same
/// job, and the names keep their property spelling.
public static class ImportResourceKindExtensions
{
    /// The heading the review dialog puts this group under.
    public static string Label(this ImportResourceKind kind) => kind switch
    {
        ImportResourceKind.Texture => "Textures",
        ImportResourceKind.Material => "Materials",
        ImportResourceKind.Mesh => "Meshes",
        ImportResourceKind.Skeleton => "Skeleton",
        ImportResourceKind.AnimationClip => "Animation Clips",
        ImportResourceKind.Collision => "Collision",
        _ => "Asset",
    };

    /// One resource of this kind, as a heading over it says ("Material", "Animation clip").
    public static string ItemName(this ImportResourceKind kind) => kind switch
    {
        ImportResourceKind.Texture => "Texture",
        ImportResourceKind.Material => "Material",
        ImportResourceKind.Mesh => "Mesh",
        ImportResourceKind.Skeleton => "Skeleton",
        ImportResourceKind.AnimationClip => "Animation clip",
        ImportResourceKind.Collision => "Collision shape",
        _ => "Asset",
    };
}
