using System;
using System.Collections.Generic;
using static Diligent.Core.Math;

namespace Terrain;

/// The elliptical brush kernel the splat and mask brushes share: the texel rectangle a stamp
/// reaches, and the falloff scaled strength at each texel in it.
///
/// The radii are per axis, so a terrain whose footprint is not square still paints a circle.
/// The profile is a flat inner core with a cosine skirt outside it: the core is what makes a
/// full strength stamp DECISIVE, since a stamp needs an exact one somewhere and a pure cosine
/// never delivers that at a texel centre, while the skirt keeps the edge soft. A caller scales
/// the core with the stamp's strength.
///
/// A VALUE a caller loops over, where the Beef's VisitBrush took a callback: the brush bodies
/// hold spans into the raster, and a span cannot be captured by a lambda.
public readonly struct BrushKernel
{
    private readonly float m_uvX;
    private readonly float m_uvY;
    private readonly float m_inverseRadiusX;
    private readonly float m_inverseRadiusY;
    private readonly float m_amount;
    private readonly float m_core;
    private readonly int m_width;
    private readonly int m_height;

    public BrushKernel(int width, int height, float uvX, float uvY, float uvRadiusX,
        float uvRadiusY, float amount, float coreFraction)
    {
        m_width = width;
        m_height = height;
        m_uvX = uvX;
        m_uvY = uvY;
        m_inverseRadiusX = 1.0f / uvRadiusX;
        m_inverseRadiusY = 1.0f / uvRadiusY;
        m_amount = amount;
        m_core = Clamp(coreFraction, 0.0f, 0.95f);

        float cx = uvX * width;
        float cy = uvY * height;
        float rx = uvRadiusX * width;
        float ry = uvRadiusY * height;
        X0 = System.Math.Max(0, (int)System.MathF.Floor(cx - rx));
        X1 = System.Math.Min(width - 1, (int)System.MathF.Ceiling(cx + rx));
        Y0 = System.Math.Max(0, (int)System.MathF.Floor(cy - ry));
        Y1 = System.Math.Min(height - 1, (int)System.MathF.Ceiling(cy + ry));
    }

    public int X0 { get; }

    public int X1 { get; }

    public int Y0 { get; }

    public int Y1 { get; }

    /// The strength at a texel, nought outside the stamp's circle.
    public float Strength(int x, int y)
    {
        float du = (((x + 0.5f) / m_width) - m_uvX) * m_inverseRadiusX;
        float dv = (((y + 0.5f) / m_height) - m_uvY) * m_inverseRadiusY;

        // Zero at the centre, one at the rim of the world circle.
        float distance = Sqrt((du * du) + (dv * dv));
        if (distance >= 1.0f)
        {
            return 0.0f;
        }

        float falloff = (distance <= m_core)
            ? 1.0f
            : 0.5f + (0.5f * Cos(Pi * (distance - m_core) / (1.0f - m_core)));
        return Clamp(m_amount * falloff, 0.0f, 1.0f);
    }
}

