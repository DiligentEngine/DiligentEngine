// Generated from SDL3's SDL_gpu.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * An opaque handle representing the SDL_GPU context.
 *
 * \since This struct is available since SDL 3.2.0.
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUDevice : System.IEquatable<SDL_GPUDevice>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUDevice other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUDevice other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUDevice a, SDL_GPUDevice b) => a.Equals(b);
    public static bool operator !=(SDL_GPUDevice a, SDL_GPUDevice b) => !a.Equals(b);
}
/*
 * An opaque handle representing a buffer.
 *
 * Used for vertices, indices, indirect draw commands, and general compute
 * data.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUBuffer
 * \sa SDL_UploadToGPUBuffer
 * \sa SDL_DownloadFromGPUBuffer
 * \sa SDL_CopyGPUBufferToBuffer
 * \sa SDL_BindGPUVertexBuffers
 * \sa SDL_BindGPUIndexBuffer
 * \sa SDL_BindGPUVertexStorageBuffers
 * \sa SDL_BindGPUFragmentStorageBuffers
 * \sa SDL_DrawGPUPrimitivesIndirect
 * \sa SDL_DrawGPUIndexedPrimitivesIndirect
 * \sa SDL_BindGPUComputeStorageBuffers
 * \sa SDL_DispatchGPUComputeIndirect
 * \sa SDL_ReleaseGPUBuffer
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUBuffer : System.IEquatable<SDL_GPUBuffer>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUBuffer other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUBuffer other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUBuffer a, SDL_GPUBuffer b) => a.Equals(b);
    public static bool operator !=(SDL_GPUBuffer a, SDL_GPUBuffer b) => !a.Equals(b);
}
/*
 * An opaque handle representing a transfer buffer.
 *
 * Used for transferring data to and from the device.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUTransferBuffer
 * \sa SDL_MapGPUTransferBuffer
 * \sa SDL_UnmapGPUTransferBuffer
 * \sa SDL_UploadToGPUBuffer
 * \sa SDL_UploadToGPUTexture
 * \sa SDL_DownloadFromGPUBuffer
 * \sa SDL_DownloadFromGPUTexture
 * \sa SDL_ReleaseGPUTransferBuffer
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUTransferBuffer : System.IEquatable<SDL_GPUTransferBuffer>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUTransferBuffer other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUTransferBuffer other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUTransferBuffer a, SDL_GPUTransferBuffer b) => a.Equals(b);
    public static bool operator !=(SDL_GPUTransferBuffer a, SDL_GPUTransferBuffer b) => !a.Equals(b);
}
/*
 * An opaque handle representing a texture.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUTexture
 * \sa SDL_UploadToGPUTexture
 * \sa SDL_DownloadFromGPUTexture
 * \sa SDL_CopyGPUTextureToTexture
 * \sa SDL_BindGPUVertexSamplers
 * \sa SDL_BindGPUVertexStorageTextures
 * \sa SDL_BindGPUFragmentSamplers
 * \sa SDL_BindGPUFragmentStorageTextures
 * \sa SDL_BindGPUComputeStorageTextures
 * \sa SDL_GenerateMipmapsForGPUTexture
 * \sa SDL_BlitGPUTexture
 * \sa SDL_ReleaseGPUTexture
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUTexture : System.IEquatable<SDL_GPUTexture>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUTexture other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUTexture other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUTexture a, SDL_GPUTexture b) => a.Equals(b);
    public static bool operator !=(SDL_GPUTexture a, SDL_GPUTexture b) => !a.Equals(b);
}
/*
 * An opaque handle representing a sampler.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUSampler
 * \sa SDL_BindGPUVertexSamplers
 * \sa SDL_BindGPUFragmentSamplers
 * \sa SDL_ReleaseGPUSampler
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUSampler : System.IEquatable<SDL_GPUSampler>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUSampler other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUSampler other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUSampler a, SDL_GPUSampler b) => a.Equals(b);
    public static bool operator !=(SDL_GPUSampler a, SDL_GPUSampler b) => !a.Equals(b);
}
/*
 * An opaque handle representing a compiled shader object.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUShader
 * \sa SDL_CreateGPUGraphicsPipeline
 * \sa SDL_ReleaseGPUShader
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUShader : System.IEquatable<SDL_GPUShader>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUShader other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUShader other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUShader a, SDL_GPUShader b) => a.Equals(b);
    public static bool operator !=(SDL_GPUShader a, SDL_GPUShader b) => !a.Equals(b);
}
/*
 * An opaque handle representing a compute pipeline.
 *
 * Used during compute passes.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUComputePipeline
 * \sa SDL_BindGPUComputePipeline
 * \sa SDL_ReleaseGPUComputePipeline
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUComputePipeline : System.IEquatable<SDL_GPUComputePipeline>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUComputePipeline other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUComputePipeline other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUComputePipeline a, SDL_GPUComputePipeline b) => a.Equals(b);
    public static bool operator !=(SDL_GPUComputePipeline a, SDL_GPUComputePipeline b) => !a.Equals(b);
}
/*
 * An opaque handle representing a graphics pipeline.
 *
 * Used during render passes.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 * \sa SDL_BindGPUGraphicsPipeline
 * \sa SDL_ReleaseGPUGraphicsPipeline
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUGraphicsPipeline : System.IEquatable<SDL_GPUGraphicsPipeline>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUGraphicsPipeline other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUGraphicsPipeline other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUGraphicsPipeline a, SDL_GPUGraphicsPipeline b) => a.Equals(b);
    public static bool operator !=(SDL_GPUGraphicsPipeline a, SDL_GPUGraphicsPipeline b) => !a.Equals(b);
}
/*
 * An opaque handle representing a command buffer.
 *
 * Most state is managed via command buffers. When setting state using a
 * command buffer, that state is local to the command buffer.
 *
 * Commands only begin execution on the GPU once SDL_SubmitGPUCommandBuffer is
 * called. Once the command buffer is submitted, it is no longer valid to use
 * it.
 *
 * Command buffers are executed in submission order. If you submit command
 * buffer A and then command buffer B all commands in A will begin executing
 * before any command in B begins executing.
 *
 * In multi-threading scenarios, you should only access a command buffer on
 * the thread you acquired it from.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_AcquireGPUCommandBuffer
 * \sa SDL_SubmitGPUCommandBuffer
 * \sa SDL_SubmitGPUCommandBufferAndAcquireFence
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUCommandBuffer : System.IEquatable<SDL_GPUCommandBuffer>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUCommandBuffer other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUCommandBuffer other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUCommandBuffer a, SDL_GPUCommandBuffer b) => a.Equals(b);
    public static bool operator !=(SDL_GPUCommandBuffer a, SDL_GPUCommandBuffer b) => !a.Equals(b);
}
/*
 * An opaque handle representing a render pass.
 *
 * This handle is transient and should not be held or referenced after
 * SDL_EndGPURenderPass is called.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BeginGPURenderPass
 * \sa SDL_EndGPURenderPass
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPURenderPass : System.IEquatable<SDL_GPURenderPass>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPURenderPass other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPURenderPass other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPURenderPass a, SDL_GPURenderPass b) => a.Equals(b);
    public static bool operator !=(SDL_GPURenderPass a, SDL_GPURenderPass b) => !a.Equals(b);
}
/*
 * An opaque handle representing a compute pass.
 *
 * This handle is transient and should not be held or referenced after
 * SDL_EndGPUComputePass is called.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BeginGPUComputePass
 * \sa SDL_EndGPUComputePass
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUComputePass : System.IEquatable<SDL_GPUComputePass>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUComputePass other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUComputePass other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUComputePass a, SDL_GPUComputePass b) => a.Equals(b);
    public static bool operator !=(SDL_GPUComputePass a, SDL_GPUComputePass b) => !a.Equals(b);
}
/*
 * An opaque handle representing a copy pass.
 *
 * This handle is transient and should not be held or referenced after
 * SDL_EndGPUCopyPass is called.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BeginGPUCopyPass
 * \sa SDL_EndGPUCopyPass
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUCopyPass : System.IEquatable<SDL_GPUCopyPass>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUCopyPass other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUCopyPass other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUCopyPass a, SDL_GPUCopyPass b) => a.Equals(b);
    public static bool operator !=(SDL_GPUCopyPass a, SDL_GPUCopyPass b) => !a.Equals(b);
}
/*
 * An opaque handle representing a fence.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_SubmitGPUCommandBufferAndAcquireFence
 * \sa SDL_QueryGPUFence
 * \sa SDL_WaitForGPUFences
 * \sa SDL_ReleaseGPUFence
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_GPUFence : System.IEquatable<SDL_GPUFence>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_GPUFence other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_GPUFence other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_GPUFence a, SDL_GPUFence b) => a.Equals(b);
    public static bool operator !=(SDL_GPUFence a, SDL_GPUFence b) => !a.Equals(b);
}
/*
 * Specifies the primitive topology of a graphics pipeline.
 *
 * If you are using POINTLIST you must include a point size output in the
 * vertex shader.
 *
 * - For HLSL compiling to SPIRV you must decorate a float output with
 *   [[vk::builtin("PointSize")]].
 * - For GLSL you must set the gl_PointSize builtin.
 * - For MSL you must include a float output with the [[point_size]]
 *   decorator.
 *
 * Note that sized point topology is totally unsupported on D3D12. Any size
 * other than 1 will be ignored. In general, you should avoid using point
 * topology for both compatibility and performance reasons. You WILL regret
 * using it.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUPrimitiveType
{
    SDL_GPU_PRIMITIVETYPE_TRIANGLELIST = 0,
    SDL_GPU_PRIMITIVETYPE_TRIANGLESTRIP = 1,
    SDL_GPU_PRIMITIVETYPE_LINELIST = 2,
    SDL_GPU_PRIMITIVETYPE_LINESTRIP = 3,
    SDL_GPU_PRIMITIVETYPE_POINTLIST = 4,
}
/*
 * Specifies how the contents of a texture attached to a render pass are
 * treated at the beginning of the render pass.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_BeginGPURenderPass
 */
public enum SDL_GPULoadOp
{
    SDL_GPU_LOADOP_LOAD = 0,
    SDL_GPU_LOADOP_CLEAR = 1,
    SDL_GPU_LOADOP_DONT_CARE = 2,
}
/*
 * Specifies how the contents of a texture attached to a render pass are
 * treated at the end of the render pass.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_BeginGPURenderPass
 */
public enum SDL_GPUStoreOp
{
    SDL_GPU_STOREOP_STORE = 0,
    SDL_GPU_STOREOP_DONT_CARE = 1,
    SDL_GPU_STOREOP_RESOLVE = 2,
    SDL_GPU_STOREOP_RESOLVE_AND_STORE = 3,
}
/*
 * Specifies the size of elements in an index buffer.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUIndexElementSize
{
    SDL_GPU_INDEXELEMENTSIZE_16BIT = 0,
    SDL_GPU_INDEXELEMENTSIZE_32BIT = 1,
}
/*
 * Specifies the pixel format of a texture.
 *
 * Texture format support varies depending on driver, hardware, and usage
 * flags. In general, you should use SDL_GPUTextureSupportsFormat to query if
 * a format is supported before using it. However, there are a few guaranteed
 * formats.
 *
 * FIXME: Check universal support for 32-bit component formats FIXME: Check
 * universal support for SIMULTANEOUS_READ_WRITE
 *
 * For SAMPLER usage, the following formats are universally supported:
 *
 * - R8G8B8A8_UNORM
 * - B8G8R8A8_UNORM
 * - R8_UNORM
 * - R8_SNORM
 * - R8G8_UNORM
 * - R8G8_SNORM
 * - R8G8B8A8_SNORM
 * - R16_FLOAT
 * - R16G16_FLOAT
 * - R16G16B16A16_FLOAT
 * - R32_FLOAT
 * - R32G32_FLOAT
 * - R32G32B32A32_FLOAT
 * - R11G11B10_UFLOAT
 * - R8G8B8A8_UNORM_SRGB
 * - B8G8R8A8_UNORM_SRGB
 * - D16_UNORM
 *
 * For COLOR_TARGET usage, the following formats are universally supported:
 *
 * - R8G8B8A8_UNORM
 * - B8G8R8A8_UNORM
 * - R8_UNORM
 * - R16_FLOAT
 * - R16G16_FLOAT
 * - R16G16B16A16_FLOAT
 * - R32_FLOAT
 * - R32G32_FLOAT
 * - R32G32B32A32_FLOAT
 * - R8_UINT
 * - R8G8_UINT
 * - R8G8B8A8_UINT
 * - R16_UINT
 * - R16G16_UINT
 * - R16G16B16A16_UINT
 * - R8_INT
 * - R8G8_INT
 * - R8G8B8A8_INT
 * - R16_INT
 * - R16G16_INT
 * - R16G16B16A16_INT
 * - R8G8B8A8_UNORM_SRGB
 * - B8G8R8A8_UNORM_SRGB
 *
 * For STORAGE usages, the following formats are universally supported:
 *
 * - R8G8B8A8_UNORM
 * - R8G8B8A8_SNORM
 * - R16G16B16A16_FLOAT
 * - R32_FLOAT
 * - R32G32_FLOAT
 * - R32G32B32A32_FLOAT
 * - R8G8B8A8_UINT
 * - R16G16B16A16_UINT
 * - R8G8B8A8_INT
 * - R16G16B16A16_INT
 *
 * For DEPTH_STENCIL_TARGET usage, the following formats are universally
 * supported:
 *
 * - D16_UNORM
 * - Either (but not necessarily both!) D24_UNORM or D32_FLOAT
 * - Either (but not necessarily both!) D24_UNORM_S8_UINT or D32_FLOAT_S8_UINT
 *
 * Unless D16_UNORM is sufficient for your purposes, always check which of
 * D24/D32 is supported before creating a depth-stencil texture!
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUTexture
 * \sa SDL_GPUTextureSupportsFormat
 */
