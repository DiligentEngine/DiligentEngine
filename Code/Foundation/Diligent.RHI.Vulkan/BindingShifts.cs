namespace Diligent.RHI.Vulkan;

/// How HLSL register spaces map onto Vulkan descriptor bindings.
///
/// HLSL has four register CLASSES that each count from zero, so `b0`, `t0`, `u0` and `s0`
/// are four different registers. Vulkan has ONE binding number space per descriptor set,
/// so the classes must be pushed apart or they collide. DXC does that with its shift flags
/// when it compiles the shader, and the layout built here has to apply exactly the same
/// shifts or the two disagree about where a resource lives.
public struct BindingShifts
{
    /// Constant buffers, the HLSL `b` registers.
    public uint CbvShift;

    /// Shader resource views, the `t` registers.
    public uint SrvShift;

    /// Unordered access views, the `u` registers.
    public uint UavShift;

    /// Samplers, the `s` registers.
    public uint SamplerShift;

    public BindingShifts(uint cbv, uint srv, uint uav, uint sampler)
    {
        CbvShift = cbv;
        SrvShift = srv;
        UavShift = uav;
        SamplerShift = sampler;
    }

    /// The engine wide layout.
    ///
    /// Spaced a hundred apart rather than by something larger because the same numbers are
    /// used for WebGPU, whose maxBindingsPerBindGroup is a thousand. Vulkan does not
    /// constrain binding indices at all, so keeping to the compact table costs nothing here
    /// and lets one shader compilation serve both.
    public static BindingShifts Standard => new BindingShifts(0, 100, 200, 300);

    /// The Vulkan binding for an HLSL register of this type.
    ///
    /// The Beef's switch was exhaustive and needed no default. C# requires an arm for a value
    /// outside the enumeration, and Raptor says what it is: the binding unshifted.
    public uint Apply(BindingType type, uint binding) => type switch
    {
        BindingType.UniformBuffer => binding + CbvShift,

        // A read only StructuredBuffer is an SRV in HLSL, a `t` register, so it takes the
        // SRV shift. An RWStructuredBuffer is a `u` register and takes the UAV shift
        // below. DXC shifts the SPIR-V binding by class, so the layout must classify it
        // the same way or the two point at different bindings.
        BindingType.SampledTexture or BindingType.BindlessTextures
            or BindingType.AccelerationStructure
            or BindingType.StorageBufferReadOnly => binding + SrvShift,

        BindingType.StorageTextureReadOnly or BindingType.StorageTextureReadWrite
            or BindingType.BindlessStorageTextures or BindingType.StorageBufferReadWrite
            or BindingType.BindlessStorageBuffers => binding + UavShift,

        BindingType.Sampler or BindingType.ComparisonSampler
            or BindingType.BindlessSamplers => binding + SamplerShift,

        _ => binding,
    };
}
