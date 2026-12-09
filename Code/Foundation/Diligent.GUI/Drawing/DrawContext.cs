using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// DrawContext: the renderer seam. Every draw call the GUI makes routes through a VGContext rather
// than through a global batch, and this is a thin wrapper over one that adds the clip, transform
// and opacity stacking, the DPI scale, and the counting a frame reports. The font service is not
// wired in here.

public partial class DrawContext
{
    /// What IsVisible and GetVisibleBounds grow a rect or the clip by.
    private const float VisibleMargin = 32.0f;

    private readonly VGContext m_vg;
    private readonly float m_dpiScale;
    private uint m_nodesDrawn;
    private uint m_nodesCulled;

    /// Where a node drawn that invalidated itself since its last draw notes its bounds in the
    /// world, which the debug overlay flashes; none by default. Borrowed.
    private List<Rect>? m_redraws;

    /// Where the frame notes what it changed, in device pixels; none by default. Borrowed.
    private List<Rect>? m_damage;

    /// Borrows `context`, which must outlive it.
    public DrawContext(VGContext context, float dpiScale = 1.0f)
    {
        ArgumentNullException.ThrowIfNull(context);

        m_vg = context;
        m_dpiScale = dpiScale;
        Culling = true;
    }

    /// The underlying vector graphics context, which is the actual draw surface.
    public VGContext VG => m_vg;

    public float DpiScale => m_dpiScale;

    /// The host's baker, which a root's frame sets from its GUI: vector pictures drawn as baked
    /// textures, where null draws them as paths. Borrowed.
    public IPictureBaker? PictureBaker { get; set; }

    /// Off, every node draws whatever the clip, which is the culling test's reference.
    public bool Culling { get; set; }

    /// The host's frame being drawn, which the scene root numbers, and 0 for a draw outside one.
    /// Each node drawn notes it, so an animation knows whether its node showed.
    public uint Frame { get; set; }

    public uint NodesDrawn => m_nodesDrawn;

    public uint NodesCulled => m_nodesCulled;

    public bool RecordsRedraws => m_redraws != null;

    public bool RecordsDamage => m_damage != null;

    /// Device pixels per local unit under the current transform, which is the root of its area
    /// scale, for the sizes VG takes in device pixels such as a blur's sigma.
    public float DeviceScale
    {
        get
        {
            Float4x4 m = m_vg.GetTransform();
            return MathF.Sqrt(MathF.Abs((m[0, 0] * m[1, 1]) - (m[0, 1] * m[1, 0])));
        }
    }

    public void PushClip(Rect rect) => m_vg.PushClipRect(rect.ToRectangle());

    public void PopClip() => m_vg.PopClip();

    /// Multiplies down the subtree.
    public void PushOpacity(float opacity) => m_vg.PushOpacity(opacity);

    public void PopOpacity() => m_vg.PopOpacity();

    /// The whole VG state: transform, clip, opacity and blend.
    public void Save() => m_vg.PushState();

    public void Restore() => m_vg.PopState();

    /// Concatenates a local transform onto the current one, the child local applied first.
    public void ConcatTransform(Transform2D transform) =>
        m_vg.SetTransform(transform.ToMatrix() * m_vg.GetTransform());

    /// Whether a rect in the current space can put anything under the clip, with a margin for
    /// what no ink box measures: text effects an ancestor sets, glyphs past their advance,
    /// anti-aliasing. True with culling off.
    public bool IsVisible(Rect local) => !Culling || m_vg.IsRectVisible(new Rectangle(
        local.X - VisibleMargin,
        local.Y - VisibleMargin,
        local.Width + (2.0f * VisibleMargin),
        local.Height + (2.0f * VisibleMargin)));

    /// What of the current local space can show: the clip mapped back, grown by the margin
    /// IsVisible allows. False when everything can show, which is no clip or culling off, and a
    /// node with many children then draws them all.
    public bool GetVisibleBounds(out Rect outBounds)
    {
        outBounds = default;
        if (!Culling || !m_vg.GetLocalClipBounds(out Rectangle clip))
        {
            return false;
        }

        outBounds = new Rect(
            clip.X - VisibleMargin,
            clip.Y - VisibleMargin,
            clip.Width + (2.0f * VisibleMargin),
            clip.Height + (2.0f * VisibleMargin));
        return true;
    }

    public void SetRedrawRecorder(List<Rect>? recorder) => m_redraws = recorder;

    public void RecordRedraw(Rect world) => m_redraws?.Add(world);

    public void SetDamageRecorder(List<Rect>? recorder) => m_damage = recorder;

    public void RecordDamage(Rect device) => m_damage?.Add(device);

    /// `local` in device pixels under the current transform: the bounds of its four corners.
    public Rect DeviceRect(Rect local)
    {
        Float4x4 m = m_vg.GetTransform();
        Float2 a = Diligent.Core.Math.TransformPoint2D(new Float2(local.X, local.Y), m);
        Float2 b = Diligent.Core.Math.TransformPoint2D(new Float2(local.Right, local.Y), m);
        Float2 c = Diligent.Core.Math.TransformPoint2D(new Float2(local.X, local.Bottom), m);
        Float2 d = Diligent.Core.Math.TransformPoint2D(new Float2(local.Right, local.Bottom), m);

        float left = MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X));
        float top = MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y));
        float right = MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X));
        float bottom = MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y));
        return new Rect(left, top, right - left, bottom - top);
    }

    public void CountDrawn() => m_nodesDrawn++;

    public void CountCulled() => m_nodesCulled++;
}
