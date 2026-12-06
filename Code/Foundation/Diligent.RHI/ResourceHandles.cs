namespace Diligent.RHI;

// The handles that name a device's resources: a slot and a generation, stale once the resource is
// destroyed, and failing on another device. The tags make each kind a type of its own.
//
// The Beef wrote `typealias BufferHandle = Handle<BufferTag>`; the C# counterpart is a using
// alias, and it is global so that every file of the binding and every consumer inside this
// assembly sees it. A consumer outside sees Handle<BufferTag>, which is the same type.

public struct BufferTag
{
}

public struct TextureTag
{
}

public struct TextureViewTag
{
}

public struct SamplerTag
{
}

public struct ShaderModuleTag
{
}

public struct BindGroupLayoutTag
{
}

public struct BindGroupTag
{
}

public struct PipelineLayoutTag
{
}

public struct PipelineCacheTag
{
}

public struct RenderPipelineTag
{
}

public struct ComputePipelineTag
{
}

public struct MeshPipelineTag
{
}

public struct QuerySetTag
{
}

public struct AccelStructTag
{
}

public struct RayTracingPipelineTag
{
}
