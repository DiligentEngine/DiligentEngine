// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// A distorting sprite's vertex stage: the quad as any sprite's, and what its pixel shader needs
// to turn an offset measured on the quad, in world units, into one on the screen.
#include "sprite_common.hlsli"

struct VSOut {
    float4 pos        : SV_Position;
    float2 sheet      : TEXCOORD0;   // nought to one across the picture, before the atlas rectangle
    float4 col        : COLOR0;
    float2 local      : TEXCOORD1;   // -1 to 1 across the quad, from its centre
    float4 uvRect     : TEXCOORD2;
    float4 shape      : TEXCOORD3;   // x = shape, y = strength, zw = how far the map has slid
    float2 ring       : TEXCOORD4;   // x = radius, y = width
    float4 screenPerWorld : TEXCOORD5; // xy = the screen offset per world unit along the quad's right, zw along its up
};

// How far a point at clip position `clip` moves on the screen, in normalized device
// coordinates, per world unit along `direction`: the derivative of the perspective divide.
float2 NdcPerWorld(float4 clip, float3 direction) {
    float4 along = mul(float4(direction, 0.0), ViewProj);
    return ((along.xy * clip.w) - (clip.xy * along.w)) / (clip.w * clip.w);
}

VSOut main(VSIn i) {
    VSOut o;
    SpriteCorner c = SpriteCornerOf(i);
    o.pos    = mul(float4(c.world, 1.0), ViewProj);
    o.sheet  = c.sheet;
    o.col    = i.Tint;
    o.local  = c.local * 2.0;
    o.uvRect = i.UVRect;
    o.shape  = i.DistortionA;
    o.ring   = i.DistortionB.xy;
    o.screenPerWorld = float4(NdcPerWorld(o.pos, c.right), NdcPerWorld(o.pos, c.up));
    return o;
}
