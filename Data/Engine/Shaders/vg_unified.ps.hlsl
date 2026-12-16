// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// VG unified fragment shader: every VG draw mode that samples an ordinary texture or none, chosen
// per vertex instead of per pipeline, so a run of them is one draw. The shading is each mode's own
// (vg_shading.hlsli, vg_box.hlsli). What does not fit in a vertex is read from Records by index: a
// clip rectangle, and an analytic box's size, radii, borders and border colours.
//
// The key (UnifiedVertexKey): x holds the mode in bits 0 to 2, the texture slot in bits 3 to 5 (4:
// none, white) and the clip's record from bit 8 (0: no clip); y is the box's first record. Derivatives are taken
// before any branch and passed to SampleGrad, as WGSL's uniformity rules want.
// Resolved via ShaderSystem::GetVariant("vg_unified", Fragment).
#include "vg_shading.hlsli"
#include "vg_box.hlsli"
cbuffer VGUniforms : register(b0) { float4x4 Projection; float DistanceFieldPixelRange; float DistanceFieldAtlasWidth; float DistanceFieldAtlasHeight; float BlendSpace; uint RecordBase; };
struct PSInput { float4 Position:SV_Position; float2 TexCoord:TEXCOORD0; float4 Color:COLOR0; float Coverage:COVERAGE; float2 Effect:EFFECT; float2 Canvas:TEXCOORD1; nointerpolation uint2 Key:TEXCOORD2; };
Texture2D Texture0 : register(t0);
Texture2D Texture1 : register(t1);
Texture2D Texture2 : register(t2);
Texture2D Texture3 : register(t3);
StructuredBuffer<float4> Records : register(t4);
SamplerState VGSampler : register(s0);

static const uint ModeTexture = 0;
static const uint ModeDistanceField = 1;
static const uint ModePremultiplied = 2;
static const uint ModeShadow = 3;
static const uint ModeBox = 4;

float4 SampleSlot(uint slot, float2 uv, float2 dx, float2 dy)
{
    if (slot == 0) { return Texture0.SampleGrad(VGSampler, uv, dx, dy); }
    if (slot == 1) { return Texture1.SampleGrad(VGSampler, uv, dx, dy); }
    if (slot == 2) { return Texture2.SampleGrad(VGSampler, uv, dx, dy); }
    if (slot == 3) { return Texture3.SampleGrad(VGSampler, uv, dx, dy); }
    return float4(1.0, 1.0, 1.0, 1.0);
}

float4 main(PSInput input) : SV_Target
{
    const float2 uvDx = ddx(input.TexCoord);
    const float2 uvDy = ddy(input.TexCoord);
    const float2 uvWidth = abs(uvDx) + abs(uvDy);

    // The clip, on whole pixels as a scissor is: left, top, right, bottom. Nothing outside it, in
    // any blend mode, since every one leaves the target alone under a premultiplied zero.
    const uint clipRecord = input.Key.x >> 8;
    if (clipRecord != 0)
    {
        const float4 clip = Records[RecordBase + clipRecord];
        if (any(input.Canvas < clip.xy) || any(input.Canvas >= clip.zw))
        {
            return float4(0.0, 0.0, 0.0, 0.0);
        }
    }

    const uint mode = input.Key.x & 7;
    if (mode == ModeBox)
    {
        // The vertex has what the inside of a box needs, which is most of its pixels: the fill, and
        // in Effect how far from the centre there is no border or corner.
        if (all(abs(input.TexCoord) < input.Effect - 2.0 * max(uvWidth.x, uvWidth.y)))
        {
            return float4(input.Color.rgb * input.Color.a, input.Color.a);
        }

        const uint box = RecordBase + input.Key.y;
        return ShadeBox(input.TexCoord, uvWidth, Records[box].xy, Records[box + 1], Records[box + 2], input.Color,
                        Records[box + 3], Records[box + 4], Records[box + 5], Records[box + 6]);
    }

    if (mode == ModeShadow)
    {
        return ShadeShadow(input.TexCoord, uvDx, uvDy, input.Coverage, input.Color);
    }

    const float4 texel = SampleSlot((input.Key.x >> 3) & 7, input.TexCoord, uvDx, uvDy);
    if (mode == ModePremultiplied)
    {
        return ShadePremultiplied(texel, input.Color, input.Coverage, input.Effect);
    }

    if (mode == ModeDistanceField)
    {
        const float2 unitRange = float2(DistanceFieldPixelRange, DistanceFieldPixelRange) / float2(DistanceFieldAtlasWidth, DistanceFieldAtlasHeight);
        return ShadeDistanceField(texel, input.Color, input.Coverage, input.Effect, unitRange, uvWidth);
    }

    return ShadeTexel(texel, input.Color, input.Coverage, BlendSpace > 0.5);
}
