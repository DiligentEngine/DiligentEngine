using Diligent.Geometry;

namespace Diligent.Editor.Materials;

/// The primitive shapes a material previews on, in the order the page's Shape row lists them.
/// Index zero, the sphere, is the default and what an out of range index builds.
public static class MaterialPreviewShapes
{
    public static readonly string[] Names = ["Sphere", "Cube", "Plane", "Cylinder", "Torus", "Cone"];

    /// Sized so each fills the preview framing comparably.
    public static StaticMesh Build(uint shape) => shape switch
    {
        1 => Primitives.Cube(1.4f),
        2 => Primitives.Plane(2.0f, 2.0f),
        3 => Primitives.Cylinder(0.7f, 1.6f, 48),
        4 => Primitives.Torus(0.8f, 0.35f, 48, 24),
        5 => Primitives.Cone(0.8f, 1.6f, 48),
        _ => Primitives.Sphere(1.0f, 48, 24),
    };
}
