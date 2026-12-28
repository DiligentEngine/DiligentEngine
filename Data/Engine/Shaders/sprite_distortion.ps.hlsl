// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// A distorting sprite writes how far to move the picture behind it, in the offset image's
// texture coordinates, which add up with every other distortion's. The direction comes from the
// shape on the quad, its length from the strength in world units on the quad, carried to the
// screen through the quad's own perspective.
Texture2D    SpriteTexture : register(t0, space1);
SamplerState SpriteSampler : register(s0, space1);

struct PSIn {
    float4 pos        : SV_Position;
    float2 sheet      : TEXCOORD0;
    float4 col        : COLOR0;
    float2 local      : TEXCOORD1;
    float4 uvRect     : TEXCOORD2;
    float4 shape      : TEXCOORD3;
    float2 ring       : TEXCOORD4;
    float4 screenPerWorld : TEXCOORD5;
};

static const float PI = 3.14159265;

float4 main(PSIn i) : SV_Target {
    int   shape    = (int)(i.shape.x + 0.5);
    float strength = i.shape.y;
    float mask     = i.col.a;

    // Both samples are taken before the shape is chosen: a sample with derivatives must be in
    // control flow every pixel shares, which the web's shader language enforces. The picture as
    // an offset map is slid by its scroll and kept inside its own rectangle.
    float2 slid    = frac(i.sheet + i.shape.zw);
    float4 map     = SpriteTexture.Sample(SpriteSampler, i.uvRect.xy + slid * i.uvRect.zw);
    float  picture = SpriteTexture.Sample(SpriteSampler, i.uvRect.xy + i.sheet * i.uvRect.zw).a;

    // Along the quad's right and up, at most one in length.
    float2 along;
    if (shape == 0) {
        along = (map.rg * 2.0) - 1.0;
        // The sheet's v runs down the quad, so the map's green, up in a normal map, is turned
        // back to the quad's up.
        along.y = -along.y;
        mask *= map.a;
    } else {
        float  r   = length(i.local);
        float2 outward = (r > 1e-4) ? (i.local / r) : float2(0.0, 0.0);
        float  profile;
        if (shape == 1) {
            float width = max(i.ring.y, 1e-4);
            profile = 1.0 - smoothstep(0.0, width, abs(r - i.ring.x));
            along = outward;
        } else {
            profile = sin(PI * saturate(r));
            along = float2(-outward.y, outward.x);
        }
        along *= profile * step(r, 1.0);
        // The picture's alpha masks the shape, so a frame can cut it; without one it is white.
        mask *= picture;
    }

    float2 ndc = strength * mask * ((along.x * i.screenPerWorld.xy) + (along.y * i.screenPerWorld.zw));

    // Device coordinates run up, the image's texture coordinates down.
    return float4(0.5 * ndc.x, -0.5 * ndc.y, 0.0, 0.0);
}
