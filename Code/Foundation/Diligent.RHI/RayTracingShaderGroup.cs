namespace Diligent.RHI;

/// One entry of a ray tracing pipeline's shader table.
///
/// The indices refer to the pipeline's Stages. An unused slot is left at UnusedShader rather than
/// zero, since zero is a legitimate index.
public struct RayTracingShaderGroup
{
    /// What an unset shader index reads as.
    public const uint UnusedShader = uint.MaxValue;

    public RayTracingShaderGroupType Type = RayTracingShaderGroupType.General;
    public uint GeneralShaderIndex = UnusedShader;
    public uint ClosestHitShaderIndex = UnusedShader;
    public uint AnyHitShaderIndex = UnusedShader;
    public uint IntersectionShaderIndex = UnusedShader;

    public RayTracingShaderGroup()
    {
    }
}
