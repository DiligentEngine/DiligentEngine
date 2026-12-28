// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// Bends the lit image by the view's offset image: each pixel shows the picture at its own
// position plus its offset, in the image's texture coordinates. A pixel whose offset lands on
// something nearer the camera than what the pixel itself shows keeps its own colour, so an
// object in front of a distortion is not smeared into it.
#include "push_constant.hlsli"
Texture2D<float4> SceneTex   : register(t0, space0);
Texture2D<float4> OffsetTex  : register(t1, space0);
Texture2D         DepthTex   : register(t2, space0);
SamplerState      LinearSamp : register(s0, space0);
SamplerState      PointSamp  : register(s1, space0);
// The view's rectangle of the images, in texture coordinates, which a bent sample stays inside.
struct DistortionApplyPush { float2 ViewportMin; float2 ViewportMax; };
PUSH_CONSTANT(DistortionApplyPush, pc, space1);
float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float2 offset = OffsetTex.SampleLevel(PointSamp, uv, 0).xy;
    float2 bent   = clamp(uv + offset, pc.ViewportMin, pc.ViewportMax);
    // Reverse Z: a larger depth is nearer the camera.
    float here  = DepthTex.SampleLevel(PointSamp, uv, 0).r;
    float there = DepthTex.SampleLevel(PointSamp, bent, 0).r;
    float2 from = (there > here) ? uv : bent;
    return SceneTex.SampleLevel(LinearSamp, from, 0);
}