/// The splat painting brushes: pure raster maths, which the editor's paint tool wraps.
///
/// Every brush works over an elliptical disc in the terrain's zero to one footprint, edits
/// the top four model under it, bumps the version if anything changed, and reports the texel
/// rectangle it touched. Nothing here needs a device.
public static class SplatBrush
{
    /// Paints a PALETTE layer over the brush disc.
    ///
    /// Per touched texel:
    ///
    ///   1. the layer takes the slot already holding it, else a free one, else it EVICTS the
    ///      smallest slot outright. The evicted weight falls to the base, so the error is
    ///      bounded by the smallest weight there was, which is the least visible one.
    ///   2. every OTHER slot fades toward zero, the base with them, since the base is what
    ///      the slots left over.
    ///   3. the painted layer rises toward one.
    ///
    /// The result stays convex, and repeated full strength painting drives a texel to the one
    /// layer. A weight that quantises to zero frees its slot, so the top four keeps meaning
    /// the four largest.
    public static SplatRegion Paint(SplatWeights weights, float uvX, float uvY, float uvRadiusX,
        float uvRadiusY, uint paletteIndex, float amount, float coreFraction = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(weights);

        SplatRegion region = new SplatRegion();
        if (weights.IsEmpty || (uvRadiusX <= 0.0f) || (uvRadiusY <= 0.0f) || (amount <= 0.0f)
            || (paletteIndex > 255))
        {
            return region;
        }

        Span<byte> indices = weights.Indices;
        Span<byte> raster = weights.Weights;
        byte layer = (byte)paletteIndex;
        bool changed = false;
        int slots = (int)SplatWeights.SlotCount;

        BrushKernel kernel = new BrushKernel(weights.Width, weights.Height, uvX, uvY, uvRadiusX,
            uvRadiusY, amount, coreFraction);
        for (int y = kernel.Y0; y <= kernel.Y1; y++)
        {
            for (int x = kernel.X0; x <= kernel.X1; x++)
            {
                float t = kernel.Strength(x, y);
                if (t <= 0.0f)
                {
                    continue;
                }

                int at = weights.TexelOffset(x, y);

                // 1. The layer's slot: the one it already has, a free one, or the smallest.
                int slot = slots;
                for (int k = 0; k < slots; k++)
                {
                    if ((raster[at + k] > 0) && (indices[at + k] == layer))
                    {
                        slot = k;
                        break;
                    }
                }

                if (slot == slots)
                {
                    for (int k = 0; k < slots; k++)
                    {
                        if (raster[at + k] == 0)
                        {
                            slot = k;
                            break;
                        }
                    }
                }

                if (slot == slots)
                {
                    int smallest = 0;
                    for (int k = 1; k < slots; k++)
                    {
                        if (raster[at + k] < raster[at + smallest])
                        {
                            smallest = k;
                        }
                    }

                    slot = smallest;

                    // The evicted weight falls to the base.
                    raster[at + slot] = 0;
                }

                // 2 and 3. Fade the others, raise this one. Computed in float and quantised
                // ONCE, the raised slot LAST and capped by what the others quantised to:
                // rounding each to nearest independently can push the byte sum one over 255,
                // and convexity has to hold exactly in the stored bytes rather than nearly.
                bool texelChanged = false;
                int othersSum = 0;
                for (int k = 0; k < slots; k++)
                {
                    if (k == slot)
                    {
                        continue;
                    }

                    float others = raster[at + k] * (1.0f / 255.0f);
                    byte faded = (byte)Clamp((others * (1.0f - t) * 255.0f) + 0.5f, 0.0f, 255.0f);
                    if (faded != raster[at + k])
                    {
                        raster[at + k] = faded;
                        texelChanged = true;
                    }

                    othersSum += faded;
                }

                float current = raster[at + slot] * (1.0f / 255.0f);
                float raised = current + (t * (1.0f - current));
                float cap = 255 - System.Math.Min(othersSum, 255);
                byte quantised = (byte)Clamp((raised * 255.0f) + 0.5f, 0.0f, cap);
                if (quantised != raster[at + slot])
                {
                    raster[at + slot] = quantised;
                    texelChanged = true;
                }

                if (indices[at + slot] != layer)
                {
                    indices[at + slot] = layer;
                    texelChanged = true;
                }

                // A slot that quantised to nothing clears its index, so the top four stays
                // meaningful rather than holding a layer at no weight.
                if (ClearFreedSlots(indices, raster, at))
                {
                    texelChanged = true;
                }

                if (texelChanged)
                {
                    region.Add(x, y);
                    changed = true;
                }
            }
        }

        if (changed)
        {
            weights.BumpVersion();
        }

        return region;
    }

