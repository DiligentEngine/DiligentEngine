namespace Diligent.RHI.DX12;

/// One binding of a layout, resolved to WHERE it sits in a descriptor table.
///
/// D3D12 binds tables of contiguous descriptors rather than individual resources, so a layout
/// has to decide each binding's offset within its table up front. Samplers are counted
/// separately because they live in their own heap and their own table.
///
/// No explicit constructor, unlike DynamicRootEntry: every field's default IS its zero, the
/// Beef's `Type = .UniformBuffer` being that enumeration's first member, so `new` and `default`
/// agree here and there is nothing for one to run.
internal struct DxBindingRangeInfo
{
    public uint Binding;

    public BindingType Type;

    public uint Count;

    /// Offset within this group's table, in descriptors.
    public uint HeapOffset;

    public bool IsSampler;

    public bool HasDynamicOffset;

    public uint StorageBufferStride;
}
