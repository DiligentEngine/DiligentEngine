namespace Diligent.RHI;

using System;

public struct BindGroupLayoutDesc
{
    public ReadOnlyMemory<BindGroupLayoutEntry> Entries = default;
    public string? Label = null;

    public BindGroupLayoutDesc()
    {
    }
}