    /// Erases over the brush disc: every slot fades, so the base, being the remainder, rises
    /// toward one. Slots that quantise to nothing are freed.
    public static SplatRegion Erase(SplatWeights weights, float uvX, float uvY, float uvRadiusX,
        float uvRadiusY, float amount, float coreFraction = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(weights);

        SplatRegion region = new SplatRegion();
        if (weights.IsEmpty || (uvRadiusX <= 0.0f) || (uvRadiusY <= 0.0f) || (amount <= 0.0f))
        {
            return region;
        }

        Span<byte> indices = weights.Indices;
        Span<byte> raster = weights.Weights;
        bool changed = false;
        int slots = (int)SplatWeights.SlotCount;

        BrushKernel kernel = new BrushKernel(weights.Width, weights.Height, uvX, uvY, uvRadiusX,
            uvRadiusY, amount, coreFraction);
        for (int y = kernel.Y0; y <= kernel.Y1; y++)
        {
            for (int x = kernel.X0; x <= kernel.X1; x++)
            {
                float t = kernel.Strength(x, y);
                if (t <= 0.0f)
                {
                    continue;
                }

                int at = weights.TexelOffset(x, y);
                bool texelChanged = false;

                for (int k = 0; k < slots; k++)
                {
                    float current = raster[at + k] * (1.0f / 255.0f);
                    byte quantised = (byte)Clamp((current * (1.0f - t) * 255.0f) + 0.5f, 0.0f,
                        255.0f);
                    if (quantised != raster[at + k])
                    {
                        raster[at + k] = quantised;
                        texelChanged = true;
                    }

                    if ((raster[at + k] == 0) && (indices[at + k] != 0))
                    {
                        indices[at + k] = 0;
                        texelChanged = true;
                    }
                }

                if (texelChanged)
                {
                    region.Add(x, y);
                    changed = true;
                }
            }
        }

        if (changed)
        {
            weights.BumpVersion();
        }

        return region;
    }

