namespace Diligent.RHI;

/// One slot of a bind group layout.
public struct BindGroupLayoutEntry
{
    public uint Binding = 0;
    public ShaderStage Visibility = ShaderStage.None;
    public BindingType Type = BindingType.UniformBuffer;
    public TextureViewDimension TextureDimension = TextureViewDimension.Texture2D;
    public TextureSampleType TextureSampleType = TextureSampleType.Float;

    /// WebGPU only: marks a Sampler slot as binding nearest only samplers, which is REQUIRED when
    /// the texture it pairs with is UnfilterableFloat, such as depth read as data. Vulkan and DX12
    /// have no such distinction and ignore it.
    public bool SamplerNonFiltering = false;

    public bool TextureMultisampled = false;
    public TextureFormat StorageTextureFormat = TextureFormat.Undefined;
    public bool HasDynamicOffset = false;

    /// The HLSL element size when the shader declares a structured buffer. See the StorageBuffer
    /// factory: this is required on DX12 and ignored on Vulkan.
    public uint StorageBufferStride = 0;

    /// How many descriptors this slot holds. One for an ordinary binding.
    public uint Count = 1;

    public string? Label = null;

    public BindGroupLayoutEntry()
    {
    }

    public static BindGroupLayoutEntry UniformBuffer(uint binding, ShaderStage visibility)
    {
        BindGroupLayoutEntry e = new BindGroupLayoutEntry();
        e.Binding = binding;
        e.Visibility = visibility;
        e.Type = BindingType.UniformBuffer;
        return e;
    }

    public static BindGroupLayoutEntry SampledTexture(uint binding, ShaderStage visibility,
        TextureViewDimension dimension = TextureViewDimension.Texture2D)
    {
        BindGroupLayoutEntry e = new BindGroupLayoutEntry();
        e.Binding = binding;
        e.Visibility = visibility;
        e.Type = BindingType.SampledTexture;
        e.TextureDimension = dimension;
        return e;
    }

    public static BindGroupLayoutEntry Sampler(uint binding, ShaderStage visibility)
    {
        BindGroupLayoutEntry e = new BindGroupLayoutEntry();
        e.Binding = binding;
        e.Visibility = visibility;
        e.Type = BindingType.Sampler;
        return e;
    }

    /// A storage buffer slot.
    ///
    /// stride is the HLSL element size when the shader declares a structured buffer, and it is
    /// REQUIRED on DX12: the descriptor is built structured with a stride, or raw with zero for a
    /// byte address buffer, and binding a raw descriptor to a structured shader is undefined
    /// behaviour there, reading garbage. Vulkan ignores it, its storage buffers being
    /// unstructured.
    public static BindGroupLayoutEntry StorageBuffer(uint binding, ShaderStage visibility,
        bool readOnly = false, uint stride = 0)
    {
        BindGroupLayoutEntry e = new BindGroupLayoutEntry();
        e.Binding = binding;
        e.Visibility = visibility;
        e.Type = readOnly ? BindingType.StorageBufferReadOnly : BindingType.StorageBufferReadWrite;
        e.StorageBufferStride = stride;
        return e;
    }
}
