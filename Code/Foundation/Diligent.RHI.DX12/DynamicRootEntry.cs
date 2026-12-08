using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// A binding that is bound as a ROOT DESCRIPTOR rather than through a table.
///
/// Dynamic offsets are the reason this exists: a root descriptor's address is set per draw, so
/// changing the offset costs a root parameter write instead of rewriting a descriptor table.
/// The encoder needs to know which root parameter to write, hence the index recorded here.
internal struct DynamicRootEntry
{
    public uint GroupIndex;

    public uint DynamicIndex;

    /// Negative until the layout assigns one, which is what tells the encoder there is no root
    /// parameter to write.
    public int RootParamIndex = -1;

    public D3D12_ROOT_PARAMETER_TYPE ParamType =
        D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_CBV;

    /// Explicit, so `new` runs the two field initialisers above. `default` does not, and would
    /// give RootParamIndex 0, which names a real root parameter.
    public DynamicRootEntry()
    {
    }
}
