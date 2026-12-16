// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// VG box-shadow fragment shader (the BoxShadow draw mode): a Gaussian-blurred rounded rectangle.
// The context emits four quadrant quads whose texcoord carries the rounded-box SDF operand
// q = |p - c| - (halfSize - r) in BLUR-SIGMA units (linear within a quadrant, so it interpolates
// exactly) and whose coverage carries the corner radius r / sigma (negative = INSET). The
// distance d = length(max(q, 0)) + min(max(q.x, q.y), 0) - r is the signed distance to the
// rounded box in sigma units; the shadow's alpha is the Gaussian integral across that edge,
// 1 - Phi(d), via an erf approximation (Abramowitz-Stegun 7.1.26, |error| < 1.5e-7); an inset
// shadow is confined to the rounded box's own coverage. No texture.
// Shares VGUniforms (b0) with vg.vs. Resolved via ShaderSystem::GetVariant("vg_shadow", Fragment).
#include "vg_shading.hlsli"
cbuffer VGUniforms : register(b0) { float4x4 Projection; float DistanceFieldPixelRange; float DistanceFieldAtlasWidth; float DistanceFieldAtlasHeight; float BlendSpace; };
// vg.vs passes the vertex through unchanged; this pipeline's vertices (VGVertex::BoxShadow) carry
// the SDF operand q in the texcoord slot and the signed corner radius (r / sigma, negative for an
// inset shadow) in the coverage slot, so the inputs are named for those.
struct PSInput { float4 Position:SV_Position; float2 ShadowOperand:TEXCOORD0; float4 Color:COLOR0; float SignedCornerRadius:COVERAGE; };
float4 main(PSInput input) : SV_Target {
    return ShadeShadow(input.ShadowOperand, ddx(input.ShadowOperand), ddy(input.ShadowOperand),
                       input.SignedCornerRadius, input.Color);
}
