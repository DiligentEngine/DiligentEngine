using System;

namespace Diligent.RHI;

/// What a buffer may be used for. Every use must be declared at creation: a backend bakes
/// these into the allocation, and a use that was not asked for is not available later.
[Flags]
public enum BufferUsage : uint
{
    None = 0,
    CopySrc = 1,
    CopyDst = 2,
    Vertex = 4,
    Index = 8,
    Uniform = 16,
    /// Read write storage, an SSBO or a UAV. NOT compatible with CpuToGpu memory on DX12,
    /// where an upload heap cannot allow unordered access: use StorageRead for a buffer
    /// that is only read by shaders and still needs to be mapped.
    Storage = 32,
    StorageRead = 64,
    Indirect = 128,
    AccelStructInput = 256,
    ShaderBindingTable = 512,
    AccelStructScratch = 1024,
}
