// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// The shading of the VG draw modes that vg_unified.ps draws beside the analytic box (vg_box.hlsli),
// shared with the pipeline each has of its own (vg.ps, vg_df.ps, vg_layer.ps, vg_shadow.ps), so the
// two draw the same. Everything is premultiplied on the way out. Derivatives are arguments: the
// caller takes them outside any branch (uniformity, for the WGSL cook).
#ifndef VG_SHADING_HLSLI
#define VG_SHADING_HLSLI
#include "color.hlsli"

// A texel times the vertex colour, its alpha scaled by the edge coverage. Sampled colour arrives in
// linear light (an sRGB texture decoded, or a linear one); an Encoded canvas works on encoded
// values, so it is encoded back (white coverage stays 1).
float4 ShadeTexel(float4 texColor, float4 color, float coverage, bool encoded)
{
    if (encoded) { texColor.rgb = LinearToSrgb(texColor.rgb); }
    float4 result = texColor * color;
    result.a *= coverage;
    result.rgb *= result.a; // premultiply
    return result;
}

float Median(float r, float g, float b) { return max(min(r, g), min(max(r, g), b)); }

// Distance-field text: `unitRange` is the field's spread over the atlas's size, `width` the
// texcoord's fwidth, `edge` an effect pass's edge shift (x) and ramp width (y), zeros for plain text.
float4 ShadeDistanceField(float4 mtsd, float4 color, float coverage, float2 edge, float2 unitRange, float2 width)
{
    bool effectPass = edge.x != 0.0 || edge.y != 0.0;
    float sd = effectPass ? mtsd.a : Median(mtsd.r, mtsd.g, mtsd.b);
    // Screen-space px range: convert the atlas-space DF spread to screen pixels via the texcoord
    // derivatives, so the antialiased edge is ~1px wide regardless of magnification.
    float2 screenTexSize = float2(1.0, 1.0) / max(width, float2(1e-6, 1e-6));
    float screenPxRange = max(0.5 * dot(unitRange, screenTexSize), 1.0);
    // The edge ramp: one screen pixel wide, or the effect's softness when that is wider.
    float ramp = max(1.0 / screenPxRange, edge.y);
    float opacity = clamp((sd - 0.5 + edge.x) / ramp + 0.5, 0.0, 1.0);
    float4 result = color;
    result.a *= opacity * coverage;
    result.rgb *= result.a;
    return result;
}

// A premultiplied texel (a layer's target, a picture baked into one) under the quad's opacity, its
// tint and the layer's colour filter: (1 - saturation, brightness - 1), zeros for none.
float4 ShadePremultiplied(float4 c, float4 color, float coverage, float2 filterOffset)
{
    const float saturation = 1.0 - filterOffset.x;
    const float brightness = 1.0 + filterOffset.y;
    const float luma = dot(c.rgb, float3(0.2126, 0.7152, 0.0722));
    // Kept within 0 and the alpha: a premultiplied colour past it would be one past 1, and
    // saturation above 1 pushes a channel the colour lacks below 0.
    c.rgb = clamp(lerp(float3(luma, luma, luma), c.rgb, saturation) * brightness, 0.0, c.aaa);
    // Its colour scaled by the quad's (white for a layer; an icon baked white takes its tint).
    c.rgb *= color.rgb;
    return c * (color.a * coverage);
}

float Erf(float x)
{
    float s = sign(x);
    float a = abs(x);
    float t = 1.0 / (1.0 + 0.3275911 * a);
    float y = 1.0 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * exp(-a * a);
    return s * y;
}

// The signed distance to a shadow's rounded box in sigma units, from the interpolated operand q.
float ShadowDistance(float2 q, float signedCornerRadius)
{
    return length(max(q, float2(0.0, 0.0))) + min(max(q.x, q.y), 0.0) - abs(signedCornerRadius);
}

// A blurred rounded box: `q` is the operand and `dx` and `dy` its derivatives, a negative radius an
// inset one.
float4 ShadeShadow(float2 q, float2 dx, float2 dy, float signedCornerRadius, float4 color)
{
    float d = ShadowDistance(q, signedCornerRadius);
    float inside = 1.0;
    if (signedCornerRadius < 0.0)
    {
        // The box's own antialiased coverage (its edge one pixel wide): an inset shadow is confined
        // to it, else the corners outside a rounded box's arc, inside its quads, read as deep
        // inside the shadow.
        const float width = abs(ShadowDistance(q + dx, signedCornerRadius) - d) +
                            abs(ShadowDistance(q + dy, signedCornerRadius) - d);
        inside = saturate(0.5 - d / max(width, 1e-4));
        // The shadow lives INSIDE the box, fading away from the edge, so the distance flips.
        d = -d;
    }
    // 1 - Phi(d): the fraction of a unit-sigma Gaussian centred on the pixel that lies inside.
    float alpha = (0.5 - 0.5 * Erf(d * 0.70710678)) * inside;
    float4 result = color;
    result.a *= alpha;
    result.rgb *= result.a;
    return result;
}

#endif
