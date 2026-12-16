// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// VG layer composite fragment shader (the Layer draw mode, VGContext::PopLayer): samples the
// offscreen target a layer was drawn into, which already holds PREMULTIPLIED colour in the
// canvas's own blend space (an Encoded canvas's layer is a UNORM target, so its samples are
// encoded values, never decoded), and scales it by the quad's alpha, the layer's opacity, and its colour by the quad's (a picture baked
// white, an atlas's icon, takes its tint; a layer's quad is white). No
// premultiply and no re-encode, unlike vg.ps. The layer's colour filters ride the effect slot
// (VGVertex::LayerComposite), which the vertex stage passes through untouched, as offsets from no
// filter: SaturationBrightnessOffset = (1 - saturation, brightness - 1), zeros for a plain layer.
// Saturation mixes towards the colour's luma (Rec. 709 weights, as CSS's grayscale() and
// saturate() use), brightness scales it; both are linear in the colour, so they apply to the
// premultiplied sample as they would to its colour. Shares VGUniforms (b0) and the vertex stage
// with vg.vs. Resolved via ShaderSystem::GetVariant("vg_layer", Fragment).
#include "vg_shading.hlsli"
cbuffer VGUniforms : register(b0) { float4x4 Projection; float DistanceFieldPixelRange; float DistanceFieldAtlasWidth; float DistanceFieldAtlasHeight; float BlendSpace; };
struct PSInput { float4 Position:SV_Position; float2 TexCoord:TEXCOORD0; float4 Color:COLOR0; float Coverage:COVERAGE; float2 SaturationBrightnessOffset:EFFECT; };
Texture2D VGTexture : register(t0);
SamplerState VGSampler : register(s0);
float4 main(PSInput input) : SV_Target {
    return ShadePremultiplied(VGTexture.Sample(VGSampler, input.TexCoord), input.Color, input.Coverage,
                              input.SaturationBrightnessOffset);
}
