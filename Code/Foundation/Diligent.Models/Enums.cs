namespace Diligent.Models;

/// How a material's alpha is treated.
public enum AlphaMode : uint
{
    Opaque,

    /// Cut out at a threshold, with no blending.
    Mask,
    Blend,
}

/// How an animation channel interpolates between its keyframes.
public enum AnimationInterpolation : uint
{
    Linear,

    /// Holds each keyframe's value until the next one, with no blending.
    Step,
    CubicSpline,
}

/// Which property of a bone an animation channel drives.
public enum AnimationPath : uint
{
    Translation,
    Rotation,
    Scale,

    /// Morph target weights.
    Weights,
}

/// An axis of a coordinate system.
///
/// Recorded as the source file reported it, so a later stage can correct for a file authored Z up
/// without guessing which way the model was meant to stand.
public enum CoordinateAxis : uint
{
    PositiveX,
    NegativeX,
    PositiveY,
    NegativeY,
    PositiveZ,
    NegativeZ,
}

/// How a mesh's indices are assembled into primitives.
///
/// These values are stored, so reordering them reinterprets every model already imported.
public enum PrimitiveTopology : uint
{
    Triangles,
    TriangleStrip,
    Lines,
    LineStrip,
    Points,
}

/// Why a model load did or did not work.
public enum ModelLoadResult : uint
{
    Ok,
    FileNotFound,
    ParseError,
    UnsupportedFormat,
    OutOfMemory,
    InvalidData,
}

/// How a texture is sampled when magnified.
public enum TextureMagFilter : uint
{
    Nearest,
    Linear,
}

/// How a texture is sampled when minified, including how mip levels are chosen.
public enum TextureMinFilter : uint
{
    Nearest,
    Linear,
    NearestMipmapNearest,
    LinearMipmapNearest,
    NearestMipmapLinear,
    LinearMipmapLinear,
}

/// The pixel format of a decoded texture.
///
/// Distinct from the image module's PixelFormat: this describes what an importer found in a model
/// file, which is a smaller set and is recorded before anything is decoded.
public enum TexturePixelFormat : uint
{
    Unknown,
    R8,
    RG8,
    RGB8,
    RGBA8,
    BGR8,
    BGRA8,
}

/// What a sampler does outside the zero to one range.
///
/// The Beef's [Scriptable(.AllPublic)] is gone: C# reflection is not opt in, so there is nothing
/// to annotate. Diligent.Input's InteractionKind made the same call.
public enum TextureWrap : uint
{
    Repeat,
    ClampToEdge,
    MirroredRepeat,
}

/// How a vertex element is stored, as opposed to what it means.
public enum VertexElementFormat : uint
{
    Float,
    Float2,
    Float3,
    Float4,
    Byte4,
    UShort2,
    UShort4,
}

/// What a vertex element means, as opposed to how it is stored.
public enum VertexSemantic : uint
{
    Position,
    Normal,
    TexCoord,
    Color,
    Tangent,
    Joints,
    Weights,
}

/// How a material was authored to be lit: the built-in material the import makes of it.
public enum ShadingModel : byte
{
    /// Metal-rough PBR (glTF's, and an FBX or OBJ material with PBR data).
    Pbr,

    /// Diffuse plus a specular highlight (an FBX Phong material, a classic OBJ .mtl).
    Phong,

    /// Diffuse alone (an FBX Lambert material).
    Lambert,

    /// Its colour as it is, no light (glTF KHR_materials_unlit).
    Unlit,
}
