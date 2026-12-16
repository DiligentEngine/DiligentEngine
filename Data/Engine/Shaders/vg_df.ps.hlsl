// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// VG distance-field (MSDF) text fragment shader. Decodes a median-of-3 signed distance from the
// atlas and antialiases in SCREEN space (pxRange scaled by fwidth of the texcoord), so text stays
// crisp at any scale. Shares VGUniforms (b0) for the DF metadata; pairs with vg.vs. Resolved via
// ShaderSystem::GetVariant("vg_df", Fragment). fwidth is called unconditionally (uniformity-safe
// for the WGSL/naga+tint cook).
// A text effect pass (VGContext::SetTextEffects: an outline, a glow, a soft shadow) carries EdgeShiftRamp:
// x moves the edge outward and y widens it into a ramp, both in field units (0.5 is the edge); it
// reads the true distance in alpha (MTSDF), whose contours round the corners past the edge.
#include "vg_shading.hlsli"
cbuffer VGUniforms : register(b0) { float4x4 Projection; float DistanceFieldPixelRange; float DistanceFieldAtlasWidth; float DistanceFieldAtlasHeight; float BlendSpace; };
// The effect slot (VGVertex::Glyph) is this pipeline's edge shift (x) and ramp width (y).
struct PSInput { float4 Position:SV_Position; float2 TexCoord:TEXCOORD0; float4 Color:COLOR0; float Coverage:COVERAGE; float2 EdgeShiftRamp:EFFECT; };
Texture2D VGTexture : register(t0);
SamplerState VGSampler : register(s0);
float4 main(PSInput input) : SV_Target {
    float2 unitRange = float2(DistanceFieldPixelRange, DistanceFieldPixelRange) / float2(DistanceFieldAtlasWidth, DistanceFieldAtlasHeight);
    return ShadeDistanceField(VGTexture.Sample(VGSampler, input.TexCoord), input.Color, input.Coverage,
                              input.EdgeShiftRamp, unitRange, fwidth(input.TexCoord));
}
