using System;

namespace Diligent.RHI;

public struct BindGroupDesc
{
    public BindGroupLayoutHandle Layout = BindGroupLayoutHandle.Invalid;
    public ReadOnlyMemory<BindGroupEntry> Entries = default;
    public string? Label = null;

    public BindGroupDesc()
    {
    }
}
