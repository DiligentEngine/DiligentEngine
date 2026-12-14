using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.GUI;

namespace Diligent.Editor.Audio;

/// A clip's peak waveform, a widget of the editor's on the GUI: symmetric bars per bucket about the
/// middle line, and a playhead at a fraction of the clip while it plays. It can draw the clip as an
/// edit would make it: its bars scaled by a gain (clamped to full scale), and the part from a
/// fraction on shaded as cut. Its colours are the sheet's (`waveform` the tag, its background its
/// own box, its parts `wave`, `playhead` and `cut`), so it follows the theme.
public sealed class WaveformView : UIWidget
{
    private readonly List<float> m_peaks = [];

    /// A fraction of the clip; below zero: none (stopped).
    private float m_playhead = -1.0f;

    private float m_gain = 1.0f;

    /// A fraction of the clip; 1 or more: nothing cut.
    private float m_cutFrom = 1.0f;

    public WaveformView()
    {
        Tag = "waveform";
        AddClass("waveform");
    }

    public ReadOnlySpan<float> Peaks => CollectionsMarshal.AsSpan(m_peaks);

    public float Playhead => m_playhead;

    public float Gain => m_gain;

    public float CutFrom => m_cutFrom;

    /// Each bucket's peak, 0 to 1, left to right; none draws only the background.
    public void SetPeaks(ReadOnlySpan<float> peaks)
    {
        m_peaks.Clear();
        m_peaks.AddRange(peaks);
        Invalidate();
    }

    /// Where the playhead is along the clip, 0 to 1; below 0 hides it (stopped).
    public void SetPlayhead(float fraction)
    {
        if (fraction == m_playhead)
        {
            return;
        }

        m_playhead = fraction;
        Invalidate();
    }

    /// Draws each bar times `gain` (1: as it is), none taller than full scale.
    public void SetGain(float gain)
    {
        if (gain == m_gain)
        {
            return;
        }

        m_gain = gain;
        Invalidate();
    }

    /// Shades the clip from `fraction` (0 to 1) to its end as cut; 1 or more shades nothing.
    public void SetCutFrom(float fraction)
    {
        if (fraction == m_cutFrom)
        {
            return;
        }

        m_cutFrom = fraction;
        Invalidate();
    }

    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("wave");
        outParts.Add("playhead");
        outParts.Add("cut");
    }

    public override Float2 MeasureContent(Float2 available) => new Float2(240.0f, 120.0f);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        base.OnDraw(ctx, localBounds);
        if ((m_peaks.Count == 0) || (localBounds.Width <= 2.0f) || (localBounds.Height <= 2.0f))
        {
            return;
        }

        float mid = localBounds.Y + (localBounds.Height * 0.5f);
        float bar = localBounds.Width / m_peaks.Count;
        PartStyle wave = GetPartStyle("wave");

        // Without a sheet.
        Color waveColor = new Color(0.25f, 0.78f, 0.75f, 0.9f);
        for (int i = 0; i < m_peaks.Count; i++)
        {
            float half = System.Math.Max(1.0f,
                System.Math.Min(m_peaks[i] * m_gain, 1.0f)
                    * ((localBounds.Height * 0.5f) - 2.0f));
            wave.Draw(ctx,
                new Rect(localBounds.X + (i * bar), mid - half,
                    System.Math.Max(1.0f, bar - 1.0f), half * 2.0f),
                NodeBox.FilledBox(waveColor, new NodeBox()));
        }

        if (m_cutFrom < 1.0f)
        {
            float from = localBounds.X
                + (System.Math.Max(m_cutFrom, 0.0f) * localBounds.Width);
            GetPartStyle("cut").Draw(ctx,
                new Rect(from, localBounds.Y, localBounds.X + localBounds.Width - from,
                    localBounds.Height),
                NodeBox.FilledBox(new Color(0.0f, 0.0f, 0.0f, 0.45f), new NodeBox()));
        }

        if ((m_playhead >= 0.0f) && (m_playhead <= 1.0f))
        {
            GetPartStyle("playhead").Draw(ctx,
                new Rect(localBounds.X + (m_playhead * localBounds.Width) - 1.0f, localBounds.Y,
                    2.0f, localBounds.Height),
                NodeBox.FilledBox(new Color(0.95f, 0.85f, 0.4f, 1.0f), new NodeBox()));
        }
    }
}
