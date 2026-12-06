using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullBindGroup : IBindGroup
{
    private readonly List<BindGroupEntry> m_entries = [];

    /// The layout it was made against, by handle.
    public BindGroupLayoutHandle LayoutHandle;

    public IBindGroupLayout Layout => null!;

    /// The entries the group was created with, so a test can see what a caller bound.
    public ReadOnlySpan<BindGroupEntry> Entries => CollectionsMarshal.AsSpan(m_entries);

    public void UpdateBindless(ReadOnlySpan<BindlessUpdateEntry> entries)
    {
    }

    public void Initialize(ReadOnlySpan<BindGroupEntry> entries,
        BindGroupLayoutHandle layout = default)
    {
        LayoutHandle = layout;
        m_entries.AddRange(entries);
    }
}