public enum SDL_GPUTextureFormat
{
    SDL_GPU_TEXTUREFORMAT_INVALID = 0,
    SDL_GPU_TEXTUREFORMAT_A8_UNORM = 1,
    SDL_GPU_TEXTUREFORMAT_R8_UNORM = 2,
    SDL_GPU_TEXTUREFORMAT_R8G8_UNORM = 3,
    SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM = 4,
    SDL_GPU_TEXTUREFORMAT_R16_UNORM = 5,
    SDL_GPU_TEXTUREFORMAT_R16G16_UNORM = 6,
    SDL_GPU_TEXTUREFORMAT_R16G16B16A16_UNORM = 7,
    SDL_GPU_TEXTUREFORMAT_R10G10B10A2_UNORM = 8,
    SDL_GPU_TEXTUREFORMAT_B5G6R5_UNORM = 9,
    SDL_GPU_TEXTUREFORMAT_B5G5R5A1_UNORM = 10,
    SDL_GPU_TEXTUREFORMAT_B4G4R4A4_UNORM = 11,
    SDL_GPU_TEXTUREFORMAT_B8G8R8A8_UNORM = 12,
    SDL_GPU_TEXTUREFORMAT_BC1_RGBA_UNORM = 13,
    SDL_GPU_TEXTUREFORMAT_BC2_RGBA_UNORM = 14,
    SDL_GPU_TEXTUREFORMAT_BC3_RGBA_UNORM = 15,
    SDL_GPU_TEXTUREFORMAT_BC4_R_UNORM = 16,
    SDL_GPU_TEXTUREFORMAT_BC5_RG_UNORM = 17,
    SDL_GPU_TEXTUREFORMAT_BC7_RGBA_UNORM = 18,
    SDL_GPU_TEXTUREFORMAT_BC6H_RGB_FLOAT = 19,
    SDL_GPU_TEXTUREFORMAT_BC6H_RGB_UFLOAT = 20,
    SDL_GPU_TEXTUREFORMAT_R8_SNORM = 21,
    SDL_GPU_TEXTUREFORMAT_R8G8_SNORM = 22,
    SDL_GPU_TEXTUREFORMAT_R8G8B8A8_SNORM = 23,
    SDL_GPU_TEXTUREFORMAT_R16_SNORM = 24,
    SDL_GPU_TEXTUREFORMAT_R16G16_SNORM = 25,
    SDL_GPU_TEXTUREFORMAT_R16G16B16A16_SNORM = 26,
    SDL_GPU_TEXTUREFORMAT_R16_FLOAT = 27,
    SDL_GPU_TEXTUREFORMAT_R16G16_FLOAT = 28,
    SDL_GPU_TEXTUREFORMAT_R16G16B16A16_FLOAT = 29,
    SDL_GPU_TEXTUREFORMAT_R32_FLOAT = 30,
    SDL_GPU_TEXTUREFORMAT_R32G32_FLOAT = 31,
    SDL_GPU_TEXTUREFORMAT_R32G32B32A32_FLOAT = 32,
    SDL_GPU_TEXTUREFORMAT_R11G11B10_UFLOAT = 33,
    SDL_GPU_TEXTUREFORMAT_R8_UINT = 34,
    SDL_GPU_TEXTUREFORMAT_R8G8_UINT = 35,
    SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UINT = 36,
    SDL_GPU_TEXTUREFORMAT_R16_UINT = 37,
    SDL_GPU_TEXTUREFORMAT_R16G16_UINT = 38,
    SDL_GPU_TEXTUREFORMAT_R16G16B16A16_UINT = 39,
    SDL_GPU_TEXTUREFORMAT_R32_UINT = 40,
    SDL_GPU_TEXTUREFORMAT_R32G32_UINT = 41,
    SDL_GPU_TEXTUREFORMAT_R32G32B32A32_UINT = 42,
    SDL_GPU_TEXTUREFORMAT_R8_INT = 43,
    SDL_GPU_TEXTUREFORMAT_R8G8_INT = 44,
    SDL_GPU_TEXTUREFORMAT_R8G8B8A8_INT = 45,
    SDL_GPU_TEXTUREFORMAT_R16_INT = 46,
    SDL_GPU_TEXTUREFORMAT_R16G16_INT = 47,
    SDL_GPU_TEXTUREFORMAT_R16G16B16A16_INT = 48,
    SDL_GPU_TEXTUREFORMAT_R32_INT = 49,
    SDL_GPU_TEXTUREFORMAT_R32G32_INT = 50,
    SDL_GPU_TEXTUREFORMAT_R32G32B32A32_INT = 51,
    SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM_SRGB = 52,
    SDL_GPU_TEXTUREFORMAT_B8G8R8A8_UNORM_SRGB = 53,
    SDL_GPU_TEXTUREFORMAT_BC1_RGBA_UNORM_SRGB = 54,
    SDL_GPU_TEXTUREFORMAT_BC2_RGBA_UNORM_SRGB = 55,
    SDL_GPU_TEXTUREFORMAT_BC3_RGBA_UNORM_SRGB = 56,
    SDL_GPU_TEXTUREFORMAT_BC7_RGBA_UNORM_SRGB = 57,
    SDL_GPU_TEXTUREFORMAT_D16_UNORM = 58,
    SDL_GPU_TEXTUREFORMAT_D24_UNORM = 59,
    SDL_GPU_TEXTUREFORMAT_D32_FLOAT = 60,
    SDL_GPU_TEXTUREFORMAT_D24_UNORM_S8_UINT = 61,
    SDL_GPU_TEXTUREFORMAT_D32_FLOAT_S8_UINT = 62,
    SDL_GPU_TEXTUREFORMAT_ASTC_4x4_UNORM = 63,
    SDL_GPU_TEXTUREFORMAT_ASTC_5x4_UNORM = 64,
    SDL_GPU_TEXTUREFORMAT_ASTC_5x5_UNORM = 65,
    SDL_GPU_TEXTUREFORMAT_ASTC_6x5_UNORM = 66,
    SDL_GPU_TEXTUREFORMAT_ASTC_6x6_UNORM = 67,
    SDL_GPU_TEXTUREFORMAT_ASTC_8x5_UNORM = 68,
    SDL_GPU_TEXTUREFORMAT_ASTC_8x6_UNORM = 69,
    SDL_GPU_TEXTUREFORMAT_ASTC_8x8_UNORM = 70,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x5_UNORM = 71,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x6_UNORM = 72,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x8_UNORM = 73,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x10_UNORM = 74,
    SDL_GPU_TEXTUREFORMAT_ASTC_12x10_UNORM = 75,
    SDL_GPU_TEXTUREFORMAT_ASTC_12x12_UNORM = 76,
    SDL_GPU_TEXTUREFORMAT_ASTC_4x4_UNORM_SRGB = 77,
    SDL_GPU_TEXTUREFORMAT_ASTC_5x4_UNORM_SRGB = 78,
    SDL_GPU_TEXTUREFORMAT_ASTC_5x5_UNORM_SRGB = 79,
    SDL_GPU_TEXTUREFORMAT_ASTC_6x5_UNORM_SRGB = 80,
    SDL_GPU_TEXTUREFORMAT_ASTC_6x6_UNORM_SRGB = 81,
    SDL_GPU_TEXTUREFORMAT_ASTC_8x5_UNORM_SRGB = 82,
    SDL_GPU_TEXTUREFORMAT_ASTC_8x6_UNORM_SRGB = 83,
    SDL_GPU_TEXTUREFORMAT_ASTC_8x8_UNORM_SRGB = 84,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x5_UNORM_SRGB = 85,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x6_UNORM_SRGB = 86,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x8_UNORM_SRGB = 87,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x10_UNORM_SRGB = 88,
    SDL_GPU_TEXTUREFORMAT_ASTC_12x10_UNORM_SRGB = 89,
    SDL_GPU_TEXTUREFORMAT_ASTC_12x12_UNORM_SRGB = 90,
    SDL_GPU_TEXTUREFORMAT_ASTC_4x4_FLOAT = 91,
    SDL_GPU_TEXTUREFORMAT_ASTC_5x4_FLOAT = 92,
    SDL_GPU_TEXTUREFORMAT_ASTC_5x5_FLOAT = 93,
    SDL_GPU_TEXTUREFORMAT_ASTC_6x5_FLOAT = 94,
    SDL_GPU_TEXTUREFORMAT_ASTC_6x6_FLOAT = 95,
    SDL_GPU_TEXTUREFORMAT_ASTC_8x5_FLOAT = 96,
    SDL_GPU_TEXTUREFORMAT_ASTC_8x6_FLOAT = 97,
    SDL_GPU_TEXTUREFORMAT_ASTC_8x8_FLOAT = 98,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x5_FLOAT = 99,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x6_FLOAT = 100,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x8_FLOAT = 101,
    SDL_GPU_TEXTUREFORMAT_ASTC_10x10_FLOAT = 102,
    SDL_GPU_TEXTUREFORMAT_ASTC_12x10_FLOAT = 103,
    SDL_GPU_TEXTUREFORMAT_ASTC_12x12_FLOAT = 104,
}
/*
 * Specifies the type of a texture.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUTexture
 */
public enum SDL_GPUTextureType
{
    SDL_GPU_TEXTURETYPE_2D = 0,
    SDL_GPU_TEXTURETYPE_2D_ARRAY = 1,
    SDL_GPU_TEXTURETYPE_3D = 2,
    SDL_GPU_TEXTURETYPE_CUBE = 3,
    SDL_GPU_TEXTURETYPE_CUBE_ARRAY = 4,
}
/*
 * Specifies the sample count of a texture.
 *
 * Used in multisampling. Note that this value only applies when the texture
 * is used as a render target.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUTexture
 * \sa SDL_GPUTextureSupportsSampleCount
 */
public enum SDL_GPUSampleCount
{
    SDL_GPU_SAMPLECOUNT_1 = 0,
    SDL_GPU_SAMPLECOUNT_2 = 1,
    SDL_GPU_SAMPLECOUNT_4 = 2,
    SDL_GPU_SAMPLECOUNT_8 = 3,
}
/*
 * Specifies the face of a cube map.
 *
 * Can be passed in as the layer field in texture-related structs.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_GPUCubeMapFace
{
    SDL_GPU_CUBEMAPFACE_POSITIVEX = 0,
    SDL_GPU_CUBEMAPFACE_NEGATIVEX = 1,
    SDL_GPU_CUBEMAPFACE_POSITIVEY = 2,
    SDL_GPU_CUBEMAPFACE_NEGATIVEY = 3,
    SDL_GPU_CUBEMAPFACE_POSITIVEZ = 4,
    SDL_GPU_CUBEMAPFACE_NEGATIVEZ = 5,
}
/*
 * Specifies how a transfer buffer is intended to be used by the client.
 *
 * Note that mapping and copying FROM an upload transfer buffer or TO a
 * download transfer buffer is undefined behavior.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUTransferBuffer
 */
public enum SDL_GPUTransferBufferUsage
{
    SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD = 0,
    SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD = 1,
}
/*
 * Specifies which stage a shader program corresponds to.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUShader
 */
public enum SDL_GPUShaderStage
{
    SDL_GPU_SHADERSTAGE_VERTEX = 0,
    SDL_GPU_SHADERSTAGE_FRAGMENT = 1,
}
/*
 * Specifies the format of a vertex attribute.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUVertexElementFormat
{
    SDL_GPU_VERTEXELEMENTFORMAT_INVALID = 0,
    SDL_GPU_VERTEXELEMENTFORMAT_INT = 1,
    SDL_GPU_VERTEXELEMENTFORMAT_INT2 = 2,
    SDL_GPU_VERTEXELEMENTFORMAT_INT3 = 3,
    SDL_GPU_VERTEXELEMENTFORMAT_INT4 = 4,
    SDL_GPU_VERTEXELEMENTFORMAT_UINT = 5,
    SDL_GPU_VERTEXELEMENTFORMAT_UINT2 = 6,
    SDL_GPU_VERTEXELEMENTFORMAT_UINT3 = 7,
    SDL_GPU_VERTEXELEMENTFORMAT_UINT4 = 8,
    SDL_GPU_VERTEXELEMENTFORMAT_FLOAT = 9,
    SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2 = 10,
    SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3 = 11,
    SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4 = 12,
    SDL_GPU_VERTEXELEMENTFORMAT_BYTE2 = 13,
    SDL_GPU_VERTEXELEMENTFORMAT_BYTE4 = 14,
    SDL_GPU_VERTEXELEMENTFORMAT_UBYTE2 = 15,
    SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4 = 16,
    SDL_GPU_VERTEXELEMENTFORMAT_BYTE2_NORM = 17,
    SDL_GPU_VERTEXELEMENTFORMAT_BYTE4_NORM = 18,
    SDL_GPU_VERTEXELEMENTFORMAT_UBYTE2_NORM = 19,
    SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM = 20,
    SDL_GPU_VERTEXELEMENTFORMAT_SHORT2 = 21,
    SDL_GPU_VERTEXELEMENTFORMAT_SHORT4 = 22,
    SDL_GPU_VERTEXELEMENTFORMAT_USHORT2 = 23,
    SDL_GPU_VERTEXELEMENTFORMAT_USHORT4 = 24,
    SDL_GPU_VERTEXELEMENTFORMAT_SHORT2_NORM = 25,
    SDL_GPU_VERTEXELEMENTFORMAT_SHORT4_NORM = 26,
    SDL_GPU_VERTEXELEMENTFORMAT_USHORT2_NORM = 27,
    SDL_GPU_VERTEXELEMENTFORMAT_USHORT4_NORM = 28,
    SDL_GPU_VERTEXELEMENTFORMAT_HALF2 = 29,
    SDL_GPU_VERTEXELEMENTFORMAT_HALF4 = 30,
}
/*
 * Specifies the rate at which vertex attributes are pulled from buffers.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUVertexInputRate
{
    SDL_GPU_VERTEXINPUTRATE_VERTEX = 0,
    SDL_GPU_VERTEXINPUTRATE_INSTANCE = 1,
}
/*
 * Specifies the fill mode of the graphics pipeline.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUFillMode
{
    SDL_GPU_FILLMODE_FILL = 0,
    SDL_GPU_FILLMODE_LINE = 1,
}
/*
 * Specifies the facing direction in which triangle faces will be culled.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUCullMode
{
    SDL_GPU_CULLMODE_NONE = 0,
    SDL_GPU_CULLMODE_FRONT = 1,
    SDL_GPU_CULLMODE_BACK = 2,
}
/*
 * Specifies the vertex winding that will cause a triangle to be determined to
 * be front-facing.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUFrontFace
{
    SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE = 0,
    SDL_GPU_FRONTFACE_CLOCKWISE = 1,
}
/*
 * Specifies a comparison operator for depth, stencil and sampler operations.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUCompareOp
{
    SDL_GPU_COMPAREOP_INVALID = 0,
    SDL_GPU_COMPAREOP_NEVER = 1,
    SDL_GPU_COMPAREOP_LESS = 2,
    SDL_GPU_COMPAREOP_EQUAL = 3,
    SDL_GPU_COMPAREOP_LESS_OR_EQUAL = 4,
    SDL_GPU_COMPAREOP_GREATER = 5,
    SDL_GPU_COMPAREOP_NOT_EQUAL = 6,
    SDL_GPU_COMPAREOP_GREATER_OR_EQUAL = 7,
    SDL_GPU_COMPAREOP_ALWAYS = 8,
}
/*
 * Specifies what happens to a stored stencil value if stencil tests fail or
 * pass.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUStencilOp
{
    SDL_GPU_STENCILOP_INVALID = 0,
    SDL_GPU_STENCILOP_KEEP = 1,
    SDL_GPU_STENCILOP_ZERO = 2,
    SDL_GPU_STENCILOP_REPLACE = 3,
    SDL_GPU_STENCILOP_INCREMENT_AND_CLAMP = 4,
    SDL_GPU_STENCILOP_DECREMENT_AND_CLAMP = 5,
    SDL_GPU_STENCILOP_INVERT = 6,
    SDL_GPU_STENCILOP_INCREMENT_AND_WRAP = 7,
    SDL_GPU_STENCILOP_DECREMENT_AND_WRAP = 8,
}
/*
 * Specifies the operator to be used when pixels in a render target are
 * blended with existing pixels in the texture.
 *
 * The source color is the value written by the fragment shader. The
 * destination color is the value currently existing in the texture.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUBlendOp
{
    SDL_GPU_BLENDOP_INVALID = 0,
    SDL_GPU_BLENDOP_ADD = 1,
    SDL_GPU_BLENDOP_SUBTRACT = 2,
    SDL_GPU_BLENDOP_REVERSE_SUBTRACT = 3,
    SDL_GPU_BLENDOP_MIN = 4,
    SDL_GPU_BLENDOP_MAX = 5,
}
/*
 * Specifies a blending factor to be used when pixels in a render target are
 * blended with existing pixels in the texture.
 *
 * The source color is the value written by the fragment shader. The
 * destination color is the value currently existing in the texture.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 */
public enum SDL_GPUBlendFactor
{
    SDL_GPU_BLENDFACTOR_INVALID = 0,
    SDL_GPU_BLENDFACTOR_ZERO = 1,
    SDL_GPU_BLENDFACTOR_ONE = 2,
    SDL_GPU_BLENDFACTOR_SRC_COLOR = 3,
    SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_COLOR = 4,
    SDL_GPU_BLENDFACTOR_DST_COLOR = 5,
    SDL_GPU_BLENDFACTOR_ONE_MINUS_DST_COLOR = 6,
    SDL_GPU_BLENDFACTOR_SRC_ALPHA = 7,
    SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA = 8,
    SDL_GPU_BLENDFACTOR_DST_ALPHA = 9,
    SDL_GPU_BLENDFACTOR_ONE_MINUS_DST_ALPHA = 10,
    SDL_GPU_BLENDFACTOR_CONSTANT_COLOR = 11,
    SDL_GPU_BLENDFACTOR_ONE_MINUS_CONSTANT_COLOR = 12,
    SDL_GPU_BLENDFACTOR_SRC_ALPHA_SATURATE = 13,
}
/*
 * Specifies a filter operation used by a sampler.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUSampler
 */
public enum SDL_GPUFilter
{
    SDL_GPU_FILTER_NEAREST = 0,
    SDL_GPU_FILTER_LINEAR = 1,
}
/*
 * Specifies a mipmap mode used by a sampler.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUSampler
 */
public enum SDL_GPUSamplerMipmapMode
{
    SDL_GPU_SAMPLERMIPMAPMODE_NEAREST = 0,
    SDL_GPU_SAMPLERMIPMAPMODE_LINEAR = 1,
}
/*
 * Specifies behavior of texture sampling when the coordinates exceed the 0-1
 * range.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUSampler
 */
public enum SDL_GPUSamplerAddressMode
{
    SDL_GPU_SAMPLERADDRESSMODE_REPEAT = 0,
    SDL_GPU_SAMPLERADDRESSMODE_MIRRORED_REPEAT = 1,
    SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE = 2,
}
/*
 * Specifies the timing that will be used to present swapchain textures to the
 * OS.
 *
 * VSYNC mode will always be supported. IMMEDIATE and MAILBOX modes may not be
 * supported on certain systems.
 *
 * It is recommended to query SDL_WindowSupportsGPUPresentMode after claiming
 * the window if you wish to change the present mode to IMMEDIATE or MAILBOX.
 *
 * - VSYNC: Waits for vblank before presenting. No tearing is possible. If
 *   there is a pending image to present, the new image is enqueued for
 *   presentation. Disallows tearing at the cost of visual latency.
 * - IMMEDIATE: Immediately presents. Lowest latency option, but tearing may
 *   occur.
 * - MAILBOX: Waits for vblank before presenting. No tearing is possible. If
 *   there is a pending image to present, the pending image is replaced by the
 *   new image. Similar to VSYNC, but with reduced visual latency.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_SetGPUSwapchainParameters
 * \sa SDL_WindowSupportsGPUPresentMode
 * \sa SDL_WaitAndAcquireGPUSwapchainTexture
 */