    /// Smooths over the brush disc: every texel's weights move toward the AVERAGE of their
    /// three by three neighbourhood, which feathers an already painted seam without
    /// repainting either side of it.
    ///
    /// The neighbourhoods are read from a SNAPSHOT of the touched rectangle and a one texel
    /// ring around it, so the pass is order independent: reading texels this same pass had
    /// already smoothed would smear the result in whichever direction the scan happened to
    /// run. Where the union of a neighbourhood's layers exceeds four, the four largest win
    /// and the tail falls to the base, which is the same least visible error rule the paint
    /// eviction follows.
    public static SplatRegion Smooth(SplatWeights weights, float uvX, float uvY, float uvRadiusX,
        float uvRadiusY, float amount, float coreFraction = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(weights);

        SplatRegion region = new SplatRegion();
        if (weights.IsEmpty || (uvRadiusX <= 0.0f) || (uvRadiusY <= 0.0f) || (amount <= 0.0f))
        {
            return region;
        }

        int width = weights.Width;
        int height = weights.Height;
        float cx = uvX * width;
        float cy = uvY * height;
        float rx = uvRadiusX * width;
        float ry = uvRadiusY * height;

        // The brush rectangle plus a one texel ring, which every neighbourhood read lands in.
        int sx0 = System.Math.Max(0, (int)System.MathF.Floor(cx - rx) - 1);
        int sx1 = System.Math.Min(width - 1, (int)System.MathF.Ceiling(cx + rx) + 1);
        int sy0 = System.Math.Max(0, (int)System.MathF.Floor(cy - ry) - 1);
        int sy1 = System.Math.Min(height - 1, (int)System.MathF.Ceiling(cy + ry) + 1);
        if ((sx1 < sx0) || (sy1 < sy0))
        {
            return region;
        }

        int slots = (int)SplatWeights.SlotCount;
        int snapWidth = sx1 - sx0 + 1;
        int snapHeight = sy1 - sy0 + 1;
        int snapBytes = snapWidth * snapHeight * slots;

        byte[] snapIndices = new byte[snapBytes];
        byte[] snapWeights = new byte[snapBytes];

        Span<byte> indices = weights.Indices;
        Span<byte> raster = weights.Weights;
        int rowBytes = snapWidth * slots;
        for (int y = sy0; y <= sy1; y++)
        {
            int source = weights.TexelOffset(sx0, y);
            int destination = (y - sy0) * rowBytes;
            indices.Slice(source, rowBytes).CopyTo(snapIndices.AsSpan(destination, rowBytes));
            raster.Slice(source, rowBytes).CopyTo(snapWeights.AsSpan(destination, rowBytes));
        }

        // The union of the layers over nine texels: at most thirty six candidates.
        Span<byte> candidateLayers = stackalloc byte[9 * slots];
        Span<float> candidateSums = stackalloc float[9 * slots];
        Span<float> candidateTargets = stackalloc float[9 * slots];
        Span<byte> newIndices = stackalloc byte[slots];
        Span<byte> newWeights = stackalloc byte[slots];

        bool changed = false;
        BrushKernel kernel = new BrushKernel(width, height, uvX, uvY, uvRadiusX, uvRadiusY,
            amount, coreFraction);
        for (int y = kernel.Y0; y <= kernel.Y1; y++)
        {
            for (int x = kernel.X0; x <= kernel.X1; x++)
            {
                float t = kernel.Strength(x, y);
                if (t <= 0.0f)
                {
                    continue;
                }

                candidateLayers.Clear();
                candidateSums.Clear();
                candidateTargets.Clear();
                newIndices.Clear();
                newWeights.Clear();
                int candidateCount = 0;

                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        // The edge texels clamp, which extends the border outward.
                        int nx = Clamp(x + dx, sx0, sx1);
                        int ny = Clamp(y + dy, sy0, sy1);
                        int neighbour = (((ny - sy0) * snapWidth) + (nx - sx0)) * slots;

                        for (int k = 0; k < slots; k++)
                        {
                            byte weight = snapWeights[neighbour + k];
                            if (weight == 0)
                            {
                                continue;
                            }

                            byte neighbourLayer = snapIndices[neighbour + k];
                            int c = 0;
                            for (; c < candidateCount; c++)
                            {
                                if (candidateLayers[c] == neighbourLayer)
                                {
                                    break;
                                }
                            }

                            if (c == candidateCount)
                            {
                                candidateLayers[candidateCount] = neighbourLayer;
                                candidateSums[candidateCount] = 0.0f;
                                candidateCount++;
                            }

                            candidateSums[c] += weight * (1.0f / 255.0f);
                        }
                    }
                }

                // Each layer's target is its own weight moved toward the neighbourhood
                // average.
                int own = (((y - sy0) * snapWidth) + (x - sx0)) * slots;
                for (int c = 0; c < candidateCount; c++)
                {
                    float current = 0.0f;
                    for (int k = 0; k < slots; k++)
                    {
                        if ((snapWeights[own + k] > 0)
                            && (snapIndices[own + k] == candidateLayers[c]))
                        {
                            current = snapWeights[own + k] * (1.0f / 255.0f);
                            break;
                        }
                    }

                    float average = candidateSums[c] * (1.0f / 9.0f);
                    candidateTargets[c] = current + (t * (average - current));
                }

                // Keep the four largest, quantising in DESCENDING order with each capped by
                // what is left of the byte budget: convexity then holds exactly, and the
                // rounding error lands on the smallest weights.
                int at = weights.TexelOffset(x, y);
                int budget = 255;

                for (int k = 0; (k < slots) && (k < candidateCount); k++)
                {
                    int best = k;
                    for (int c = k + 1; c < candidateCount; c++)
                    {
                        if (candidateTargets[c] > candidateTargets[best])
                        {
                            best = c;
                        }
                    }

                    (candidateLayers[best], candidateLayers[k]) =
                        (candidateLayers[k], candidateLayers[best]);
                    (candidateTargets[best], candidateTargets[k]) =
                        (candidateTargets[k], candidateTargets[best]);

                    byte quantised = (byte)Clamp((candidateTargets[k] * 255.0f) + 0.5f, 0.0f,
                        budget);
                    if (quantised == 0)
                    {
                        break;
                    }

                    newIndices[k] = candidateLayers[k];
                    newWeights[k] = quantised;
                    budget -= quantised;
                }

                bool texelChanged = false;
                for (int k = 0; k < slots; k++)
                {
                    if ((indices[at + k] != newIndices[k]) || (raster[at + k] != newWeights[k]))
                    {
                        indices[at + k] = newIndices[k];
                        raster[at + k] = newWeights[k];
                        texelChanged = true;
                    }
                }

                if (texelChanged)
                {
                    region.Add(x, y);
                    changed = true;
                }
            }
        }

        if (changed)
        {
            weights.BumpVersion();
        }

        return region;
    }

    /// Rewrites the raster after a palette layer is REMOVED: slots naming it are freed, so
    /// their weight falls to the base, and every index above it decrements so the surviving
    /// slots still name the layers they meant. Answers whether anything changed.
    public static bool RemapOnPaletteRemove(SplatWeights weights, uint removedIndex)
    {
        ArgumentNullException.ThrowIfNull(weights);

        if (weights.IsEmpty)
        {
            return false;
        }

        Span<byte> indices = weights.Indices;
        Span<byte> raster = weights.Weights;
        bool changed = false;

        for (int i = 0; i < indices.Length; i++)
        {
            if (raster[i] == 0)
            {
                continue;
            }

            if (indices[i] == removedIndex)
            {
                // The freed weight falls to the base.
                raster[i] = 0;
                indices[i] = 0;
                changed = true;
            }
            else if (indices[i] > removedIndex)
            {
                indices[i]--;
                changed = true;
            }
        }

        if (changed)
        {
            weights.BumpVersion();
        }

        return changed;
    }

    /// Converts an IMPORTED flat raster, four fixed layers with red the base share and green,
    /// blue and alpha the first three palette layers, into the top four model.
    ///
    /// The channels are RENORMALISED by the texel's own sum, so a raster whose sums drift
    /// from 255, which any painted or resized image does, still yields exact shares; the base
    /// is then the deficit. A texel that sums to nothing becomes pure base.
    public static SplatWeights FromFixedLayerRaster(ReadOnlySpan<byte> rgba, int width, int height)
    {
        if ((width <= 0) || (height <= 0) || (rgba.Length != width * height * 4))
        {
            return new SplatWeights();
        }

        SplatWeights weights = new SplatWeights(width, height);
        Span<byte> indices = weights.Indices;
        Span<byte> raster = weights.Weights;
        int texels = width * height;

        for (int i = 0; i < texels; i++)
        {
            int at = i * 4;
            float baseShare = rgba[at + 0];
            float layer0 = rgba[at + 1];
            float layer1 = rgba[at + 2];
            float layer2 = rgba[at + 3];
            float sum = baseShare + layer0 + layer1 + layer2;

            // All zero slots, which is pure base.
            if (sum <= 0.0f)
            {
                continue;
            }

            float scale = 255.0f / sum;
            indices[at + 0] = 0;
            indices[at + 1] = 1;
            indices[at + 2] = 2;
            indices[at + 3] = 0;
            raster[at + 0] = (byte)Clamp((layer0 * scale) + 0.5f, 0.0f, 255.0f);
            raster[at + 1] = (byte)Clamp((layer1 * scale) + 0.5f, 0.0f, 255.0f);
            raster[at + 2] = (byte)Clamp((layer2 * scale) + 0.5f, 0.0f, 255.0f);
            raster[at + 3] = 0;

            _ = ClearFreedSlots(indices, raster, at);
        }

        return weights;
    }

    /// A slot at no weight is unused, so it clears its index too. Answers whether it changed
    /// anything.
    private static bool ClearFreedSlots(Span<byte> indices, ReadOnlySpan<byte> raster, int at)
    {
        bool changed = false;
        for (int k = 0; k < (int)SplatWeights.SlotCount; k++)
        {
            if ((raster[at + k] == 0) && (indices[at + k] != 0))
            {
                indices[at + k] = 0;
                changed = true;
            }
        }

        return changed;
    }
}
