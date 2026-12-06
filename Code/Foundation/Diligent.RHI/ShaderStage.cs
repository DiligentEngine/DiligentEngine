using System;

namespace Diligent.RHI;

/// Which shader stages a binding or a push constant range is visible to.
///
/// Naming only the stages that actually read a binding matters on DX12, where visibility
/// is part of the root signature and a narrower one costs less.
[Flags]
public enum ShaderStage : uint
{
    None = 0,
    Vertex = 1,
    Fragment = 2,
    Compute = 4,
    Mesh = 8,
    Task = 16,
    RayGen = 32,
    ClosestHit = 64,
    Miss = 128,
    AnyHit = 256,
    Intersection = 512,
    Callable = 1024,

    AllGraphics = Vertex | Fragment,
    /// Every stage above, which is the eleven bits and not a full word.
    All = 0x7FF,
}
