using System;

namespace Diligent.Shaders;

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

    /// The material's constants come from a table of every material's, by an index each instance
    /// carries, rather than from a block of its own: instances of many materials share a draw
    /// (MaterialTable). Not with Skinned, whose bone base the index takes the place of.
    MaterialTable = 8192,
}
