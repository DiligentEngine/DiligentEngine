using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// Texture sheet animation: which cell of a grid a particle shows.
///
/// The source tree carried the vertex fields for this and never populated them, so this is the
/// half that was missing rather than a new idea.
[Reflect]
public struct FlipbookSettings
{
    public bool Enabled;

    [Range(1, 64, 1)]
    public int Columns = 1;

    [Range(1, 64, 1)]
    public int Rows = 1;

    /// Frames per second, when the sheet is NOT swept over the lifetime.
    [DisplayName("Frame Rate")]
    [VisibleWhen("OverLifetime=0")]
    public float Fps;

    /// Whether the whole sheet is swept once across the particle's life, rather than looped
    /// at a rate. Sweeping is what an explosion wants; looping is what a flame wants.
    [Description("The whole sheet once over a particle's life; off, at its frame rate")]
    public bool OverLifetime = true;

    public int StartFrame;

    public FlipbookSettings()
    {
    }

    public int FrameCount => Columns * Rows;

    /// A single frame is not an animation, so it is not active.
    public bool IsActive => Enabled && (FrameCount > 1);

    /// The sub rectangle for a particle: the corner in the first two components and the size
    /// in the last two.
    public Float4 FrameUV(float lifeRatio, float age)
    {
        int count = FrameCount;
        int frame = OverLifetime ? (int)(lifeRatio * count) : (int)(age * Fps);
        frame += StartFrame;

        // Twice, so a negative start frame wraps forward rather than staying negative.
        frame = ((frame % count) + count) % count;

        int column = frame % Columns;
        int row = frame / Columns;
        float sx = 1.0f / Columns;
        float sy = 1.0f / Rows;
        return new Float4(column * sx, row * sy, sx, sy);
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "enabled", ref Enabled);
        SerializeValue(ar, "columns", ref Columns);
        SerializeValue(ar, "rows", ref Rows);
        SerializeValue(ar, "fps", ref Fps);
        SerializeValue(ar, "overLifetime", ref OverLifetime);
        SerializeValue(ar, "startFrame", ref StartFrame);
    }
}
