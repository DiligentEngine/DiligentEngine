// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// VG analytic box fragment shader (VGDrawMode::Box): the shading is vg_box.hlsli's.
// Resolved via ShaderSystem::GetVariant("vg_box", Fragment).
#include "vg_box.hlsli"
struct PSInput
{
    float4 Position : SV_Position;
    float2 Local : TEXCOORD0;
    nointerpolation float2 HalfSize : TEXCOORD1;
    nointerpolation float4 Radii : TEXCOORD2;   // top left, top right, bottom right, bottom left
    nointerpolation float4 Borders : TEXCOORD3; // top, right, bottom, left
    nointerpolation float4 Fill : COLOR0;
    nointerpolation float4 BorderTop : COLOR1;
    nointerpolation float4 BorderRight : COLOR2;
    nointerpolation float4 BorderBottom : COLOR3;
    nointerpolation float4 BorderLeft : COLOR4;
};

float4 main(PSInput input) : SV_Target
{
    return ShadeBox(input.Local, fwidth(input.Local), input.HalfSize, input.Radii, input.Borders, input.Fill,
                    input.BorderTop, input.BorderRight, input.BorderBottom, input.BorderLeft);
}
