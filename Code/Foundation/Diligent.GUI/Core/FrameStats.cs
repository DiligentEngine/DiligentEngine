using System;
using System.Text;

namespace Diligent.GUI;

/// Why a root asked for a frame (each true when it did, as NeedsFrame last found).
public struct FrameReasons
{
    /// Something shown was invalidated.
    public bool Redraw = false;

    /// A layout waits.
    public bool Layout = false;

    /// A binding or a queued mutation waits.
    public bool Pending = false;

    /// A held direction repeats.
    public bool HeldDirection = false;

    /// An action runs on a node it shows (FrameStats.AnimatedNode names the first).
    public bool Animation = false;

    /// The debug overlay's redraw flashes are fading.
    public bool Overlay = false;

    public FrameReasons()
    {
    }

    public readonly bool Any =>
        Redraw || Layout || Pending || HeldDirection || Animation || Overlay;
}

/// What a root's last frame cost and why it was needed. The phases write it as they run: the
/// style pass its time and the widgets it restyled, the layout pass its time and the containers it
/// laid out, the draw its time, the nodes it drew and culled and the VG geometry they made.
/// NeedsFrame writes the reasons it found, so an idle GUI that is not idle says what keeps it
/// awake. Read by a host's frame stats, the inspector's frames tab and tests.
public sealed class FrameStats
{
    public FrameReasons Reasons;

    /// The first shown node an action runs on, when Reasons.Animation.
    ///
    /// A string rather than the Beef's owned `String`, so Set assigns where the Beef copied into
    /// a buffer it kept.
    public string AnimatedNode { get; set; } = string.Empty;

    public double StyleMs { get; set; }

    /// Widgets the style pass restyled.
    public uint Restyled { get; set; }

    public double LayoutMs { get; set; }

    /// Containers the layout pass laid out.
    public uint LaidOut { get; set; }

    public double DrawMs { get; set; }

    public uint NodesDrawn { get; set; }

    /// Skipped as outside the clip.
    public uint NodesCulled { get; set; }

    /// The VG geometry the draw made.
    public uint Vertices { get; set; }

    public uint Commands { get; set; }

    /// How many frames this root has drawn through DrawFrame.
    public ulong FramesDrawn { get; set; }

    /// Becomes a copy of `other`.
    public void Set(FrameStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Reasons = other.Reasons;
        AnimatedNode = other.AnimatedNode;
        StyleMs = other.StyleMs;
        Restyled = other.Restyled;
        LayoutMs = other.LayoutMs;
        LaidOut = other.LaidOut;
        DrawMs = other.DrawMs;
        NodesDrawn = other.NodesDrawn;
        NodesCulled = other.NodesCulled;
        Vertices = other.Vertices;
        Commands = other.Commands;
        FramesDrawn = other.FramesDrawn;
    }

    /// Back to a frame that has cost nothing yet.
    public void Reset()
    {
        Reasons = new FrameReasons();
        AnimatedNode = string.Empty;
        StyleMs = 0.0;
        Restyled = 0;
        LayoutMs = 0.0;
        LaidOut = 0;
        DrawMs = 0.0;
        NodesDrawn = 0;
        NodesCulled = 0;
        Vertices = 0;
        Commands = 0;
        FramesDrawn = 0;
    }

    /// One line: the phases' times and counts, then the reasons. In microseconds, which read
    /// better than milliseconds here.
    ///
    /// Appends to a StringBuilder where the Beef appended to a `String` the caller owned, which
    /// is the same arrangement: the caller's buffer, filled rather than returned.
    public void Describe(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        _ = outText.Append($"style {Micros(StyleMs)} us ({Restyled} restyled), ")
            .Append($"layout {Micros(LayoutMs)} us ({LaidOut} laid out), ")
            .Append($"draw {Micros(DrawMs)} us ({NodesDrawn} drawn, {NodesCulled} culled, ")
            .Append($"{Vertices} vertices, {Commands} commands)");

        _ = outText.Append("; asked by:");
        if (!Reasons.Any)
        {
            _ = outText.Append(" nothing");
        }

        if (Reasons.Redraw)
        {
            _ = outText.Append(" redraw");
        }

        if (Reasons.Layout)
        {
            _ = outText.Append(" layout");
        }

        if (Reasons.Pending)
        {
            _ = outText.Append(" pending");
        }

        if (Reasons.HeldDirection)
        {
            _ = outText.Append(" held-direction");
        }

        if (Reasons.Animation)
        {
            _ = outText.Append($" animation ({AnimatedNode})");
        }

        if (Reasons.Overlay)
        {
            _ = outText.Append(" overlay");
        }
    }

    private static ulong Micros(double ms) => (ulong)((ms * 1000.0) + 0.5);
}
