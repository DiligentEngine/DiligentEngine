using System;
using System.Collections.Generic;
using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullBindGroupLayout : IBindGroupLayout
{
    private readonly List<BindGroupLayoutEntry> m_entries = [];

    public NullBindGroupLayout(ReadOnlySpan<BindGroupLayoutEntry> entries = default) =>
        m_entries.AddRange(entries);

    /// What it was made with, so a device's LayoutEntries answers as a GPU backend's does.
    public ReadOnlySpan<BindGroupLayoutEntry> Entries =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_entries);
}
