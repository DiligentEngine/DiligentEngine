namespace Diligent.Shaders;

using global::System;

/// Compile time permutation bits.
///
/// Each set flag becomes a #define prepended before the compile, so a shader #ifdefs
/// features into specialised, branch free permutations rather than branching at runtime.
///
/// Render state, blending, culling and depth, is NOT here: that is the material layer's
/// pipeline configuration. These are only the bits that change the CODE.
[Flags]
public enum ShaderFlags : uint
{
    None = 0,
    Skinned = 1,
    Instanced = 2,
    AlphaTest = 4,
    NormalMap = 8,
    Emissive = 16,
    VertexColors = 32,
    ReceiveShadows = 64,

    /// Forward MRT: the stage also writes a view space normal and motion.
    GBuffer = 128,

    /// A vertex sway driven by the material's Wind group (the Wind effect, wind.hlsli).
    Wind = 256,

    /// Terrain: a holed chunk's fragments discard against the bilinear hole mask.
    Holes = 512,

    /// A faded mesh: its fragments discard by a screen door pattern (a cutaway).
    Dither = 1024,

    /// A depth only pass reading the mesh's slim position and uv stream
    /// (VertexLayoutType.DepthStream) instead of the full 52 byte vertex.
    DepthStream = 2048,

    /// Nothing in the view reads motion vectors: the forward family's vertex stage passes on
    /// no clip positions for them and the G-buffer pass writes no motion. Absent from a
    /// stage's variants, the stage keeps its motion, so a shader that does not declare it
    /// works as it did; a shader declares it in both stages or neither.
    NoMotion = 4096,

    /// The material's constants come from the renderer's one buffer of every material's, at a row
    /// each instance carries, not from a buffer of the material's own: draws that differ only by
    /// their constants are then one draw. A shader declares it in both forward stages; one that
    /// does not keeps its material's buffer.
    MaterialTable = 8192,

    /// The stage writes its colour encoded (sRGB), for a pass that draws through its target's
    /// UNORM view and so blends the values the target stores: the post tonemap pass of a camera
    /// that blends encoded (color.hlsli's EncodeOutput).
    EncodedOutput = 16384,
}
