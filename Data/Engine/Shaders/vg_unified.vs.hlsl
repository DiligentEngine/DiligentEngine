// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// VG unified vertex shader: vg.vs, with a second vertex stream that says how each vertex's draw is
// shaded (UnifiedVertexKey), so shapes, text, images, boxes and shadows share a pipeline and a draw.
// The canvas position goes through as well, which is what vg_unified.ps clips by.
// Resolved via ShaderSystem::GetVariant("vg_unified", Vertex).
#pragma pack_matrix(row_major)
#include "color.hlsli"
cbuffer VGUniforms : register(b0) { float4x4 Projection; float DistanceFieldPixelRange; float DistanceFieldAtlasWidth; float DistanceFieldAtlasHeight; float BlendSpace; uint RecordBase; };
struct VSInput { float2 Position:TEXCOORD0; float2 TexCoord:TEXCOORD1; float4 Color:TEXCOORD2; float Coverage:TEXCOORD3; float2 Effect:TEXCOORD4; uint2 Key:TEXCOORD5; };
struct VSOutput { float4 Position:SV_Position; float2 TexCoord:TEXCOORD0; float4 Color:COLOR0; float Coverage:COVERAGE; float2 Effect:EFFECT; float2 Canvas:TEXCOORD1; nointerpolation uint2 Key:TEXCOORD2; };
VSOutput main(VSInput input) {
    VSOutput o;
    o.Position = mul(float4(input.Position, 0.0, 1.0), Projection);
    o.TexCoord = input.TexCoord;
    o.Color = float4(BlendSpace > 0.5 ? input.Color.rgb : SrgbToLinear(input.Color.rgb), input.Color.a);
    o.Coverage = input.Coverage;
    o.Effect = input.Effect;
    o.Canvas = input.Position;
    o.Key = input.Key;
    return o;
}
