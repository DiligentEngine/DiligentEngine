namespace Diligent.Materials;

/// The depth test and write preset.
///
/// The Beef's `[Scriptable(.AllPublic)]` is dropped here as everywhere, under the no-scripting
/// decision.
public enum DepthMode : byte
{
    Disabled,
    ReadWrite,

    /// Tests but does not write, which is what a transparent pass wants: it must not occlude what
    /// comes after it.
    ReadOnly,
    WriteOnly,
}

/// The face culling preset.
///
/// DISTINCT from the RHI's CullMode so the material layer stays RHI agnostic at the data level: a
/// material is data that an editor writes and a cook stores, and it should not carry a GPU enum
/// into an asset file. Mapped when the pipeline is built.
public enum CullModeConfig : byte
{
    None,
    Back,
    Front,
}

/// A blend PRESET, resolved to a concrete blend state when the pipeline is built.
///
/// A preset rather than the state itself, because the state is a dozen fields that almost always
/// take one of these handful of shapes, and naming the shape is what an artist actually chooses.
public enum BlendMode : byte
{
    Opaque,

    /// Opaque, with the shader discarding below a threshold.
    Masked,
    AlphaBlend,

    /// Adds its colour weighted by its alpha (BlendState.AlphaAdditive): a glow that fades
    /// with its alpha, a tinted mesh particle's included.
    Additive,
    Multiply,
    PremultipliedAlpha,

    /// Draws no colour: it moves the picture behind it. Its shader must be a distortion surface
    /// (`// surface: distortion`), which writes the offset; a material and shader that disagree
    /// are refused.
    Distortion,
}

/// The predefined vertex layouts, which are the byte formats meshes and sprites supply.
public enum VertexLayoutType : byte
{
    /// Procedural: no vertex input at all.
    None,

    /// float3. A skybox or a shadow depth pass.
    PositionOnly,

    /// float3 + float2 + float4. Sprites and particles.
    PositionUVColor,

    /// float3 + float3 + float2.
    MeshNoTangent,

    /// The above plus a packed colour and a tangent.
    Mesh,

    /// The static stream, with the joints and weights arriving in a SEPARATE buffer.
    SkinnedMesh,
    Custom,

    /// A mesh's depth only stream: float3 position (location 0) + float2 uv (location 2), 20
    /// bytes, which the shadow and depth prepass draws read instead of the full vertex. Last, so
    /// the stored values of the others (a material's vertex layout) keep their meaning.
    DepthStream,
}

/// The kind of a declared material property.
///
/// This is the whole point of the data driven model: a material DECLARES what it exposes, and the
/// material system infers the GPU bind group layout from the declarations. Scalars, vectors and
/// matrices pack into the material's uniform buffer; textures and samplers become bind group
/// entries of their own. A new material with a new shader then needs no renderer change at all.
public enum MaterialPropertyType : byte
{
    Float,
    Float2,
    Float3,
    Float4,
    Int,
    Int2,
    Int3,
    Int4,
    Matrix4x4,
    Texture2D,
    TextureCube,
    Sampler,

    /// A colour as authored: sRGB, as a picker and a hex code show it (rgba, 16 bytes). The GPU
    /// receives it decoded to linear (alpha as is), so a shader reads a linear float4.
    Color,

    /// A colour that may be brighter than white: an sRGB colour in rgb and a linear intensity in
    /// a (16 bytes). The GPU receives linear rgb times the intensity, and a of one.
    ColorHdr,
}
