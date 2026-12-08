using System;
using System.Collections.Generic;

namespace Diligent.Render.Tests;

/// A minimal EXTERNAL renderer: it claims Opaque and draws nothing.
///
/// Exists so a test can register something other than the mesh renderer FIRST, which is what
/// gives that renderer dispatch id nought and breaks any code reading the id as a type.
internal sealed class InertOpaqueRenderer : Renderer
{
    private static readonly ushort[] Categories = [RenderCategories.Opaque];

    public override ReadOnlySpan<ushort> SupportedCategories => Categories;

    public override void Resolve(RenderRecordContext context, ReadOnlySpan<DrawItem> items,
        List<ResolvedDraw> outDraws)
    {
    }
}
