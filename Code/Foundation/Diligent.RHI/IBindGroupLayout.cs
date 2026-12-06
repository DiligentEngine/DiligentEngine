using System;

namespace Diligent.RHI;

/// The SHAPE of a bind group: which slots exist, of what type, visible to which stages.
///
/// Separate from the group itself because a layout is shared by every pipeline and group that
/// agrees on the shape, and building one is the expensive half.
public interface IBindGroupLayout
{
    ReadOnlySpan<BindGroupLayoutEntry> Entries { get; }
}
