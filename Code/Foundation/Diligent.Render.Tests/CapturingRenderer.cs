using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Render.Tests;

/// A renderer that records the CONTEXT it was handed rather than drawing anything.
///
/// It resolves no draws at all, so a frame it takes part in produces no commands: what it is
/// for is asserting what the driver told a renderer, which is otherwise invisible from
/// outside.
internal sealed class CapturingRenderer : Renderer
{
    private static readonly ushort[] Categories = [RenderCategories.Opaque];

    public bool SawColorPass { get; private set; }

    public bool SawDepthPass { get; private set; }

    public Float4x4 ColorViewMatrix { get; private set; } = Float4x4.Identity();

    public Float4x4 DepthViewMatrix { get; private set; } = Float4x4.Identity();

    public Float4x4 ColorViewProj { get; private set; } = Float4x4.Identity();

    public Float4x4 DepthViewProj { get; private set; } = Float4x4.Identity();

    public bool DepthFilledInstanceCache { get; set; }

    public byte ColorSampleCount { get; private set; }

    /// What the frame said the shadow passes draw this frame, for the rings' sizing.
    public uint ShadowCasterDraws { get; private set; }

    public override ReadOnlySpan<ushort> SupportedCategories => Categories;

    public override void SetShadowCasterDraws(uint draws) => ShadowCasterDraws = draws;

    public override void Resolve(RenderRecordContext context, ReadOnlySpan<DrawItem> items,
        List<ResolvedDraw> outDraws)
    {
        SawColorPass = true;
        ColorViewMatrix = context.ViewMatrix;
        ColorViewProj = context.ViewProj;
        ColorSampleCount = context.SampleCount;
    }

    public override void ResolveDepthOnly(RenderRecordContext context,
        ReadOnlySpan<DrawItem> items, List<ResolvedDraw> outDraws)
    {
        SawDepthPass = true;
        DepthViewMatrix = context.ViewMatrix;
        DepthViewProj = context.ViewProj;
        DepthFilledInstanceCache = context.FillInstanceCache;
    }
}
