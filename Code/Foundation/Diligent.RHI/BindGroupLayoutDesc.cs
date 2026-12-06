using System;

namespace Diligent.RHI;

public struct BindGroupLayoutDesc
{
    public ReadOnlyMemory<BindGroupLayoutEntry> Entries = default;
    public string? Label = null;

    public BindGroupLayoutDesc()
    {
    }
}
