namespace Diligent.Render;

using Diligent.Core;
using Diligent.RHI;

/// The record callback a pick pass runs: `viewProj` is the CROPPED world to clip, `rect` the
/// request, whose size is the target's; `viewContext` is what DeclarePasses was handed.
public delegate void PickRecordDelegate(IRenderPassEncoder pass, Float4x4 viewProj, PickRect rect,
    object? viewContext);