public enum SDL_GPUPresentMode
{
    SDL_GPU_PRESENTMODE_VSYNC = 0,
    SDL_GPU_PRESENTMODE_IMMEDIATE = 1,
    SDL_GPU_PRESENTMODE_MAILBOX = 2,
}
/*
 * Specifies the texture format and colorspace of the swapchain textures.
 *
 * SDR will always be supported. Other compositions may not be supported on
 * certain systems.
 *
 * It is recommended to query SDL_WindowSupportsGPUSwapchainComposition after
 * claiming the window if you wish to change the swapchain composition from
 * SDR.
 *
 * - SDR: B8G8R8A8 or R8G8B8A8 swapchain. Pixel values are in sRGB encoding.
 * - SDR_LINEAR: B8G8R8A8_SRGB or R8G8B8A8_SRGB swapchain. Pixel values are
 *   stored in memory in sRGB encoding but accessed in shaders in "linear
 *   sRGB" encoding which is sRGB but with a linear transfer function.
 * - HDR_EXTENDED_LINEAR: R16G16B16A16_FLOAT swapchain. Pixel values are in
 *   extended linear sRGB encoding and permits values outside of the [0, 1]
 *   range.
 * - HDR10_ST2084: A2R10G10B10 or A2B10G10R10 swapchain. Pixel values are in
 *   BT.2020 ST2084 (PQ) encoding.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_SetGPUSwapchainParameters
 * \sa SDL_WindowSupportsGPUSwapchainComposition
 * \sa SDL_WaitAndAcquireGPUSwapchainTexture
 */
