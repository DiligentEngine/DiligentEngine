using System;

namespace Diligent.Heightfield.Pipeline;

/// Fitting an imported heightmap onto the grid.
public static class HeightmapResample
{
    /// Bilinearly resamples a single channel sixteen bit source, row major, onto the grid.
    ///
    /// The source values ARE the height samples: both quantise onto the same world height range, so
    /// there is nothing to convert between them.
    ///
    /// The Beef took a `uint16*` and the dimensions; the samples travel as a span here, which is the
    /// same bytes with their length attached.
    public static void ResampleR16(ReadOnlySpan<ushort> source, uint sourceWidth, uint sourceHeight,
        Heightfield destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (source.IsEmpty || (sourceWidth == 0) || (sourceHeight == 0) || destination.IsEmpty)
        {
            return;
        }

        int size = destination.Size;
        float span = size - 1;
        float lastU = sourceWidth - 1;
        float lastV = sourceHeight - 1;

        // Static, and handed the samples: a span cannot be captured by a local function.
        static float Sample(ReadOnlySpan<ushort> samples, uint width, uint height, uint x, uint y)
        {
            uint cx = (x < width) ? x : width - 1;
            uint cy = (y < height) ? y : height - 1;
            return samples[(int)((cy * width) + cx)];
        }

        for (int gz = 0; gz < size; gz++)
        {
            float v = (span > 0.0f) ? gz / span * lastV : 0.0f;
            uint y0 = (uint)v;
            float fy = v - y0;
            for (int gx = 0; gx < size; gx++)
            {
                float u = (span > 0.0f) ? gx / span * lastU : 0.0f;
                uint x0 = (uint)u;
                float fx = u - x0;

                float top00 = Sample(source, sourceWidth, sourceHeight, x0, y0);
                float top10 = Sample(source, sourceWidth, sourceHeight, x0 + 1, y0);
                float bottom01 = Sample(source, sourceWidth, sourceHeight, x0, y0 + 1);
                float bottom11 = Sample(source, sourceWidth, sourceHeight, x0 + 1, y0 + 1);
                float top = top00 + ((top10 - top00) * fx);
                float bottom = bottom01 + ((bottom11 - bottom01) * fx);
                destination.SetSample(gx, gz, (ushort)(top + ((bottom - top) * fy) + 0.5f));
            }
        }
    }
}