public enum SDL_GPUSwapchainComposition
{
    SDL_GPU_SWAPCHAINCOMPOSITION_SDR = 0,
    SDL_GPU_SWAPCHAINCOMPOSITION_SDR_LINEAR = 1,
    SDL_GPU_SWAPCHAINCOMPOSITION_HDR_EXTENDED_LINEAR = 2,
    SDL_GPU_SWAPCHAINCOMPOSITION_HDR10_ST2084 = 3,
}
/*
 * A structure specifying a viewport.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_SetGPUViewport
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUViewport
{
    public float x;
    public float y;
    public float w;
    public float h;
    public float min_depth;
    public float max_depth;
}
/*
 * A structure specifying parameters related to transferring data to or from a
 * texture.
 *
 * If either of `pixels_per_row` or `rows_per_layer` is zero, then width and
 * height of passed SDL_GPUTextureRegion to SDL_UploadToGPUTexture or
 * SDL_DownloadFromGPUTexture are used as default values respectively and data
 * is considered to be tightly packed.
 *
 * **WARNING**: Direct3D 12 requires texture data row pitch to be 256 byte
 * aligned, and offsets to be aligned to 512 bytes. If they are not, SDL will
 * make a temporary copy of the data that is properly aligned, but this adds
 * overhead to the transfer process. Apps can avoid this by aligning their
 * data appropriately, or using a different GPU backend than Direct3D 12.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_UploadToGPUTexture
 * \sa SDL_DownloadFromGPUTexture
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUTextureTransferInfo
{
    public SDL_GPUTransferBuffer transfer_buffer;
    public uint offset;
    public uint pixels_per_row;
    public uint rows_per_layer;
}
/*
 * A structure specifying a location in a transfer buffer.
 *
 * Used when transferring buffer data to or from a transfer buffer.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_UploadToGPUBuffer
 * \sa SDL_DownloadFromGPUBuffer
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUTransferBufferLocation
{
    public SDL_GPUTransferBuffer transfer_buffer;
    public uint offset;
}
/*
 * A structure specifying a location in a texture.
 *
 * Used when copying data from one texture to another.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CopyGPUTextureToTexture
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUTextureLocation
{
    public SDL_GPUTexture texture;
    public uint mip_level;
    public uint layer;
    public uint x;
    public uint y;
    public uint z;
}
/*
 * A structure specifying a region of a texture.
 *
 * Used when transferring data to or from a texture.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_UploadToGPUTexture
 * \sa SDL_DownloadFromGPUTexture
 * \sa SDL_CreateGPUTexture
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUTextureRegion
{
    public SDL_GPUTexture texture;
    public uint mip_level;
    public uint layer;
    public uint x;
    public uint y;
    public uint z;
    public uint w;
    public uint h;
    public uint d;
}
/*
 * A structure specifying a region of a texture used in the blit operation.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BlitGPUTexture
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUBlitRegion
{
    public SDL_GPUTexture texture;
    public uint mip_level;
    public uint layer_or_depth_plane;
    public uint x;
    public uint y;
    public uint w;
    public uint h;
}
/*
 * A structure specifying a location in a buffer.
 *
 * Used when copying data between buffers.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CopyGPUBufferToBuffer
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUBufferLocation
{
    public SDL_GPUBuffer buffer;
    public uint offset;
}
/*
 * A structure specifying a region of a buffer.
 *
 * Used when transferring data to or from buffers.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_UploadToGPUBuffer
 * \sa SDL_DownloadFromGPUBuffer
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUBufferRegion
{
    public SDL_GPUBuffer buffer;
    public uint offset;
    public uint size;
}
/*
 * A structure specifying the parameters of an indirect draw command.
 *
 * Note that the `first_vertex` and `first_instance` parameters are NOT
 * compatible with built-in vertex/instance ID variables in shaders (for
 * example, SV_VertexID); GPU APIs and shader languages do not define these
 * built-in variables consistently, so if your shader depends on them, the
 * only way to keep behavior consistent and portable is to always pass 0 for
 * the correlating parameter in the draw calls.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_DrawGPUPrimitivesIndirect
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUIndirectDrawCommand
{
    public uint num_vertices;
    public uint num_instances;
    public uint first_vertex;
    public uint first_instance;
}
/*
 * A structure specifying the parameters of an indexed indirect draw command.
 *
 * Note that the `first_vertex` and `first_instance` parameters are NOT
 * compatible with built-in vertex/instance ID variables in shaders (for
 * example, SV_VertexID); GPU APIs and shader languages do not define these
 * built-in variables consistently, so if your shader depends on them, the
 * only way to keep behavior consistent and portable is to always pass 0 for
 * the correlating parameter in the draw calls.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_DrawGPUIndexedPrimitivesIndirect
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUIndexedIndirectDrawCommand
{
    public uint num_indices;
    public uint num_instances;
    public uint first_index;
    public int vertex_offset;
    public uint first_instance;
}
/*
 * A structure specifying the parameters of an indexed dispatch command.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_DispatchGPUComputeIndirect
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUIndirectDispatchCommand
{
    public uint groupcount_x;
    public uint groupcount_y;
    public uint groupcount_z;
}
/*
 * A structure specifying the parameters of a sampler.
 *
 * Note that mip_lod_bias is a no-op for the Metal driver. For Metal, LOD bias
 * must be applied via shader instead.
 *
 * \since This function is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUSampler
 * \sa SDL_GPUFilter
 * \sa SDL_GPUSamplerMipmapMode
 * \sa SDL_GPUSamplerAddressMode
 * \sa SDL_GPUCompareOp
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUSamplerCreateInfo
{
    public SDL_GPUFilter min_filter;
    public SDL_GPUFilter mag_filter;
    public SDL_GPUSamplerMipmapMode mipmap_mode;
    public SDL_GPUSamplerAddressMode address_mode_u;
    public SDL_GPUSamplerAddressMode address_mode_v;
    public SDL_GPUSamplerAddressMode address_mode_w;
    public float mip_lod_bias;
    public float max_anisotropy;
    public SDL_GPUCompareOp compare_op;
    public float min_lod;
    public float max_lod;
    public bool enable_anisotropy;
    public bool enable_compare;
    public byte padding1;
    public byte padding2;
    public SDL_PropertiesID props;
}
/*
 * A structure specifying the parameters of vertex buffers used in a graphics
 * pipeline.
 *
 * When you call SDL_BindGPUVertexBuffers, you specify the binding slots of
 * the vertex buffers. For example if you called SDL_BindGPUVertexBuffers with
 * a first_slot of 2 and num_bindings of 3, the binding slots 2, 3, 4 would be
 * used by the vertex buffers you pass in.
 *
 * Vertex attributes are linked to buffers via the buffer_slot field of
 * SDL_GPUVertexAttribute. For example, if an attribute has a buffer_slot of
 * 0, then that attribute belongs to the vertex buffer bound at slot 0.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GPUVertexAttribute
 * \sa SDL_GPUVertexInputRate
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUVertexBufferDescription
{
    public uint slot;
    public uint pitch;
    public SDL_GPUVertexInputRate input_rate;
    public uint instance_step_rate;
}
/*
 * A structure specifying a vertex attribute.
 *
 * All vertex attribute locations provided to an SDL_GPUVertexInputState must
 * be unique.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GPUVertexBufferDescription
 * \sa SDL_GPUVertexInputState
 * \sa SDL_GPUVertexElementFormat
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUVertexAttribute
{
    public uint location;
    public uint buffer_slot;
    public SDL_GPUVertexElementFormat format;
    public uint offset;
}
/*
 * A structure specifying the parameters of a graphics pipeline vertex input
 * state.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GPUGraphicsPipelineCreateInfo
 * \sa SDL_GPUVertexBufferDescription
 * \sa SDL_GPUVertexAttribute
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUVertexInputState
{
    public SDL_GPUVertexBufferDescription* vertex_buffer_descriptions;
    public uint num_vertex_buffers;
    public SDL_GPUVertexAttribute* vertex_attributes;
    public uint num_vertex_attributes;
}
/*
 * A structure specifying the stencil operation state of a graphics pipeline.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GPUDepthStencilState
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUStencilOpState
{
    public SDL_GPUStencilOp fail_op;
    public SDL_GPUStencilOp pass_op;
    public SDL_GPUStencilOp depth_fail_op;
    public SDL_GPUCompareOp compare_op;
}
/*
 * A structure specifying the blend state of a color target.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GPUColorTargetDescription
 * \sa SDL_GPUBlendFactor
 * \sa SDL_GPUBlendOp
 * \sa SDL_GPUColorComponentFlags
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUColorTargetBlendState
{
    public SDL_GPUBlendFactor src_color_blendfactor;
    public SDL_GPUBlendFactor dst_color_blendfactor;
    public SDL_GPUBlendOp color_blend_op;
    public SDL_GPUBlendFactor src_alpha_blendfactor;
    public SDL_GPUBlendFactor dst_alpha_blendfactor;
    public SDL_GPUBlendOp alpha_blend_op;
    public SDL_GPUColorComponentFlags color_write_mask;
    public bool enable_blend;
    public bool enable_color_write_mask;
    public byte padding1;
    public byte padding2;
}
/*
 * A structure specifying code and metadata for creating a shader object.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUShader
 * \sa SDL_GPUShaderFormat
 * \sa SDL_GPUShaderStage
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUShaderCreateInfo
{
    public nuint code_size;
    public byte* code;
    public byte* entrypoint;
    public SDL_GPUShaderFormat format;
    public SDL_GPUShaderStage stage;
    public uint num_samplers;
    public uint num_storage_textures;
    public uint num_storage_buffers;
    public uint num_uniform_buffers;
    public SDL_PropertiesID props;
}
/*
 * A structure specifying the parameters of a texture.
 *
 * Usage flags can be bitwise OR'd together for combinations of usages. Note
 * that certain usage combinations are invalid, for example SAMPLER and
 * GRAPHICS_STORAGE.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUTexture
 * \sa SDL_GPUTextureType
 * \sa SDL_GPUTextureFormat
 * \sa SDL_GPUTextureUsageFlags
 * \sa SDL_GPUSampleCount
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUTextureCreateInfo
{
    public SDL_GPUTextureType type;
    public SDL_GPUTextureFormat format;
    public SDL_GPUTextureUsageFlags usage;
    public uint width;
    public uint height;
    public uint layer_count_or_depth;
    public uint num_levels;
    public SDL_GPUSampleCount sample_count;
    public SDL_PropertiesID props;
}
/*
 * A structure specifying the parameters of a buffer.
 *
 * Usage flags can be bitwise OR'd together for combinations of usages. Note
 * that certain combinations are invalid, for example VERTEX and INDEX.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUBuffer
 * \sa SDL_GPUBufferUsageFlags
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUBufferCreateInfo
{
    public SDL_GPUBufferUsageFlags usage;
    public uint size;
    public SDL_PropertiesID props;
}
/*
 * A structure specifying the parameters of a transfer buffer.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUTransferBuffer
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUTransferBufferCreateInfo
{
    public SDL_GPUTransferBufferUsage usage;
    public uint size;
    public SDL_PropertiesID props;
}
/*
 * A structure specifying the parameters of the graphics pipeline rasterizer
 * state.
 *
 * Note that SDL_GPU_FILLMODE_LINE is not supported on many Android devices.
 * For those devices, the fill mode will automatically fall back to FILL.
 *
 * Also note that the D3D12 driver will enable depth clamping even if
 * enable_depth_clip is true. If you need this clamp+clip behavior, consider
 * enabling depth clip and then manually clamping depth in your fragment
 * shaders on Metal and Vulkan.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GPUGraphicsPipelineCreateInfo
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPURasterizerState
{
    public SDL_GPUFillMode fill_mode;
    public SDL_GPUCullMode cull_mode;
    public SDL_GPUFrontFace front_face;
    public float depth_bias_constant_factor;
    public float depth_bias_clamp;
    public float depth_bias_slope_factor;
    public bool enable_depth_bias;
    public bool enable_depth_clip;
    public byte padding1;
    public byte padding2;
}
/*
 * A structure specifying the parameters of the graphics pipeline multisample
 * state.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GPUGraphicsPipelineCreateInfo
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUMultisampleState
{
    public SDL_GPUSampleCount sample_count;
    public uint sample_mask;
    public bool enable_mask;
    public bool enable_alpha_to_coverage;
    public byte padding2;
    public byte padding3;
}
/*
 * A structure specifying the parameters of the graphics pipeline depth
 * stencil state.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GPUGraphicsPipelineCreateInfo
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUDepthStencilState
{
    public SDL_GPUCompareOp compare_op;
    public SDL_GPUStencilOpState back_stencil_state;
    public SDL_GPUStencilOpState front_stencil_state;
    public byte compare_mask;
    public byte write_mask;
    public bool enable_depth_test;
    public bool enable_depth_write;
    public bool enable_stencil_test;
    public byte padding1;
    public byte padding2;
    public byte padding3;
}
/*
 * A structure specifying the parameters of color targets used in a graphics
 * pipeline.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GPUGraphicsPipelineTargetInfo
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUColorTargetDescription
{
    public SDL_GPUTextureFormat format;
    public SDL_GPUColorTargetBlendState blend_state;
}
/*
 * A structure specifying the descriptions of render targets used in a
 * graphics pipeline.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GPUGraphicsPipelineCreateInfo
 * \sa SDL_GPUColorTargetDescription
 * \sa SDL_GPUTextureFormat
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUGraphicsPipelineTargetInfo
{
    public SDL_GPUColorTargetDescription* color_target_descriptions;
    public uint num_color_targets;
    public SDL_GPUTextureFormat depth_stencil_format;
    public bool has_depth_stencil_target;
    public byte padding1;
    public byte padding2;
    public byte padding3;
}
/*
 * A structure specifying the parameters of a graphics pipeline state.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUGraphicsPipeline
 * \sa SDL_GPUShader
 * \sa SDL_GPUVertexInputState
 * \sa SDL_GPUPrimitiveType
 * \sa SDL_GPURasterizerState
 * \sa SDL_GPUMultisampleState
 * \sa SDL_GPUDepthStencilState
 * \sa SDL_GPUGraphicsPipelineTargetInfo
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUGraphicsPipelineCreateInfo
{
    public SDL_GPUShader vertex_shader;
    public SDL_GPUShader fragment_shader;
    public SDL_GPUVertexInputState vertex_input_state;
    public SDL_GPUPrimitiveType primitive_type;
    public SDL_GPURasterizerState rasterizer_state;
    public SDL_GPUMultisampleState multisample_state;
    public SDL_GPUDepthStencilState depth_stencil_state;
    public SDL_GPUGraphicsPipelineTargetInfo target_info;
    public SDL_PropertiesID props;
}
/*
 * A structure specifying the parameters of a compute pipeline state.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CreateGPUComputePipeline
 * \sa SDL_GPUShaderFormat
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUComputePipelineCreateInfo
{
    public nuint code_size;
    public byte* code;
    public byte* entrypoint;
    public SDL_GPUShaderFormat format;
    public uint num_samplers;
    public uint num_readonly_storage_textures;
    public uint num_readonly_storage_buffers;
    public uint num_readwrite_storage_textures;
    public uint num_readwrite_storage_buffers;
    public uint num_uniform_buffers;
    public uint threadcount_x;
    public uint threadcount_y;
    public uint threadcount_z;
    public SDL_PropertiesID props;
}
/*
 * A structure specifying the parameters of a color target used by a render
 * pass.
 *
 * The load_op field determines what is done with the texture at the beginning
 * of the render pass.
 *
 * - LOAD: Loads the data currently in the texture. Not recommended for
 *   multisample textures as it requires significant memory bandwidth.
 * - CLEAR: Clears the texture to a single color.
 * - DONT_CARE: The driver will do whatever it wants with the texture memory.
 *   This is a good option if you know that every single pixel will be touched
 *   in the render pass.
 *
 * The store_op field determines what is done with the color results of the
 * render pass.
 *
 * - STORE: Stores the results of the render pass in the texture. Not
 *   recommended for multisample textures as it requires significant memory
 *   bandwidth.
 * - DONT_CARE: The driver will do whatever it wants with the texture memory.
 *   This is often a good option for depth/stencil textures.
 * - RESOLVE: Resolves a multisample texture into resolve_texture, which must
 *   have a sample count of 1. Then the driver may discard the multisample
 *   texture memory. This is the most performant method of resolving a
 *   multisample target.
 * - RESOLVE_AND_STORE: Resolves a multisample texture into the
 *   resolve_texture, which must have a sample count of 1. Then the driver
 *   stores the multisample texture's contents. Not recommended as it requires
 *   significant memory bandwidth.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BeginGPURenderPass
 * \sa SDL_FColor
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUColorTargetInfo
{
    public SDL_GPUTexture texture;
    public uint mip_level;
    public uint layer_or_depth_plane;
    public SDL_FColor clear_color;
    public SDL_GPULoadOp load_op;
    public SDL_GPUStoreOp store_op;
    public SDL_GPUTexture resolve_texture;
    public uint resolve_mip_level;
    public uint resolve_layer;
    public bool cycle;
    public bool cycle_resolve_texture;
    public byte padding1;
    public byte padding2;
}
/*
 * A structure specifying the parameters of a depth-stencil target used by a
 * render pass.
 *
 * The load_op field determines what is done with the depth contents of the
 * texture at the beginning of the render pass.
 *
 * - LOAD: Loads the depth values currently in the texture.
 * - CLEAR: Clears the texture to a single depth.
 * - DONT_CARE: The driver will do whatever it wants with the memory. This is
 *   a good option if you know that every single pixel will be touched in the
 *   render pass.
 *
 * The store_op field determines what is done with the depth results of the
 * render pass.
 *
 * - STORE: Stores the depth results in the texture.
 * - DONT_CARE: The driver will do whatever it wants with the depth results.
 *   This is often a good option for depth/stencil textures that don't need to
 *   be reused again.
 *
 * The stencil_load_op field determines what is done with the stencil contents
 * of the texture at the beginning of the render pass.
 *
 * - LOAD: Loads the stencil values currently in the texture.
 * - CLEAR: Clears the stencil values to a single value.
 * - DONT_CARE: The driver will do whatever it wants with the memory. This is
 *   a good option if you know that every single pixel will be touched in the
 *   render pass.
 *
 * The stencil_store_op field determines what is done with the stencil results
 * of the render pass.
 *
 * - STORE: Stores the stencil results in the texture.
 * - DONT_CARE: The driver will do whatever it wants with the stencil results.
 *   This is often a good option for depth/stencil textures that don't need to
 *   be reused again.
 *
 * Note that depth/stencil targets do not support multisample resolves.
 *
 * Due to ABI limitations, depth textures with more than 255 layers are not
 * supported.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BeginGPURenderPass
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUDepthStencilTargetInfo
{
    public SDL_GPUTexture texture;
    public float clear_depth;
    public SDL_GPULoadOp load_op;
    public SDL_GPUStoreOp store_op;
    public SDL_GPULoadOp stencil_load_op;
    public SDL_GPUStoreOp stencil_store_op;
    public bool cycle;
    public byte clear_stencil;
    public byte mip_level;
    public byte layer;
}
/*
 * A structure containing parameters for a blit command.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BlitGPUTexture
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUBlitInfo
{
    public SDL_GPUBlitRegion source;
    public SDL_GPUBlitRegion destination;
    public SDL_GPULoadOp load_op;
    public SDL_FColor clear_color;
    public SDL_FlipMode flip_mode;
    public SDL_GPUFilter filter;
    public bool cycle;
    public byte padding1;
    public byte padding2;
    public byte padding3;
}
/*
 * A structure specifying parameters in a buffer binding call.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BindGPUVertexBuffers
 * \sa SDL_BindGPUIndexBuffer
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUBufferBinding
{
    public SDL_GPUBuffer buffer;
    public uint offset;
}
/*
 * A structure specifying parameters in a sampler binding call.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BindGPUVertexSamplers
 * \sa SDL_BindGPUFragmentSamplers
 * \sa SDL_GPUTexture
 * \sa SDL_GPUSampler
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUTextureSamplerBinding
{
    public SDL_GPUTexture texture;
    public SDL_GPUSampler sampler;
}
/*
 * A structure specifying parameters related to binding buffers in a compute
 * pass.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BeginGPUComputePass
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUStorageBufferReadWriteBinding
{
    public SDL_GPUBuffer buffer;
    public bool cycle;
    public byte padding1;
    public byte padding2;
    public byte padding3;
}
/*
 * A structure specifying parameters related to binding textures in a compute
 * pass.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_BeginGPUComputePass
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUStorageTextureReadWriteBinding
{
    public SDL_GPUTexture texture;
    public uint mip_level;
    public uint layer;
    public bool cycle;
    public byte padding1;
    public byte padding2;
    public byte padding3;
}
/*
 * A structure specifying additional options when using Vulkan.
 *
 * When no such structure is provided, SDL will use Vulkan API version 1.0 and
 * a minimal set of features. The requested API version influences how the
 * feature_list is processed by SDL. When requesting API version 1.0, the
 * feature_list is ignored. Only the vulkan_10_physical_device_features and
 * the extension lists are used. When requesting API version 1.1, the
 * feature_list is scanned for feature structures introduced in Vulkan 1.1.
 * When requesting Vulkan 1.2 or higher, the feature_list is additionally
 * scanned for compound feature structs such as
 * VkPhysicalDeviceVulkan11Features. The device and instance extension lists,
 * as well as vulkan_10_physical_device_features, are always processed.
 *
 * \since This struct is available since SDL 3.4.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GPUVulkanOptions
{
    public uint vulkan_api_version;
    public void* feature_list;
    public void* vulkan_10_physical_device_features;
    public uint device_extension_count;
    public byte** device_extension_names;
    public uint instance_extension_count;
    public byte** instance_extension_names;
}

public static unsafe partial class SDL
{
    public const string SDL_PROP_GPU_DEVICE_CREATE_DEBUGMODE_BOOLEAN = "SDL.gpu.device.create.debugmode";

    public const string SDL_PROP_GPU_DEVICE_CREATE_PREFERLOWPOWER_BOOLEAN = "SDL.gpu.device.create.preferlowpower";

    public const string SDL_PROP_GPU_DEVICE_CREATE_VERBOSE_BOOLEAN = "SDL.gpu.device.create.verbose";

    public const string SDL_PROP_GPU_DEVICE_CREATE_NAME_STRING = "SDL.gpu.device.create.name";

    public const string SDL_PROP_GPU_DEVICE_CREATE_FEATURE_CLIP_DISTANCE_BOOLEAN = "SDL.gpu.device.create.feature.clip_distance";

    public const string SDL_PROP_GPU_DEVICE_CREATE_FEATURE_DEPTH_CLAMPING_BOOLEAN = "SDL.gpu.device.create.feature.depth_clamping";

    public const string SDL_PROP_GPU_DEVICE_CREATE_FEATURE_INDIRECT_DRAW_FIRST_INSTANCE_BOOLEAN = "SDL.gpu.device.create.feature.indirect_draw_first_instance";

    public const string SDL_PROP_GPU_DEVICE_CREATE_FEATURE_ANISOTROPY_BOOLEAN = "SDL.gpu.device.create.feature.anisotropy";

    public const string SDL_PROP_GPU_DEVICE_CREATE_SHADERS_PRIVATE_BOOLEAN = "SDL.gpu.device.create.shaders.private";

    public const string SDL_PROP_GPU_DEVICE_CREATE_SHADERS_SPIRV_BOOLEAN = "SDL.gpu.device.create.shaders.spirv";

    public const string SDL_PROP_GPU_DEVICE_CREATE_SHADERS_DXBC_BOOLEAN = "SDL.gpu.device.create.shaders.dxbc";

    public const string SDL_PROP_GPU_DEVICE_CREATE_SHADERS_DXIL_BOOLEAN = "SDL.gpu.device.create.shaders.dxil";

    public const string SDL_PROP_GPU_DEVICE_CREATE_SHADERS_MSL_BOOLEAN = "SDL.gpu.device.create.shaders.msl";

    public const string SDL_PROP_GPU_DEVICE_CREATE_SHADERS_METALLIB_BOOLEAN = "SDL.gpu.device.create.shaders.metallib";

    public const string SDL_PROP_GPU_DEVICE_CREATE_D3D12_ALLOW_FEWER_RESOURCE_SLOTS_BOOLEAN = "SDL.gpu.device.create.d3d12.allowtier1resourcebinding";

    public const string SDL_PROP_GPU_DEVICE_CREATE_D3D12_SEMANTIC_NAME_STRING = "SDL.gpu.device.create.d3d12.semantic";

    public const string SDL_PROP_GPU_DEVICE_CREATE_VULKAN_REQUIRE_HARDWARE_ACCELERATION_BOOLEAN = "SDL.gpu.device.create.vulkan.requirehardwareacceleration";

    public const string SDL_PROP_GPU_DEVICE_CREATE_VULKAN_OPTIONS_POINTER = "SDL.gpu.device.create.vulkan.options";

    public const string SDL_PROP_GPU_DEVICE_NAME_STRING = "SDL.gpu.device.name";

    public const string SDL_PROP_GPU_DEVICE_DRIVER_NAME_STRING = "SDL.gpu.device.driver_name";

    public const string SDL_PROP_GPU_DEVICE_DRIVER_VERSION_STRING = "SDL.gpu.device.driver_version";

    public const string SDL_PROP_GPU_DEVICE_DRIVER_INFO_STRING = "SDL.gpu.device.driver_info";

    public const string SDL_PROP_GPU_COMPUTEPIPELINE_CREATE_NAME_STRING = "SDL.gpu.computepipeline.create.name";

    public const string SDL_PROP_GPU_GRAPHICSPIPELINE_CREATE_NAME_STRING = "SDL.gpu.graphicspipeline.create.name";

    public const string SDL_PROP_GPU_SAMPLER_CREATE_NAME_STRING = "SDL.gpu.sampler.create.name";

    public const string SDL_PROP_GPU_SHADER_CREATE_NAME_STRING = "SDL.gpu.shader.create.name";

    public const string SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_R_FLOAT = "SDL.gpu.texture.create.d3d12.clear.r";

    public const string SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_G_FLOAT = "SDL.gpu.texture.create.d3d12.clear.g";

    public const string SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_B_FLOAT = "SDL.gpu.texture.create.d3d12.clear.b";

    public const string SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_A_FLOAT = "SDL.gpu.texture.create.d3d12.clear.a";

    public const string SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_DEPTH_FLOAT = "SDL.gpu.texture.create.d3d12.clear.depth";

    public const string SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_STENCIL_NUMBER = "SDL.gpu.texture.create.d3d12.clear.stencil";

    public const string SDL_PROP_GPU_TEXTURE_CREATE_NAME_STRING = "SDL.gpu.texture.create.name";

    public const string SDL_PROP_GPU_BUFFER_CREATE_NAME_STRING = "SDL.gpu.buffer.create.name";

    public const string SDL_PROP_GPU_TRANSFERBUFFER_CREATE_NAME_STRING = "SDL.gpu.transferbuffer.create.name";

    public const uint SDL_GPU_TEXTUREUSAGE_SAMPLER = 1;  /* (1u << 0) */

    public const uint SDL_GPU_TEXTUREUSAGE_COLOR_TARGET = 2;  /* (1u << 1) */

    public const uint SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET = 4;  /* (1u << 2) */

    public const uint SDL_GPU_TEXTUREUSAGE_GRAPHICS_STORAGE_READ = 8;  /* (1u << 3) */

    public const uint SDL_GPU_TEXTUREUSAGE_COMPUTE_STORAGE_READ = 16;  /* (1u << 4) */

    public const uint SDL_GPU_TEXTUREUSAGE_COMPUTE_STORAGE_WRITE = 32;  /* (1u << 5) */

    public const uint SDL_GPU_TEXTUREUSAGE_COMPUTE_STORAGE_SIMULTANEOUS_READ_WRITE = 64;  /* (1u << 6) */

    public const uint SDL_GPU_BUFFERUSAGE_VERTEX = 1;  /* (1u << 0) */

    public const uint SDL_GPU_BUFFERUSAGE_INDEX = 2;  /* (1u << 1) */

    public const uint SDL_GPU_BUFFERUSAGE_INDIRECT = 4;  /* (1u << 2) */

    public const uint SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ = 8;  /* (1u << 3) */

    public const uint SDL_GPU_BUFFERUSAGE_COMPUTE_STORAGE_READ = 16;  /* (1u << 4) */

    public const uint SDL_GPU_BUFFERUSAGE_COMPUTE_STORAGE_WRITE = 32;  /* (1u << 5) */

    public const int SDL_GPU_SHADERFORMAT_INVALID = 0;  /* 0 */

    public const uint SDL_GPU_SHADERFORMAT_PRIVATE = 1;  /* (1u << 0) */

    public const uint SDL_GPU_SHADERFORMAT_SPIRV = 2;  /* (1u << 1) */

    public const uint SDL_GPU_SHADERFORMAT_DXBC = 4;  /* (1u << 2) */

    public const uint SDL_GPU_SHADERFORMAT_DXIL = 8;  /* (1u << 3) */

    public const uint SDL_GPU_SHADERFORMAT_MSL = 16;  /* (1u << 4) */

    public const uint SDL_GPU_SHADERFORMAT_METALLIB = 32;  /* (1u << 5) */

    public const uint SDL_GPU_COLORCOMPONENT_R = 1;  /* (1u << 0) */

    public const uint SDL_GPU_COLORCOMPONENT_G = 2;  /* (1u << 1) */

    public const uint SDL_GPU_COLORCOMPONENT_B = 4;  /* (1u << 2) */

    public const uint SDL_GPU_COLORCOMPONENT_A = 8;  /* (1u << 3) */

    /*
     * Checks for GPU runtime support.
     *
     * \param format_flags a bitflag indicating which shader formats the app is
     *                     able to provide.
     * \param name the preferred GPU driver, or NULL to let SDL pick the optimal
     *             driver.
     * \returns true if supported, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUDevice
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GPUSupportsShaderFormats(SDL_GPUShaderFormat format_flags, byte* name);

    /*
     * Checks for GPU runtime support.
     *
     * \param props the properties to use.
     * \returns true if supported, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUDeviceWithProperties
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GPUSupportsProperties(SDL_PropertiesID props);

    /*
     * Creates a GPU context.
     *
     * The GPU driver name can be one of the following:
     *
     * - "vulkan": [Vulkan](CategoryGPU#vulkan)
     * - "direct3d12": [D3D12](CategoryGPU#d3d12)
     * - "metal": [Metal](CategoryGPU#metal)
     * - NULL: let SDL pick the optimal driver
     *
     * \param format_flags a bitflag indicating which shader formats the app is
     *                     able to provide.
     * \param debug_mode enable debug mode properties and validations.
     * \param name the preferred GPU driver, or NULL to let SDL pick the optimal
     *             driver.
     * \returns a GPU context on success or NULL on failure; call SDL_GetError()
     *          for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUDeviceWithProperties
     * \sa SDL_GetGPUShaderFormats
     * \sa SDL_GetGPUDeviceDriver
     * \sa SDL_DestroyGPUDevice
     * \sa SDL_GPUSupportsShaderFormats
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUDevice SDL_CreateGPUDevice(SDL_GPUShaderFormat format_flags, [MarshalAs(UnmanagedType.U1)] bool debug_mode, byte* name);

    /*
     * Creates a GPU context.
     *
     * These are the supported properties:
     *
     * - `SDL_PROP_GPU_DEVICE_CREATE_DEBUGMODE_BOOLEAN`: enable debug mode
     *   properties and validations, defaults to true.
     * - `SDL_PROP_GPU_DEVICE_CREATE_PREFERLOWPOWER_BOOLEAN`: enable to prefer
     *   energy efficiency over maximum GPU performance, defaults to false.
     * - `SDL_PROP_GPU_DEVICE_CREATE_VERBOSE_BOOLEAN`: enable to automatically log
     *   useful debug information on device creation, defaults to true.
     * - `SDL_PROP_GPU_DEVICE_CREATE_NAME_STRING`: the name of the GPU driver to
     *   use, if a specific one is desired.
     * - `SDL_PROP_GPU_DEVICE_CREATE_FEATURE_CLIP_DISTANCE_BOOLEAN`: Enable Vulkan
     *   device feature shaderClipDistance. If disabled, clip distances are not
     *   supported in shader code: gl_ClipDistance[] built-ins of GLSL,
     *   SV_ClipDistance0/1 semantics of HLSL and [[clip_distance]] attribute of
     *   Metal. Disabling optional features allows the application to run on some
     *   older Android devices. Defaults to true.
     * - `SDL_PROP_GPU_DEVICE_CREATE_FEATURE_DEPTH_CLAMPING_BOOLEAN`: Enable
     *   Vulkan device feature depthClamp. If disabled, there is no depth clamp
     *   support and enable_depth_clip in SDL_GPURasterizerState must always be
     *   set to true. Disabling optional features allows the application to run on
     *   some older Android devices. Defaults to true.
     * - `SDL_PROP_GPU_DEVICE_CREATE_FEATURE_INDIRECT_DRAW_FIRST_INSTANCE_BOOLEAN`:
     *   Enable Vulkan device feature drawIndirectFirstInstance. If disabled, the
     *   argument first_instance of SDL_GPUIndirectDrawCommand must be set to
     *   zero. Disabling optional features allows the application to run on some
     *   older Android devices. Defaults to true.
     * - `SDL_PROP_GPU_DEVICE_CREATE_FEATURE_ANISOTROPY_BOOLEAN`: Enable Vulkan
     *   device feature samplerAnisotropy. If disabled, enable_anisotropy of
     *   SDL_GPUSamplerCreateInfo must be set to false. Disabling optional
     *   features allows the application to run on some older Android devices.
     *   Defaults to true.
     *
     * These are the current shader format properties:
     *
     * - `SDL_PROP_GPU_DEVICE_CREATE_SHADERS_PRIVATE_BOOLEAN`: The app is able to
     *   provide shaders for an NDA platform.
     * - `SDL_PROP_GPU_DEVICE_CREATE_SHADERS_SPIRV_BOOLEAN`: The app is able to
     *   provide SPIR-V shaders if applicable.
     * - `SDL_PROP_GPU_DEVICE_CREATE_SHADERS_DXBC_BOOLEAN`: The app is able to
     *   provide DXBC shaders if applicable
     * - `SDL_PROP_GPU_DEVICE_CREATE_SHADERS_DXIL_BOOLEAN`: The app is able to
     *   provide DXIL shaders if applicable.
     * - `SDL_PROP_GPU_DEVICE_CREATE_SHADERS_MSL_BOOLEAN`: The app is able to
     *   provide MSL shaders if applicable.
     * - `SDL_PROP_GPU_DEVICE_CREATE_SHADERS_METALLIB_BOOLEAN`: The app is able to
     *   provide Metal shader libraries if applicable.
     *
     * With the D3D12 backend:
     *
     * - `SDL_PROP_GPU_DEVICE_CREATE_D3D12_SEMANTIC_NAME_STRING`: the prefix to
     *   use for all vertex semantics, default is "TEXCOORD".
     * - `SDL_PROP_GPU_DEVICE_CREATE_D3D12_ALLOW_FEWER_RESOURCE_SLOTS_BOOLEAN`: By
     *   default, Resourcing Binding Tier 2 is required for D3D12 support.
     *   However, an application can set this property to true to enable Tier 1
     *   support, if (and only if) the application uses 8 or fewer storage
     *   resources across all shader stages. As of writing, this property is
     *   useful for targeting Intel Haswell and Broadwell GPUs; other hardware
     *   either supports Tier 2 Resource Binding or does not support D3D12 in any
     *   capacity. Defaults to false.
     *
     * With the Vulkan backend:
     *
     * - `SDL_PROP_GPU_DEVICE_CREATE_VULKAN_REQUIRE_HARDWARE_ACCELERATION_BOOLEAN`:
     *   By default, Vulkan device enumeration includes drivers of all types,
     *   including software renderers (for example, the Lavapipe Mesa driver).
     *   This can be useful if your application _requires_ SDL_GPU, but if you can
     *   provide your own fallback renderer (for example, an OpenGL renderer) this
     *   property can be set to true. Defaults to false.
     * - `SDL_PROP_GPU_DEVICE_CREATE_VULKAN_OPTIONS_POINTER`: a pointer to an
     *   SDL_GPUVulkanOptions structure to be processed during device creation.
     *   This allows configuring a variety of Vulkan-specific options such as
     *   increasing the API version and opting into extensions aside from the
     *   minimal set SDL requires.
     *
     * \param props the properties to use.
     * \returns a GPU context on success or NULL on failure; call SDL_GetError()
     *          for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetGPUShaderFormats
     * \sa SDL_GetGPUDeviceDriver
     * \sa SDL_DestroyGPUDevice
     * \sa SDL_GPUSupportsProperties
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUDevice SDL_CreateGPUDeviceWithProperties(SDL_PropertiesID props);

    /*
     * Destroys a GPU context previously returned by SDL_CreateGPUDevice.
     *
     * \param device a GPU Context to destroy.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUDevice
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DestroyGPUDevice(SDL_GPUDevice device);

    /*
     * Get the number of GPU drivers compiled into SDL.
     *
     * \returns the number of built in GPU drivers.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetGPUDriver
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetNumGPUDrivers();

    /*
     * Get the name of a built in GPU driver.
     *
     * The GPU drivers are presented in the order in which they are normally
     * checked during initialization.
     *
     * The names of drivers are all simple, low-ASCII identifiers, like "vulkan",
     * "metal" or "direct3d12". These never have Unicode characters, and are not
     * meant to be proper names.
     *
     * \param index the index of a GPU driver.
     * \returns the name of the GPU driver with the given **index**.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetNumGPUDrivers
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetGPUDriver(int index);

    /*
     * Returns the name of the backend used to create this GPU context.
     *
     * \param device a GPU context to query.
     * \returns the name of the device's driver, or NULL on error.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetGPUDeviceDriver(SDL_GPUDevice device);

    /*
     * Returns the supported shader formats for this GPU context.
     *
     * \param device a GPU context to query.
     * \returns a bitflag indicating which shader formats the driver is able to
     *          consume.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUShaderFormat SDL_GetGPUShaderFormats(SDL_GPUDevice device);

    /*
     * Get the properties associated with a GPU device.
     *
     * All properties are optional and may differ between GPU backends and SDL
     * versions.
     *
     * The following properties are provided by SDL:
     *
     * `SDL_PROP_GPU_DEVICE_NAME_STRING`: Contains the name of the underlying
     * device as reported by the system driver. This string has no standardized
     * format, is highly inconsistent between hardware devices and drivers, and is
     * able to change at any time. Do not attempt to parse this string as it is
     * bound to fail at some point in the future when system drivers are updated,
     * new hardware devices are introduced, or when SDL adds new GPU backends or
     * modifies existing ones.
     *
     * Strings that have been found in the wild include:
     *
     * - GTX 970
     * - GeForce GTX 970
     * - NVIDIA GeForce GTX 970
     * - Microsoft Direct3D12 (NVIDIA GeForce GTX 970)
     * - NVIDIA Graphics Device
     * - GeForce GPU
     * - P106-100
     * - AMD 15D8:C9
     * - AMD Custom GPU 0405
     * - AMD Radeon (TM) Graphics
     * - ASUS Radeon RX 470 Series
     * - Intel(R) Arc(tm) A380 Graphics (DG2)
     * - Virtio-GPU Venus (NVIDIA TITAN V)
     * - SwiftShader Device (LLVM 16.0.0)
     * - llvmpipe (LLVM 15.0.4, 256 bits)
     * - Microsoft Basic Render Driver
     * - unknown device
     *
     * The above list shows that the same device can have different formats, the
     * vendor name may or may not appear in the string, the included vendor name
     * may not be the vendor of the chipset on the device, some manufacturers
     * include pseudo-legal marks while others don't, some devices may not use a
     * marketing name in the string, the device string may be wrapped by the name
     * of a translation interface, the device may be emulated in software, or the
     * string may contain generic text that does not identify the device at all.
     *
     * `SDL_PROP_GPU_DEVICE_DRIVER_NAME_STRING`: Contains the self-reported name
     * of the underlying system driver.
     *
     * Strings that have been found in the wild include:
     *
     * - Intel Corporation
     * - Intel open-source Mesa driver
     * - Qualcomm Technologies Inc. Adreno Vulkan Driver
     * - MoltenVK
     * - Mali-G715
     * - venus
     *
     * `SDL_PROP_GPU_DEVICE_DRIVER_VERSION_STRING`: Contains the self-reported
     * version of the underlying system driver. This is a relatively short version
     * string in an unspecified format. If SDL_PROP_GPU_DEVICE_DRIVER_INFO_STRING
     * is available then that property should be preferred over this one as it may
     * contain additional information that is useful for identifying the exact
     * driver version used.
     *
     * Strings that have been found in the wild include:
     *
     * - 53.0.0
     * - 0.405.2463
     * - 32.0.15.6614
     *
     * `SDL_PROP_GPU_DEVICE_DRIVER_INFO_STRING`: Contains the detailed version
     * information of the underlying system driver as reported by the driver. This
     * is an arbitrary string with no standardized format and it may contain
     * newlines. This property should be preferred over
     * SDL_PROP_GPU_DEVICE_DRIVER_VERSION_STRING if it is available as it usually
     * contains the same information but in a format that is easier to read.
     *
     * Strings that have been found in the wild include:
     *
     * - 101.6559
     * - 1.2.11
     * - Mesa 21.2.2 (LLVM 12.0.1)
     * - Mesa 22.2.0-devel (git-f226222 2022-04-14 impish-oibaf-ppa)
     * - v1.r53p0-00eac0.824c4f31403fb1fbf8ee1042422c2129
     *
     * This string has also been observed to be a multiline string (which has a
     * trailing newline):
     *
     * ```
     * Driver Build: 85da404, I46ff5fc46f, 1606794520
     * Date: 11/30/20
     * Compiler Version: EV031.31.04.01
     * Driver Branch: promo490_3_Google
     * ```
     *
     * \param device a GPU context to query.
     * \returns a valid property ID on success or 0 on failure; call
     *          SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.4.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PropertiesID SDL_GetGPUDeviceProperties(SDL_GPUDevice device);

    /*
     * Creates a pipeline object to be used in a compute workflow.
     *
     * Shader resource bindings must be authored to follow a particular order
     * depending on the shader format.
     *
     * For SPIR-V shaders, use the following resource sets:
     *
     * - 0: Sampled textures, followed by read-only storage textures, followed by
     *   read-only storage buffers
     * - 1: Read-write storage textures, followed by read-write storage buffers
     * - 2: Uniform buffers
     *
     * For DXBC and DXIL shaders, use the following register order:
     *
     * - (t[n], space0): Sampled textures, followed by read-only storage textures,
     *   followed by read-only storage buffers
     * - (u[n], space1): Read-write storage textures, followed by read-write
     *   storage buffers
     * - (b[n], space2): Uniform buffers
     *
     * For MSL/metallib, use the following order:
     *
     * - [[buffer]]: Uniform buffers, followed by read-only storage buffers,
     *   followed by read-write storage buffers
     * - [[texture]]: Sampled textures, followed by read-only storage textures,
     *   followed by read-write storage textures
     *
     * There are optional properties that can be provided through `props`. These
     * are the supported properties:
     *
     * - `SDL_PROP_GPU_COMPUTEPIPELINE_CREATE_NAME_STRING`: a name that can be
     *   displayed in debugging tools.
     *
     * \param device a GPU Context.
     * \param createinfo a struct describing the state of the compute pipeline to
     *                   create.
     * \returns a compute pipeline object on success, or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_BindGPUComputePipeline
     * \sa SDL_ReleaseGPUComputePipeline
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUComputePipeline SDL_CreateGPUComputePipeline(SDL_GPUDevice device, SDL_GPUComputePipelineCreateInfo* createinfo);

    /*
     * Creates a pipeline object to be used in a graphics workflow.
     *
     * There are optional properties that can be provided through `props`. These
     * are the supported properties:
     *
     * - `SDL_PROP_GPU_GRAPHICSPIPELINE_CREATE_NAME_STRING`: a name that can be
     *   displayed in debugging tools.
     *
     * \param device a GPU Context.
     * \param createinfo a struct describing the state of the graphics pipeline to
     *                   create.
     * \returns a graphics pipeline object on success, or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUShader
     * \sa SDL_BindGPUGraphicsPipeline
     * \sa SDL_ReleaseGPUGraphicsPipeline
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUGraphicsPipeline SDL_CreateGPUGraphicsPipeline(SDL_GPUDevice device, SDL_GPUGraphicsPipelineCreateInfo* createinfo);

    /*
     * Creates a sampler object to be used when binding textures in a graphics
     * workflow.
     *
     * There are optional properties that can be provided through `props`. These
     * are the supported properties:
     *
     * - `SDL_PROP_GPU_SAMPLER_CREATE_NAME_STRING`: a name that can be displayed
     *   in debugging tools.
     *
     * \param device a GPU Context.
     * \param createinfo a struct describing the state of the sampler to create.
     * \returns a sampler object on success, or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_BindGPUVertexSamplers
     * \sa SDL_BindGPUFragmentSamplers
     * \sa SDL_ReleaseGPUSampler
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUSampler SDL_CreateGPUSampler(SDL_GPUDevice device, SDL_GPUSamplerCreateInfo* createinfo);

    /*
     * Creates a shader to be used when creating a graphics pipeline.
     *
     * Shader resource bindings must be authored to follow a particular order
     * depending on the shader format.
     *
     * For SPIR-V shaders, use the following resource sets:
     *
     * For vertex shaders:
     *
     * - 0: Sampled textures, followed by storage textures, followed by storage
     *   buffers
     * - 1: Uniform buffers
     *
     * For fragment shaders:
     *
     * - 2: Sampled textures, followed by storage textures, followed by storage
     *   buffers
     * - 3: Uniform buffers
     *
     * For DXBC and DXIL shaders, use the following register order:
     *
     * For vertex shaders:
     *
     * - (t[n], space0): Sampled textures, followed by storage textures, followed
     *   by storage buffers
     * - (s[n], space0): Samplers with indices corresponding to the sampled
     *   textures
     * - (b[n], space1): Uniform buffers
     *
     * For pixel shaders:
     *
     * - (t[n], space2): Sampled textures, followed by storage textures, followed
     *   by storage buffers
     * - (s[n], space2): Samplers with indices corresponding to the sampled
     *   textures
     * - (b[n], space3): Uniform buffers
     *
     * For MSL/metallib, use the following order:
     *
     * - [[texture]]: Sampled textures, followed by storage textures
     * - [[sampler]]: Samplers with indices corresponding to the sampled textures
     * - [[buffer]]: Uniform buffers, followed by storage buffers. Vertex buffer 0
     *   is bound at [[buffer(14)]], vertex buffer 1 at [[buffer(15)]], and so on.
     *   Rather than manually authoring vertex buffer indices, use the
     *   [[stage_in]] attribute which will automatically use the vertex input
     *   information from the SDL_GPUGraphicsPipeline.
     *
     * Shader semantics other than system-value semantics do not matter in D3D12
     * and for ease of use the SDL implementation assumes that non system-value
     * semantics will all be TEXCOORD. If you are using HLSL as the shader source
     * language, your vertex semantics should start at TEXCOORD0 and increment
     * like so: TEXCOORD1, TEXCOORD2, etc. If you wish to change the semantic
     * prefix to something other than TEXCOORD you can use
     * SDL_PROP_GPU_DEVICE_CREATE_D3D12_SEMANTIC_NAME_STRING with
     * SDL_CreateGPUDeviceWithProperties().
     *
     * There are optional properties that can be provided through `props`. These
     * are the supported properties:
     *
     * - `SDL_PROP_GPU_SHADER_CREATE_NAME_STRING`: a name that can be displayed in
     *   debugging tools.
     *
     * \param device a GPU Context.
     * \param createinfo a struct describing the state of the shader to create.
     * \returns a shader object on success, or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUGraphicsPipeline
     * \sa SDL_ReleaseGPUShader
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUShader SDL_CreateGPUShader(SDL_GPUDevice device, SDL_GPUShaderCreateInfo* createinfo);

    /*
     * Creates a texture object to be used in graphics or compute workflows.
     *
     * The contents of this texture are undefined until data is written to the
     * texture, either via SDL_UploadToGPUTexture or by performing a render or
     * compute pass with this texture as a target.
     *
     * Note that certain combinations of usage flags are invalid. For example, a
     * texture cannot have both the SAMPLER and GRAPHICS_STORAGE_READ flags.
     *
     * If you request a sample count higher than the hardware supports, the
     * implementation will automatically fall back to the highest available sample
     * count.
     *
     * There are optional properties that can be provided through
     * SDL_GPUTextureCreateInfo's `props`. These are the supported properties:
     *
     * - `SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_R_FLOAT`: (Direct3D 12 only) if
     *   the texture usage is SDL_GPU_TEXTUREUSAGE_COLOR_TARGET, clear the texture
     *   to a color with this red intensity. Defaults to zero.
     * - `SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_G_FLOAT`: (Direct3D 12 only) if
     *   the texture usage is SDL_GPU_TEXTUREUSAGE_COLOR_TARGET, clear the texture
     *   to a color with this green intensity. Defaults to zero.
     * - `SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_B_FLOAT`: (Direct3D 12 only) if
     *   the texture usage is SDL_GPU_TEXTUREUSAGE_COLOR_TARGET, clear the texture
     *   to a color with this blue intensity. Defaults to zero.
     * - `SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_A_FLOAT`: (Direct3D 12 only) if
     *   the texture usage is SDL_GPU_TEXTUREUSAGE_COLOR_TARGET, clear the texture
     *   to a color with this alpha intensity. Defaults to zero.
     * - `SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_DEPTH_FLOAT`: (Direct3D 12 only)
     *   if the texture usage is SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET, clear
     *   the texture to a depth of this value. Defaults to zero.
     * - `SDL_PROP_GPU_TEXTURE_CREATE_D3D12_CLEAR_STENCIL_NUMBER`: (Direct3D 12
     *   only) if the texture usage is SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET,
     *   clear the texture to a stencil of this Uint8 value. Defaults to zero.
     * - `SDL_PROP_GPU_TEXTURE_CREATE_NAME_STRING`: a name that can be displayed
     *   in debugging tools.
     *
     * \param device a GPU Context.
     * \param createinfo a struct describing the state of the texture to create.
     * \returns a texture object on success, or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_UploadToGPUTexture
     * \sa SDL_DownloadFromGPUTexture
     * \sa SDL_BeginGPURenderPass
     * \sa SDL_BeginGPUComputePass
     * \sa SDL_BindGPUVertexSamplers
     * \sa SDL_BindGPUVertexStorageTextures
     * \sa SDL_BindGPUFragmentSamplers
     * \sa SDL_BindGPUFragmentStorageTextures
     * \sa SDL_BindGPUComputeStorageTextures
     * \sa SDL_BlitGPUTexture
     * \sa SDL_ReleaseGPUTexture
     * \sa SDL_GPUTextureSupportsFormat
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUTexture SDL_CreateGPUTexture(SDL_GPUDevice device, SDL_GPUTextureCreateInfo* createinfo);

    /*
     * Creates a buffer object to be used in graphics or compute workflows.
     *
     * The contents of this buffer are undefined until data is written to the
     * buffer.
     *
     * Note that certain combinations of usage flags are invalid. For example, a
     * buffer cannot have both the VERTEX and INDEX flags.
     *
     * If you use a STORAGE flag, the data in the buffer must respect std140
     * layout conventions. In practical terms this means you must ensure that vec3
     * and vec4 fields are 16-byte aligned.
     *
     * For better understanding of underlying concepts and memory management with
     * SDL GPU API, you may refer
     * [this blog post](https://moonside.games/posts/sdl-gpu-concepts-cycling/)
     * .
     *
     * There are optional properties that can be provided through `props`. These
     * are the supported properties:
     *
     * - `SDL_PROP_GPU_BUFFER_CREATE_NAME_STRING`: a name that can be displayed in
     *   debugging tools.
     *
     * \param device a GPU Context.
     * \param createinfo a struct describing the state of the buffer to create.
     * \returns a buffer object on success, or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_UploadToGPUBuffer
     * \sa SDL_DownloadFromGPUBuffer
     * \sa SDL_CopyGPUBufferToBuffer
     * \sa SDL_BindGPUVertexBuffers
     * \sa SDL_BindGPUIndexBuffer
     * \sa SDL_BindGPUVertexStorageBuffers
     * \sa SDL_BindGPUFragmentStorageBuffers
     * \sa SDL_DrawGPUPrimitivesIndirect
     * \sa SDL_DrawGPUIndexedPrimitivesIndirect
     * \sa SDL_BindGPUComputeStorageBuffers
     * \sa SDL_DispatchGPUComputeIndirect
     * \sa SDL_ReleaseGPUBuffer
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUBuffer SDL_CreateGPUBuffer(SDL_GPUDevice device, SDL_GPUBufferCreateInfo* createinfo);

    /*
     * Creates a transfer buffer to be used when uploading to or downloading from
     * graphics resources.
     *
     * Download buffers can be particularly expensive to create, so it is good
     * practice to reuse them if data will be downloaded regularly.
     *
     * There are optional properties that can be provided through `props`. These
     * are the supported properties:
     *
     * - `SDL_PROP_GPU_TRANSFERBUFFER_CREATE_NAME_STRING`: a name that can be
     *   displayed in debugging tools.
     *
     * \param device a GPU Context.
     * \param createinfo a struct describing the state of the transfer buffer to
     *                   create.
     * \returns a transfer buffer on success, or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_UploadToGPUBuffer
     * \sa SDL_DownloadFromGPUBuffer
     * \sa SDL_UploadToGPUTexture
     * \sa SDL_DownloadFromGPUTexture
     * \sa SDL_ReleaseGPUTransferBuffer
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUTransferBuffer SDL_CreateGPUTransferBuffer(SDL_GPUDevice device, SDL_GPUTransferBufferCreateInfo* createinfo);

    /*
     * Sets an arbitrary string constant to label a buffer.
     *
     * You should use SDL_PROP_GPU_BUFFER_CREATE_NAME_STRING with
     * SDL_CreateGPUBuffer instead of this function to avoid thread safety issues.
     *
     * \param device a GPU Context.
     * \param buffer a buffer to attach the name to.
     * \param text a UTF-8 string constant to mark as the name of the buffer.
     *
     * \threadsafety This function is not thread safe, you must make sure the
     *               buffer is not simultaneously used by any other thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUBuffer
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetGPUBufferName(SDL_GPUDevice device, SDL_GPUBuffer buffer, byte* text);

    /*
     * Sets an arbitrary string constant to label a texture.
     *
     * You should use SDL_PROP_GPU_TEXTURE_CREATE_NAME_STRING with
     * SDL_CreateGPUTexture instead of this function to avoid thread safety
     * issues.
     *
     * \param device a GPU Context.
     * \param texture a texture to attach the name to.
     * \param text a UTF-8 string constant to mark as the name of the texture.
     *
     * \threadsafety This function is not thread safe, you must make sure the
     *               texture is not simultaneously used by any other thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUTexture
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetGPUTextureName(SDL_GPUDevice device, SDL_GPUTexture texture, byte* text);

    /*
     * Inserts an arbitrary string label into the command buffer callstream.
     *
     * Useful for debugging.
     *
     * On Direct3D 12, using SDL_InsertGPUDebugLabel requires
     * WinPixEventRuntime.dll to be in your PATH or in the same directory as your
     * executable. See
     * [here](https://devblogs.microsoft.com/pix/winpixeventruntime/)
     * for instructions on how to obtain it.
     *
     * \param command_buffer a command buffer.
     * \param text a UTF-8 string constant to insert as the label.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_InsertGPUDebugLabel(SDL_GPUCommandBuffer command_buffer, byte* text);

    /*
     * Begins a debug group with an arbitrary name.
     *
     * Used for denoting groups of calls when viewing the command buffer
     * callstream in a graphics debugging tool.
     *
     * Each call to SDL_PushGPUDebugGroup must have a corresponding call to
     * SDL_PopGPUDebugGroup.
     *
     * On Direct3D 12, using SDL_PushGPUDebugGroup requires WinPixEventRuntime.dll
     * to be in your PATH or in the same directory as your executable. See
     * [here](https://devblogs.microsoft.com/pix/winpixeventruntime/)
     * for instructions on how to obtain it.
     *
     * On some backends (e.g. Metal), pushing a debug group during a
     * render/blit/compute pass will create a group that is scoped to the native
     * pass rather than the command buffer. For best results, if you push a debug
     * group during a pass, always pop it in the same pass.
     *
     * \param command_buffer a command buffer.
     * \param name a UTF-8 string constant that names the group.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PopGPUDebugGroup
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_PushGPUDebugGroup(SDL_GPUCommandBuffer command_buffer, byte* name);

    /*
     * Ends the most-recently pushed debug group.
     *
     * On Direct3D 12, using SDL_PopGPUDebugGroup requires WinPixEventRuntime.dll
     * to be in your PATH or in the same directory as your executable. See
     * [here](https://devblogs.microsoft.com/pix/winpixeventruntime/)
     * for instructions on how to obtain it.
     *
     * \param command_buffer a command buffer.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PushGPUDebugGroup
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_PopGPUDebugGroup(SDL_GPUCommandBuffer command_buffer);

    /*
     * Frees the given texture as soon as it is safe to do so.
     *
     * You must not reference the texture after calling this function.
     *
     * \param device a GPU context.
     * \param texture a texture to be destroyed.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ReleaseGPUTexture(SDL_GPUDevice device, SDL_GPUTexture texture);

    /*
     * Frees the given sampler as soon as it is safe to do so.
     *
     * You must not reference the sampler after calling this function.
     *
     * \param device a GPU context.
     * \param sampler a sampler to be destroyed.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ReleaseGPUSampler(SDL_GPUDevice device, SDL_GPUSampler sampler);

    /*
     * Frees the given buffer as soon as it is safe to do so.
     *
     * You must not reference the buffer after calling this function.
     *
     * \param device a GPU context.
     * \param buffer a buffer to be destroyed.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ReleaseGPUBuffer(SDL_GPUDevice device, SDL_GPUBuffer buffer);

    /*
     * Frees the given transfer buffer as soon as it is safe to do so.
     *
     * You must not reference the transfer buffer after calling this function.
     *
     * \param device a GPU context.
     * \param transfer_buffer a transfer buffer to be destroyed.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ReleaseGPUTransferBuffer(SDL_GPUDevice device, SDL_GPUTransferBuffer transfer_buffer);

    /*
     * Frees the given compute pipeline as soon as it is safe to do so.
     *
     * You must not reference the compute pipeline after calling this function.
     *
     * \param device a GPU context.
     * \param compute_pipeline a compute pipeline to be destroyed.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ReleaseGPUComputePipeline(SDL_GPUDevice device, SDL_GPUComputePipeline compute_pipeline);

    /*
     * Frees the given shader as soon as it is safe to do so.
     *
     * You must not reference the shader after calling this function.
     *
     * \param device a GPU context.
     * \param shader a shader to be destroyed.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ReleaseGPUShader(SDL_GPUDevice device, SDL_GPUShader shader);

    /*
     * Frees the given graphics pipeline as soon as it is safe to do so.
     *
     * You must not reference the graphics pipeline after calling this function.
     *
     * \param device a GPU context.
     * \param graphics_pipeline a graphics pipeline to be destroyed.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ReleaseGPUGraphicsPipeline(SDL_GPUDevice device, SDL_GPUGraphicsPipeline graphics_pipeline);

    /*
     * Acquire a command buffer.
     *
     * This command buffer is managed by the implementation and should not be
     * freed by the user. The command buffer may only be used on the thread it was
     * acquired on. The command buffer should be submitted on the thread it was
     * acquired on.
     *
     * It is valid to acquire multiple command buffers on the same thread at once.
     * In fact a common design pattern is to acquire two command buffers per frame
     * where one is dedicated to render and compute passes and the other is
     * dedicated to copy passes and other preparatory work such as generating
     * mipmaps. Interleaving commands between the two command buffers reduces the
     * total amount of passes overall which improves rendering performance.
     *
     * \param device a GPU context.
     * \returns a command buffer, or NULL on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SubmitGPUCommandBuffer
     * \sa SDL_SubmitGPUCommandBufferAndAcquireFence
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUCommandBuffer SDL_AcquireGPUCommandBuffer(SDL_GPUDevice device);

    /*
     * Pushes data to a vertex uniform slot on the command buffer.
     *
     * Subsequent draw calls in this command buffer will use this uniform data.
     *
     * The data being pushed must respect std140 layout conventions. In practical
     * terms this means you must ensure that vec3 and vec4 fields are 16-byte
     * aligned.
     *
     * For detailed information about accessing uniform data from a shader, please
     * refer to SDL_CreateGPUShader.
     *
     * \param command_buffer a command buffer.
     * \param slot_index the vertex uniform slot to push data to.
     * \param data client data to write.
     * \param length the length of the data to write.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_PushGPUVertexUniformData(SDL_GPUCommandBuffer command_buffer, uint slot_index, void* data, uint length);

    /*
     * Pushes data to a fragment uniform slot on the command buffer.
     *
     * Subsequent draw calls in this command buffer will use this uniform data.
     *
     * The data being pushed must respect std140 layout conventions. In practical
     * terms this means you must ensure that vec3 and vec4 fields are 16-byte
     * aligned.
     *
     * \param command_buffer a command buffer.
     * \param slot_index the fragment uniform slot to push data to.
     * \param data client data to write.
     * \param length the length of the data to write.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_PushGPUFragmentUniformData(SDL_GPUCommandBuffer command_buffer, uint slot_index, void* data, uint length);

    /*
     * Pushes data to a uniform slot on the command buffer.
     *
     * Subsequent draw calls in this command buffer will use this uniform data.
     *
     * The data being pushed must respect std140 layout conventions. In practical
     * terms this means you must ensure that vec3 and vec4 fields are 16-byte
     * aligned.
     *
     * \param command_buffer a command buffer.
     * \param slot_index the uniform slot to push data to.
     * \param data client data to write.
     * \param length the length of the data to write.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_PushGPUComputeUniformData(SDL_GPUCommandBuffer command_buffer, uint slot_index, void* data, uint length);

    /*
     * Begins a render pass on a command buffer.
     *
     * A render pass consists of a set of texture subresources (or depth slices in
     * the 3D texture case) which will be rendered to during the render pass,
     * along with corresponding clear values and load/store operations. All
     * operations related to graphics pipelines must take place inside of a render
     * pass. A default viewport and scissor state are automatically set when this
     * is called. You cannot begin another render pass, or begin a compute pass or
     * copy pass until you have ended the render pass.
     *
     * Using SDL_GPU_LOADOP_LOAD before any contents have been written to the
     * texture subresource will result in undefined behavior. SDL_GPU_LOADOP_CLEAR
     * will set the contents of the texture subresource to a single value before
     * any rendering is performed. It's fine to do an empty render pass using
     * SDL_GPU_STOREOP_STORE to clear a texture, but in general it's better to
     * think of clearing not as an independent operation but as something that's
     * done as the beginning of a render pass.
     *
     * \param command_buffer a command buffer.
     * \param color_target_infos an array of texture subresources with
     *                           corresponding clear values and load/store ops.
     * \param num_color_targets the number of color targets in the
     *                          color_target_infos array.
     * \param depth_stencil_target_info a texture subresource with corresponding
     *                                  clear value and load/store ops, may be
     *                                  NULL.
     * \returns a render pass handle.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_EndGPURenderPass
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPURenderPass SDL_BeginGPURenderPass(SDL_GPUCommandBuffer command_buffer, SDL_GPUColorTargetInfo* color_target_infos, uint num_color_targets, SDL_GPUDepthStencilTargetInfo* depth_stencil_target_info);

    /*
     * Binds a graphics pipeline on a render pass to be used in rendering.
     *
     * A graphics pipeline must be bound before making any draw calls.
     *
     * \param render_pass a render pass handle.
     * \param graphics_pipeline the graphics pipeline to bind.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUGraphicsPipeline(SDL_GPURenderPass render_pass, SDL_GPUGraphicsPipeline graphics_pipeline);

    /*
     * Sets the current viewport state on a command buffer.
     *
     * \param render_pass a render pass handle.
     * \param viewport the viewport to set.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetGPUViewport(SDL_GPURenderPass render_pass, SDL_GPUViewport* viewport);

    /*
     * Sets the current scissor state on a command buffer.
     *
     * \param render_pass a render pass handle.
     * \param scissor the scissor area to set.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetGPUScissor(SDL_GPURenderPass render_pass, SDL_Rect* scissor);

    /*
     * Sets the current blend constants on a command buffer.
     *
     * \param render_pass a render pass handle.
     * \param blend_constants the blend constant color.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GPU_BLENDFACTOR_CONSTANT_COLOR
     * \sa SDL_GPU_BLENDFACTOR_ONE_MINUS_CONSTANT_COLOR
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetGPUBlendConstants(SDL_GPURenderPass render_pass, SDL_FColor blend_constants);

    /*
     * Sets the current stencil reference value on a command buffer.
     *
     * \param render_pass a render pass handle.
     * \param reference the stencil reference value to set.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetGPUStencilReference(SDL_GPURenderPass render_pass, byte reference);

    /*
     * Binds vertex buffers on a command buffer for use with subsequent draw
     * calls.
     *
     * \param render_pass a render pass handle.
     * \param first_slot the vertex buffer slot to begin binding from.
     * \param bindings an array of SDL_GPUBufferBinding structs containing vertex
     *                 buffers and offset values.
     * \param num_bindings the number of bindings in the bindings array.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUVertexBuffers(SDL_GPURenderPass render_pass, uint first_slot, SDL_GPUBufferBinding* bindings, uint num_bindings);

    /*
     * Binds an index buffer on a command buffer for use with subsequent draw
     * calls.
     *
     * \param render_pass a render pass handle.
     * \param binding a pointer to a struct containing an index buffer and offset.
     * \param index_element_size whether the index values in the buffer are 16- or
     *                           32-bit.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUIndexBuffer(SDL_GPURenderPass render_pass, SDL_GPUBufferBinding* binding, SDL_GPUIndexElementSize index_element_size);

    /*
     * Binds texture-sampler pairs for use on the vertex shader.
     *
     * The textures must have been created with SDL_GPU_TEXTUREUSAGE_SAMPLER.
     *
     * Be sure your shader is set up according to the requirements documented in
     * SDL_CreateGPUShader().
     *
     * \param render_pass a render pass handle.
     * \param first_slot the vertex sampler slot to begin binding from.
     * \param texture_sampler_bindings an array of texture-sampler binding
     *                                 structs.
     * \param num_bindings the number of texture-sampler pairs to bind from the
     *                     array.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUShader
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUVertexSamplers(SDL_GPURenderPass render_pass, uint first_slot, SDL_GPUTextureSamplerBinding* texture_sampler_bindings, uint num_bindings);

    /*
     * Binds storage textures for use on the vertex shader.
     *
     * These textures must have been created with
     * SDL_GPU_TEXTUREUSAGE_GRAPHICS_STORAGE_READ.
     *
     * Be sure your shader is set up according to the requirements documented in
     * SDL_CreateGPUShader().
     *
     * \param render_pass a render pass handle.
     * \param first_slot the vertex storage texture slot to begin binding from.
     * \param storage_textures an array of storage textures.
     * \param num_bindings the number of storage texture to bind from the array.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUShader
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUVertexStorageTextures(SDL_GPURenderPass render_pass, uint first_slot, SDL_GPUTexture* storage_textures, uint num_bindings);

    /*
     * Binds storage buffers for use on the vertex shader.
     *
     * These buffers must have been created with
     * SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ.
     *
     * Be sure your shader is set up according to the requirements documented in
     * SDL_CreateGPUShader().
     *
     * \param render_pass a render pass handle.
     * \param first_slot the vertex storage buffer slot to begin binding from.
     * \param storage_buffers an array of buffers.
     * \param num_bindings the number of buffers to bind from the array.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUShader
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUVertexStorageBuffers(SDL_GPURenderPass render_pass, uint first_slot, SDL_GPUBuffer* storage_buffers, uint num_bindings);

    /*
     * Binds texture-sampler pairs for use on the fragment shader.
     *
     * The textures must have been created with SDL_GPU_TEXTUREUSAGE_SAMPLER.
     *
     * Be sure your shader is set up according to the requirements documented in
     * SDL_CreateGPUShader().
     *
     * \param render_pass a render pass handle.
     * \param first_slot the fragment sampler slot to begin binding from.
     * \param texture_sampler_bindings an array of texture-sampler binding
     *                                 structs.
     * \param num_bindings the number of texture-sampler pairs to bind from the
     *                     array.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUShader
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUFragmentSamplers(SDL_GPURenderPass render_pass, uint first_slot, SDL_GPUTextureSamplerBinding* texture_sampler_bindings, uint num_bindings);

    /*
     * Binds storage textures for use on the fragment shader.
     *
     * These textures must have been created with
     * SDL_GPU_TEXTUREUSAGE_GRAPHICS_STORAGE_READ.
     *
     * Be sure your shader is set up according to the requirements documented in
     * SDL_CreateGPUShader().
     *
     * \param render_pass a render pass handle.
     * \param first_slot the fragment storage texture slot to begin binding from.
     * \param storage_textures an array of storage textures.
     * \param num_bindings the number of storage textures to bind from the array.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUShader
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUFragmentStorageTextures(SDL_GPURenderPass render_pass, uint first_slot, SDL_GPUTexture* storage_textures, uint num_bindings);

    /*
     * Binds storage buffers for use on the fragment shader.
     *
     * These buffers must have been created with
     * SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ.
     *
     * Be sure your shader is set up according to the requirements documented in
     * SDL_CreateGPUShader().
     *
     * \param render_pass a render pass handle.
     * \param first_slot the fragment storage buffer slot to begin binding from.
     * \param storage_buffers an array of storage buffers.
     * \param num_bindings the number of storage buffers to bind from the array.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUShader
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUFragmentStorageBuffers(SDL_GPURenderPass render_pass, uint first_slot, SDL_GPUBuffer* storage_buffers, uint num_bindings);

    /*
     * Draws data using bound graphics state with an index buffer and instancing
     * enabled.
     *
     * You must not call this function before binding a graphics pipeline.
     *
     * Note that the `first_vertex` and `first_instance` parameters are NOT
     * compatible with built-in vertex/instance ID variables in shaders (for
     * example, SV_VertexID); GPU APIs and shader languages do not define these
     * built-in variables consistently, so if your shader depends on them, the
     * only way to keep behavior consistent and portable is to always pass 0 for
     * the correlating parameter in the draw calls.
     *
     * \param render_pass a render pass handle.
     * \param num_indices the number of indices to draw per instance.
     * \param num_instances the number of instances to draw.
     * \param first_index the starting index within the index buffer.
     * \param vertex_offset value added to vertex index before indexing into the
     *                      vertex buffer.
     * \param first_instance the ID of the first instance to draw.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DrawGPUIndexedPrimitives(SDL_GPURenderPass render_pass, uint num_indices, uint num_instances, uint first_index, int vertex_offset, uint first_instance);

    /*
     * Draws data using bound graphics state.
     *
     * You must not call this function before binding a graphics pipeline.
     *
     * Note that the `first_vertex` and `first_instance` parameters are NOT
     * compatible with built-in vertex/instance ID variables in shaders (for
     * example, SV_VertexID); GPU APIs and shader languages do not define these
     * built-in variables consistently, so if your shader depends on them, the
     * only way to keep behavior consistent and portable is to always pass 0 for
     * the correlating parameter in the draw calls.
     *
     * \param render_pass a render pass handle.
     * \param num_vertices the number of vertices to draw.
     * \param num_instances the number of instances that will be drawn.
     * \param first_vertex the index of the first vertex to draw.
     * \param first_instance the ID of the first instance to draw.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DrawGPUPrimitives(SDL_GPURenderPass render_pass, uint num_vertices, uint num_instances, uint first_vertex, uint first_instance);

    /*
     * Draws data using bound graphics state and with draw parameters set from a
     * buffer.
     *
     * The buffer must consist of tightly-packed draw parameter sets that each
     * match the layout of SDL_GPUIndirectDrawCommand. You must not call this
     * function before binding a graphics pipeline.
     *
     * \param render_pass a render pass handle.
     * \param buffer a buffer containing draw parameters.
     * \param offset the offset to start reading from the draw buffer.
     * \param draw_count the number of draw parameter sets that should be read
     *                   from the draw buffer.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DrawGPUPrimitivesIndirect(SDL_GPURenderPass render_pass, SDL_GPUBuffer buffer, uint offset, uint draw_count);

    /*
     * Draws data using bound graphics state with an index buffer enabled and with
     * draw parameters set from a buffer.
     *
     * The buffer must consist of tightly-packed draw parameter sets that each
     * match the layout of SDL_GPUIndexedIndirectDrawCommand. You must not call
     * this function before binding a graphics pipeline.
     *
     * \param render_pass a render pass handle.
     * \param buffer a buffer containing draw parameters.
     * \param offset the offset to start reading from the draw buffer.
     * \param draw_count the number of draw parameter sets that should be read
     *                   from the draw buffer.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DrawGPUIndexedPrimitivesIndirect(SDL_GPURenderPass render_pass, SDL_GPUBuffer buffer, uint offset, uint draw_count);

    /*
     * Ends the given render pass.
     *
     * All bound graphics state on the render pass command buffer is unset. The
     * render pass handle is now invalid.
     *
     * \param render_pass a render pass handle.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_EndGPURenderPass(SDL_GPURenderPass render_pass);

    /*
     * Begins a compute pass on a command buffer.
     *
     * A compute pass is defined by a set of texture subresources and buffers that
     * may be written to by compute pipelines. These textures and buffers must
     * have been created with the COMPUTE_STORAGE_WRITE bit or the
     * COMPUTE_STORAGE_SIMULTANEOUS_READ_WRITE bit. If you do not create a texture
     * with COMPUTE_STORAGE_SIMULTANEOUS_READ_WRITE, you must not read from the
     * texture in the compute pass. All operations related to compute pipelines
     * must take place inside of a compute pass. You must not begin another
     * compute pass, or a render pass or copy pass before ending the compute pass.
     *
     * A VERY IMPORTANT NOTE - Reads and writes in compute passes are NOT
     * implicitly synchronized. This means you may cause data races by both
     * reading and writing a resource region in a compute pass, or by writing
     * multiple times to a resource region. If your compute work depends on
     * reading the completed output from a previous dispatch, you MUST end the
     * current compute pass and begin a new one before you can safely access the
     * data. Otherwise you will receive unexpected results. Reading and writing a
     * texture in the same compute pass is only supported by specific texture
     * formats. Make sure you check the format support!
     *
     * \param command_buffer a command buffer.
     * \param storage_texture_bindings an array of writeable storage texture
     *                                 binding structs.
     * \param num_storage_texture_bindings the number of storage textures to bind
     *                                     from the array.
     * \param storage_buffer_bindings an array of writeable storage buffer binding
     *                                structs.
     * \param num_storage_buffer_bindings the number of storage buffers to bind
     *                                    from the array.
     * \returns a compute pass handle.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_EndGPUComputePass
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUComputePass SDL_BeginGPUComputePass(SDL_GPUCommandBuffer command_buffer, SDL_GPUStorageTextureReadWriteBinding* storage_texture_bindings, uint num_storage_texture_bindings, SDL_GPUStorageBufferReadWriteBinding* storage_buffer_bindings, uint num_storage_buffer_bindings);

    /*
     * Binds a compute pipeline on a command buffer for use in compute dispatch.
     *
     * \param compute_pass a compute pass handle.
     * \param compute_pipeline a compute pipeline to bind.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUComputePipeline(SDL_GPUComputePass compute_pass, SDL_GPUComputePipeline compute_pipeline);

    /*
     * Binds texture-sampler pairs for use on the compute shader.
     *
     * The textures must have been created with SDL_GPU_TEXTUREUSAGE_SAMPLER.
     *
     * Be sure your shader is set up according to the requirements documented in
     * SDL_CreateGPUComputePipeline().
     *
     * \param compute_pass a compute pass handle.
     * \param first_slot the compute sampler slot to begin binding from.
     * \param texture_sampler_bindings an array of texture-sampler binding
     *                                 structs.
     * \param num_bindings the number of texture-sampler bindings to bind from the
     *                     array.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUComputePipeline
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUComputeSamplers(SDL_GPUComputePass compute_pass, uint first_slot, SDL_GPUTextureSamplerBinding* texture_sampler_bindings, uint num_bindings);

    /*
     * Binds storage textures as readonly for use on the compute pipeline.
     *
     * These textures must have been created with
     * SDL_GPU_TEXTUREUSAGE_COMPUTE_STORAGE_READ.
     *
     * Be sure your shader is set up according to the requirements documented in
     * SDL_CreateGPUComputePipeline().
     *
     * \param compute_pass a compute pass handle.
     * \param first_slot the compute storage texture slot to begin binding from.
     * \param storage_textures an array of storage textures.
     * \param num_bindings the number of storage textures to bind from the array.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUComputePipeline
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUComputeStorageTextures(SDL_GPUComputePass compute_pass, uint first_slot, SDL_GPUTexture* storage_textures, uint num_bindings);

    /*
     * Binds storage buffers as readonly for use on the compute pipeline.
     *
     * These buffers must have been created with
     * SDL_GPU_BUFFERUSAGE_COMPUTE_STORAGE_READ.
     *
     * Be sure your shader is set up according to the requirements documented in
     * SDL_CreateGPUComputePipeline().
     *
     * \param compute_pass a compute pass handle.
     * \param first_slot the compute storage buffer slot to begin binding from.
     * \param storage_buffers an array of storage buffer binding structs.
     * \param num_bindings the number of storage buffers to bind from the array.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateGPUComputePipeline
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BindGPUComputeStorageBuffers(SDL_GPUComputePass compute_pass, uint first_slot, SDL_GPUBuffer* storage_buffers, uint num_bindings);

    /*
     * Dispatches compute work.
     *
     * You must not call this function before binding a compute pipeline.
     *
     * A VERY IMPORTANT NOTE If you dispatch multiple times in a compute pass, and
     * the dispatches write to the same resource region as each other, there is no
     * guarantee of which order the writes will occur. If the write order matters,
     * you MUST end the compute pass and begin another one.
     *
     * \param compute_pass a compute pass handle.
     * \param groupcount_x number of local workgroups to dispatch in the X
     *                     dimension.
     * \param groupcount_y number of local workgroups to dispatch in the Y
     *                     dimension.
     * \param groupcount_z number of local workgroups to dispatch in the Z
     *                     dimension.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DispatchGPUCompute(SDL_GPUComputePass compute_pass, uint groupcount_x, uint groupcount_y, uint groupcount_z);

    /*
     * Dispatches compute work with parameters set from a buffer.
     *
     * The buffer layout should match the layout of
     * SDL_GPUIndirectDispatchCommand. You must not call this function before
     * binding a compute pipeline.
     *
     * A VERY IMPORTANT NOTE If you dispatch multiple times in a compute pass, and
     * the dispatches write to the same resource region as each other, there is no
     * guarantee of which order the writes will occur. If the write order matters,
     * you MUST end the compute pass and begin another one.
     *
     * \param compute_pass a compute pass handle.
     * \param buffer a buffer containing dispatch parameters.
     * \param offset the offset to start reading from the dispatch buffer.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DispatchGPUComputeIndirect(SDL_GPUComputePass compute_pass, SDL_GPUBuffer buffer, uint offset);

    /*
     * Ends the current compute pass.
     *
     * All bound compute state on the command buffer is unset. The compute pass
     * handle is now invalid.
     *
     * \param compute_pass a compute pass handle.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_EndGPUComputePass(SDL_GPUComputePass compute_pass);

    /*
     * Maps a transfer buffer into application address space.
     *
     * You must unmap the transfer buffer before encoding upload commands. The
     * memory is owned by the graphics driver - do NOT call SDL_free() on the
     * returned pointer.
     *
     * \param device a GPU context.
     * \param transfer_buffer a transfer buffer.
     * \param cycle if true, cycles the transfer buffer if it is already bound.
     * \returns the address of the mapped transfer buffer memory, or NULL on
     *          failure; call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void* SDL_MapGPUTransferBuffer(SDL_GPUDevice device, SDL_GPUTransferBuffer transfer_buffer, [MarshalAs(UnmanagedType.U1)] bool cycle);

    /*
     * Unmaps a previously mapped transfer buffer.
     *
     * \param device a GPU context.
     * \param transfer_buffer a previously mapped transfer buffer.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UnmapGPUTransferBuffer(SDL_GPUDevice device, SDL_GPUTransferBuffer transfer_buffer);

    /*
     * Begins a copy pass on a command buffer.
     *
     * All operations related to copying to or from buffers or textures take place
     * inside a copy pass. You must not begin another copy pass, or a render pass
     * or compute pass before ending the copy pass.
     *
     * \param command_buffer a command buffer.
     * \returns a copy pass handle.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_EndGPUCopyPass
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUCopyPass SDL_BeginGPUCopyPass(SDL_GPUCommandBuffer command_buffer);

    /*
     * Uploads data from a transfer buffer to a texture.
     *
     * The upload occurs on the GPU timeline. You may assume that the upload has
     * finished in subsequent commands.
     *
     * You must align the data in the transfer buffer to a multiple of the texel
     * size of the texture format.
     *
     * \param copy_pass a copy pass handle.
     * \param source the source transfer buffer with image layout information.
     * \param destination the destination texture region.
     * \param cycle if true, cycles the texture if the texture is bound, otherwise
     *              overwrites the data.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UploadToGPUTexture(SDL_GPUCopyPass copy_pass, SDL_GPUTextureTransferInfo* source, SDL_GPUTextureRegion* destination, [MarshalAs(UnmanagedType.U1)] bool cycle);

    /*
     * Uploads data from a transfer buffer to a buffer.
     *
     * The upload occurs on the GPU timeline. You may assume that the upload has
     * finished in subsequent commands.
     *
     * \param copy_pass a copy pass handle.
     * \param source the source transfer buffer with offset.
     * \param destination the destination buffer with offset and size.
     * \param cycle if true, cycles the buffer if it is already bound, otherwise
     *              overwrites the data.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UploadToGPUBuffer(SDL_GPUCopyPass copy_pass, SDL_GPUTransferBufferLocation* source, SDL_GPUBufferRegion* destination, [MarshalAs(UnmanagedType.U1)] bool cycle);

    /*
     * Performs a texture-to-texture copy.
     *
     * This copy occurs on the GPU timeline. You may assume the copy has finished
     * in subsequent commands.
     *
     * This function does not support copying between depth and color textures.
     * For those, copy the texture to a buffer and then to the destination
     * texture.
     *
     * \param copy_pass a copy pass handle.
     * \param source a source texture region.
     * \param destination a destination texture region.
     * \param w the width of the region to copy.
     * \param h the height of the region to copy.
     * \param d the depth of the region to copy.
     * \param cycle if true, cycles the destination texture if the destination
     *              texture is bound, otherwise overwrites the data.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_CopyGPUTextureToTexture(SDL_GPUCopyPass copy_pass, SDL_GPUTextureLocation* source, SDL_GPUTextureLocation* destination, uint w, uint h, uint d, [MarshalAs(UnmanagedType.U1)] bool cycle);

    /*
     * Performs a buffer-to-buffer copy.
     *
     * This copy occurs on the GPU timeline. You may assume the copy has finished
     * in subsequent commands.
     *
     * \param copy_pass a copy pass handle.
     * \param source the buffer and offset to copy from.
     * \param destination the buffer and offset to copy to.
     * \param size the length of the buffer to copy.
     * \param cycle if true, cycles the destination buffer if it is already bound,
     *              otherwise overwrites the data.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_CopyGPUBufferToBuffer(SDL_GPUCopyPass copy_pass, SDL_GPUBufferLocation* source, SDL_GPUBufferLocation* destination, uint size, [MarshalAs(UnmanagedType.U1)] bool cycle);

    /*
     * Copies data from a texture to a transfer buffer on the GPU timeline.
     *
     * This data is not guaranteed to be copied until the command buffer fence is
     * signaled.
     *
     * \param copy_pass a copy pass handle.
     * \param source the source texture region.
     * \param destination the destination transfer buffer with image layout
     *                    information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DownloadFromGPUTexture(SDL_GPUCopyPass copy_pass, SDL_GPUTextureRegion* source, SDL_GPUTextureTransferInfo* destination);

    /*
     * Copies data from a buffer to a transfer buffer on the GPU timeline.
     *
     * This data is not guaranteed to be copied until the command buffer fence is
     * signaled.
     *
     * \param copy_pass a copy pass handle.
     * \param source the source buffer with offset and size.
     * \param destination the destination transfer buffer with offset.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DownloadFromGPUBuffer(SDL_GPUCopyPass copy_pass, SDL_GPUBufferRegion* source, SDL_GPUTransferBufferLocation* destination);

    /*
     * Ends the current copy pass.
     *
     * \param copy_pass a copy pass handle.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_EndGPUCopyPass(SDL_GPUCopyPass copy_pass);

    /*
     * Generates mipmaps for the given texture.
     *
     * This function must not be called inside of any pass.
     *
     * \param command_buffer a command_buffer.
     * \param texture a texture with more than 1 mip level.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_GenerateMipmapsForGPUTexture(SDL_GPUCommandBuffer command_buffer, SDL_GPUTexture texture);

    /*
     * Blits from a source texture region to a destination texture region.
     *
     * This function must not be called inside of any pass.
     *
     * \param command_buffer a command buffer.
     * \param info the blit info struct containing the blit parameters.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_BlitGPUTexture(SDL_GPUCommandBuffer command_buffer, SDL_GPUBlitInfo* info);

    /*
     * Determines whether a swapchain composition is supported by the window.
     *
     * The window must be claimed before calling this function.
     *
     * \param device a GPU context.
     * \param window an SDL_Window.
     * \param swapchain_composition the swapchain composition to check.
     * \returns true if supported, false if unsupported.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_ClaimWindowForGPUDevice
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_WindowSupportsGPUSwapchainComposition(SDL_GPUDevice device, SDL_Window window, SDL_GPUSwapchainComposition swapchain_composition);

    /*
     * Determines whether a presentation mode is supported by the window.
     *
     * The window must be claimed before calling this function.
     *
     * \param device a GPU context.
     * \param window an SDL_Window.
     * \param present_mode the presentation mode to check.
     * \returns true if supported, false if unsupported.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_ClaimWindowForGPUDevice
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_WindowSupportsGPUPresentMode(SDL_GPUDevice device, SDL_Window window, SDL_GPUPresentMode present_mode);

    /*
     * Claims a window, creating a swapchain structure for it.
     *
     * This must be called before SDL_AcquireGPUSwapchainTexture is called using
     * the window. You should only call this function from the thread that created
     * the window.
     *
     * The swapchain will be created with SDL_GPU_SWAPCHAINCOMPOSITION_SDR and
     * SDL_GPU_PRESENTMODE_VSYNC. If you want to have different swapchain
     * parameters, you must call SDL_SetGPUSwapchainParameters after claiming the
     * window.
     *
     * \param device a GPU context.
     * \param window an SDL_Window.
     * \returns true on success, or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety This function should only be called from the thread that
     *               created the window.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_WaitAndAcquireGPUSwapchainTexture
     * \sa SDL_ReleaseWindowFromGPUDevice
     * \sa SDL_WindowSupportsGPUPresentMode
     * \sa SDL_WindowSupportsGPUSwapchainComposition
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_ClaimWindowForGPUDevice(SDL_GPUDevice device, SDL_Window window);

    /*
     * Unclaims a window, destroying its swapchain structure.
     *
     * \param device a GPU context.
     * \param window an SDL_Window that has been claimed.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_ClaimWindowForGPUDevice
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ReleaseWindowFromGPUDevice(SDL_GPUDevice device, SDL_Window window);

    /*
     * Changes the swapchain parameters for the given claimed window.
     *
     * This function will fail if the requested present mode or swapchain
     * composition are unsupported by the device. Check if the parameters are
     * supported via SDL_WindowSupportsGPUPresentMode /
     * SDL_WindowSupportsGPUSwapchainComposition prior to calling this function.
     *
     * SDL_GPU_PRESENTMODE_VSYNC with SDL_GPU_SWAPCHAINCOMPOSITION_SDR is always
     * supported.
     *
     * \param device a GPU context.
     * \param window an SDL_Window that has been claimed.
     * \param swapchain_composition the desired composition of the swapchain.
     * \param present_mode the desired present mode for the swapchain.
     * \returns true if successful, false on error; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_WindowSupportsGPUPresentMode
     * \sa SDL_WindowSupportsGPUSwapchainComposition
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetGPUSwapchainParameters(SDL_GPUDevice device, SDL_Window window, SDL_GPUSwapchainComposition swapchain_composition, SDL_GPUPresentMode present_mode);

    /*
     * Configures the maximum allowed number of frames in flight.
     *
     * The default value when the device is created is 2. This means that after
     * you have submitted 2 frames for presentation, if the GPU has not finished
     * working on the first frame, SDL_AcquireGPUSwapchainTexture() will fill the
     * swapchain texture pointer with NULL, and
     * SDL_WaitAndAcquireGPUSwapchainTexture() will block.
     *
     * Higher values increase throughput at the expense of visual latency. Lower
     * values decrease visual latency at the expense of throughput.
     *
     * Note that calling this function will stall and flush the command queue to
     * prevent synchronization issues.
     *
     * The minimum value of allowed frames in flight is 1, and the maximum is 3.
     *
     * \param device a GPU context.
     * \param allowed_frames_in_flight the maximum number of frames that can be
     *                                 pending on the GPU.
     * \returns true if successful, false on error; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetGPUAllowedFramesInFlight(SDL_GPUDevice device, uint allowed_frames_in_flight);

    /*
     * Obtains the texture format of the swapchain for the given window.
     *
     * Note that this format can change if the swapchain parameters change.
     *
     * \param device a GPU context.
     * \param window an SDL_Window that has been claimed.
     * \returns the texture format of the swapchain.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUTextureFormat SDL_GetGPUSwapchainTextureFormat(SDL_GPUDevice device, SDL_Window window);

    /*
     * Acquire a texture to use in presentation.
     *
     * When a swapchain texture is acquired on a command buffer, it will
     * automatically be submitted for presentation when the command buffer is
     * submitted. The swapchain texture should only be referenced by the command
     * buffer used to acquire it.
     *
     * This function will fill the swapchain texture handle with NULL if too many
     * frames are in flight. This is not an error. This NULL pointer should not be
     * passed back into SDL. Instead, it should be considered as an indication to
     * wait until the swapchain is available.
     *
     * If you use this function, it is possible to create a situation where many
     * command buffers are allocated while the rendering context waits for the GPU
     * to catch up, which will cause memory usage to grow. You should use
     * SDL_WaitAndAcquireGPUSwapchainTexture() unless you know what you are doing
     * with timing.
     *
     * The swapchain texture is managed by the implementation and must not be
     * freed by the user. You MUST NOT call this function from any thread other
     * than the one that created the window.
     *
     * \param command_buffer a command buffer.
     * \param window a window that has been claimed.
     * \param swapchain_texture a pointer filled in with a swapchain texture
     *                          handle.
     * \param swapchain_texture_width a pointer filled in with the swapchain
     *                                texture width, may be NULL.
     * \param swapchain_texture_height a pointer filled in with the swapchain
     *                                 texture height, may be NULL.
     * \returns true on success, false on error; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety This function should only be called from the thread that
     *               created the window.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_ClaimWindowForGPUDevice
     * \sa SDL_SubmitGPUCommandBuffer
     * \sa SDL_SubmitGPUCommandBufferAndAcquireFence
     * \sa SDL_CancelGPUCommandBuffer
     * \sa SDL_GetWindowSizeInPixels
     * \sa SDL_WaitForGPUSwapchain
     * \sa SDL_WaitAndAcquireGPUSwapchainTexture
     * \sa SDL_SetGPUAllowedFramesInFlight
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_AcquireGPUSwapchainTexture(SDL_GPUCommandBuffer command_buffer, SDL_Window window, SDL_GPUTexture* swapchain_texture, uint* swapchain_texture_width, uint* swapchain_texture_height);

    /*
     * Blocks the thread until a swapchain texture is available to be acquired.
     *
     * \param device a GPU context.
     * \param window a window that has been claimed.
     * \returns true on success, false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety This function should only be called from the thread that
     *               created the window.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AcquireGPUSwapchainTexture
     * \sa SDL_WaitAndAcquireGPUSwapchainTexture
     * \sa SDL_SetGPUAllowedFramesInFlight
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_WaitForGPUSwapchain(SDL_GPUDevice device, SDL_Window window);

    /*
     * Blocks the thread until a swapchain texture is available to be acquired,
     * and then acquires it.
     *
     * When a swapchain texture is acquired on a command buffer, it will
     * automatically be submitted for presentation when the command buffer is
     * submitted. The swapchain texture should only be referenced by the command
     * buffer used to acquire it. It is an error to call
     * SDL_CancelGPUCommandBuffer() after a swapchain texture is acquired.
     *
     * This function can fill the swapchain texture handle with NULL in certain
     * cases, for example if the window is minimized. This is not an error. You
     * should always make sure to check whether the pointer is NULL before
     * actually using it.
     *
     * The swapchain texture is managed by the implementation and must not be
     * freed by the user. You MUST NOT call this function from any thread other
     * than the one that created the window.
     *
     * The swapchain texture is write-only and cannot be used as a sampler or for
     * another reading operation.
     *
     * \param command_buffer a command buffer.
     * \param window a window that has been claimed.
     * \param swapchain_texture a pointer filled in with a swapchain texture
     *                          handle.
     * \param swapchain_texture_width a pointer filled in with the swapchain
     *                                texture width, may be NULL.
     * \param swapchain_texture_height a pointer filled in with the swapchain
     *                                 texture height, may be NULL.
     * \returns true on success, false on error; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety This function should only be called from the thread that
     *               created the window.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SubmitGPUCommandBuffer
     * \sa SDL_SubmitGPUCommandBufferAndAcquireFence
     * \sa SDL_AcquireGPUSwapchainTexture
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_WaitAndAcquireGPUSwapchainTexture(SDL_GPUCommandBuffer command_buffer, SDL_Window window, SDL_GPUTexture* swapchain_texture, uint* swapchain_texture_width, uint* swapchain_texture_height);

    /*
     * Submits a command buffer so its commands can be processed on the GPU.
     *
     * It is invalid to use the command buffer after this is called.
     *
     * This must be called from the thread the command buffer was acquired on.
     *
     * All commands in the submission are guaranteed to begin executing before any
     * command in a subsequent submission begins executing.
     *
     * \param command_buffer a command buffer.
     * \returns true on success, false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AcquireGPUCommandBuffer
     * \sa SDL_WaitAndAcquireGPUSwapchainTexture
     * \sa SDL_AcquireGPUSwapchainTexture
     * \sa SDL_SubmitGPUCommandBufferAndAcquireFence
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SubmitGPUCommandBuffer(SDL_GPUCommandBuffer command_buffer);

    /*
     * Submits a command buffer so its commands can be processed on the GPU, and
     * acquires a fence associated with the command buffer.
     *
     * You must release this fence when it is no longer needed or it will cause a
     * leak. It is invalid to use the command buffer after this is called.
     *
     * This must be called from the thread the command buffer was acquired on.
     *
     * All commands in the submission are guaranteed to begin executing before any
     * command in a subsequent submission begins executing.
     *
     * \param command_buffer a command buffer.
     * \returns a fence associated with the command buffer, or NULL on failure;
     *          call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AcquireGPUCommandBuffer
     * \sa SDL_WaitAndAcquireGPUSwapchainTexture
     * \sa SDL_AcquireGPUSwapchainTexture
     * \sa SDL_SubmitGPUCommandBuffer
     * \sa SDL_ReleaseGPUFence
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUFence SDL_SubmitGPUCommandBufferAndAcquireFence(SDL_GPUCommandBuffer command_buffer);

    /*
     * Cancels a command buffer.
     *
     * None of the enqueued commands are executed.
     *
     * It is an error to call this function after a swapchain texture has been
     * acquired.
     *
     * This must be called from the thread the command buffer was acquired on.
     *
     * You must not reference the command buffer after calling this function.
     *
     * \param command_buffer a command buffer.
     * \returns true on success, false on error; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_WaitAndAcquireGPUSwapchainTexture
     * \sa SDL_AcquireGPUCommandBuffer
     * \sa SDL_AcquireGPUSwapchainTexture
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_CancelGPUCommandBuffer(SDL_GPUCommandBuffer command_buffer);

    /*
     * Blocks the thread until the GPU is completely idle.
     *
     * \param device a GPU context.
     * \returns true on success, false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_WaitForGPUFences
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_WaitForGPUIdle(SDL_GPUDevice device);

    /*
     * Blocks the thread until the given fences are signaled.
     *
     * \param device a GPU context.
     * \param wait_all if 0, wait for any fence to be signaled, if 1, wait for all
     *                 fences to be signaled.
     * \param fences an array of fences to wait on.
     * \param num_fences the number of fences in the fences array.
     * \returns true on success, false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SubmitGPUCommandBufferAndAcquireFence
     * \sa SDL_WaitForGPUIdle
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_WaitForGPUFences(SDL_GPUDevice device, [MarshalAs(UnmanagedType.U1)] bool wait_all, SDL_GPUFence* fences, uint num_fences);

    /*
     * Checks the status of a fence.
     *
     * \param device a GPU context.
     * \param fence a fence.
     * \returns true if the fence is signaled, false if it is not.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SubmitGPUCommandBufferAndAcquireFence
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_QueryGPUFence(SDL_GPUDevice device, SDL_GPUFence fence);

    /*
     * Releases a fence obtained from SDL_SubmitGPUCommandBufferAndAcquireFence.
     *
     * You must not reference the fence after calling this function.
     *
     * \param device a GPU context.
     * \param fence a fence.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SubmitGPUCommandBufferAndAcquireFence
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ReleaseGPUFence(SDL_GPUDevice device, SDL_GPUFence fence);

    /*
     * Obtains the texel block size for a texture format.
     *
     * \param format the texture format you want to know the texel size of.
     * \returns the texel block size of the texture format.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_UploadToGPUTexture
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial uint SDL_GPUTextureFormatTexelBlockSize(SDL_GPUTextureFormat format);

    /*
     * Determines whether a texture format is supported for a given type and
     * usage.
     *
     * \param device a GPU context.
     * \param format the texture format to check.
     * \param type the type of texture (2D, 3D, Cube).
     * \param usage a bitmask of all usage scenarios to check.
     * \returns whether the texture format is supported for this type and usage.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GPUTextureSupportsFormat(SDL_GPUDevice device, SDL_GPUTextureFormat format, SDL_GPUTextureType type, SDL_GPUTextureUsageFlags usage);

    /*
     * Determines if a sample count for a texture format is supported.
     *
     * \param device a GPU context.
     * \param format the texture format to check.
     * \param sample_count the sample count to check.
     * \returns whether the sample count is supported for this texture format.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GPUTextureSupportsSampleCount(SDL_GPUDevice device, SDL_GPUTextureFormat format, SDL_GPUSampleCount sample_count);

    /*
     * Calculate the size in bytes of a texture format with dimensions.
     *
     * \param format a texture format.
     * \param width width in pixels.
     * \param height height in pixels.
     * \param depth_or_layer_count depth for 3D textures or layer count otherwise.
     * \returns the size of a texture with this format and dimensions.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial uint SDL_CalculateGPUTextureFormatSize(SDL_GPUTextureFormat format, uint width, uint height, uint depth_or_layer_count);

    /*
     * Get the SDL pixel format corresponding to a GPU texture format.
     *
     * \param format a texture format.
     * \returns the corresponding pixel format, or SDL_PIXELFORMAT_UNKNOWN if
     *          there is no corresponding pixel format.
     *
     * \since This function is available since SDL 3.4.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PixelFormat SDL_GetPixelFormatFromGPUTextureFormat(SDL_GPUTextureFormat format);

    /*
     * Get the GPU texture format corresponding to an SDL pixel format.
     *
     * \param format a pixel format.
     * \returns the corresponding GPU texture format, or
     *          SDL_GPU_TEXTUREFORMAT_INVALID if there is no corresponding GPU
     *          texture format.
     *
     * \since This function is available since SDL 3.4.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GPUTextureFormat SDL_GetGPUTextureFormatFromPixelFormat(SDL_PixelFormat format);

    /*
     * Call this to suspend GPU operation on Xbox when you receive the
     * SDL_EVENT_DID_ENTER_BACKGROUND event.
     *
     * Do NOT call any SDL_GPU functions after calling this function! This must
     * also be called before calling SDL_GDKSuspendComplete.
     *
     * \param device a GPU context.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AddEventWatch
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_GDKSuspendGPU(SDL_GPUDevice device);

    /*
     * Call this to resume GPU operation on Xbox when you receive the
     * SDL_EVENT_WILL_ENTER_FOREGROUND event.
     *
     * When resuming, this function MUST be called before calling any other
     * SDL_GPU functions.
     *
     * \param device a GPU context.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AddEventWatch
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_GDKResumeGPU(SDL_GPUDevice device);
}
