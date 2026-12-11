using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// What a curve view reads: curves of Core's `CurveKey`s, the one model, so what is edited is what
// plays; the toolkit has no curve type of its own. A source says which curves there are and each
// one's keys, and the view edits through it as gestures, as a property grid does through a property
// source: begun, previewed live (each changed curve's keys whole), then committed (one change, one
// undo entry) or cancelled (the keys as they were). The undo is the source's, an application's.
//
// CurveSet is a source of its own curves in memory: what tests and a page without curves of its own
// edit, its commits told to whoever keeps the undo, which hands them back to undo and redo. It is a
// timeline source too, each curve a channel named by its path (its name), so a dopesheet and a
// curve view stack over one clip.

/// What a source says of one curve. A class: it owns its name; Set copies another into it.
public sealed class CurveInfo
{
    public CurveInfo()
    {
    }

    public CurveInfo(string name) => Name = name;

    public string Name { get; set; } = string.Empty;

    public Color StrokeColor { get; set; } = new Color(0.9f, 0.9f, 0.9f, 1.0f);

    /// Values kept between Min and Max, and a framing shows at least them.
    public bool HasRange { get; set; }

    public float Min { get; set; }

    public float Max { get; set; }

    /// The most keys it holds (a particle curve's eight); 0: no limit.
    public uint MaxKeys { get; set; }

    /// Drawn, not edited.
    public bool Locked { get; set; }

    public void Set(CurveInfo other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        StrokeColor = other.StrokeColor;
        HasRange = other.HasRange;
        Min = other.Min;
        Max = other.Max;
        MaxKeys = other.MaxKeys;
        Locked = other.Locked;
    }
}

/// A key: its curve and its place among that curve's keys (sorted by time).
public readonly struct CurveKeyRef : IEquatable<CurveKeyRef>
{
    public CurveKeyRef(int curve, int index)
    {
        Curve = curve;
        Index = index;
    }

    public int Curve { get; }

    public int Index { get; }

    public static bool operator ==(CurveKeyRef a, CurveKeyRef b) =>
        (a.Curve == b.Curve) && (a.Index == b.Index);

    public static bool operator !=(CurveKeyRef a, CurveKeyRef b) => !(a == b);

    public bool Equals(CurveKeyRef other) => this == other;

    public override bool Equals(object? obj) => (obj is CurveKeyRef other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Curve, Index);
}

/// What a source tells its views.
public interface ICurveSourceClient
{
    /// The curves, what they say of themselves, or their keys changed: read them again.
    void OnCurvesChanged();
}

public abstract class ICurveSource
{
    // Not owned: each view leaves as it goes.
    private readonly List<ICurveSourceClient> m_clients = [];

    public abstract int CurveCount { get; }

    /// What curve `curve` says of itself, into `outInfo` (a default one when there is none).
    public abstract void GetCurveInfo(int curve, CurveInfo outInfo);

    /// Its keys, sorted by time: a view, valid until the source changes.
    public abstract ReadOnlySpan<CurveKey> GetKeys(int curve);

    /// An edit begins: the keys now are what a cancel puts back.
    public abstract void BeginKeysEdit();

    /// A curve's keys as the edit goes (sorted, their tangents set by their modes), live.
    public abstract void PreviewKeys(int curve, ReadOnlySpan<CurveKey> keys);

    /// The edit ends: what it previewed is one change.
    public abstract void CommitKeysEdit();

    /// The edit is given up: the keys as they were.
    public abstract void CancelKeysEdit();

    public void AddClient(ICurveSourceClient client) => m_clients.Add(client);

    public void RemoveClient(ICurveSourceClient client)
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            if (ReferenceEquals(m_clients[i], client))
            {
                m_clients.RemoveAt(i);
                return;
            }
        }
    }

    protected void NotifyCurvesChanged()
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            m_clients[i].OnCurvesChanged();
        }
    }
}

/// One curve's keys before and after a change. A class: it owns its keys.
public sealed class CurveEdit
{
    public int Curve { get; set; }

    public List<CurveKey> Before { get; } = [];

    public List<CurveKey> After { get; } = [];
}

/// A committed change: the curves it touched.
public sealed class CurveChange
{
    public List<CurveEdit> Curves { get; } = [];
}

/// Curves of its own, in memory; its curves the channels of a timeline, by their names.
public sealed class CurveSet : ICurveSource, ITimelineSource
{
    private readonly List<Curve> m_curves = [];
    private readonly List<List<CurveKey>> m_before = [];

    // Not owned: each view leaves as it goes.
    private readonly List<ITimelineSourceClient> m_timelineClients = [];

    private bool m_editing;
    private System.Action<CurveChange>? m_onCommit;

    public bool IsEditing => m_editing;

    public override int CurveCount => m_curves.Count;

    public int ChannelCount => m_curves.Count;

    /// Whether two key lists are the same, key by key.
    public static bool Same(ReadOnlySpan<CurveKey> a, ReadOnlySpan<CurveKey> b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if ((a[i].Time != b[i].Time) || (a[i].Value != b[i].Value)
                || (a[i].TangentIn != b[i].TangentIn) || (a[i].TangentOut != b[i].TangentOut)
                || (a[i].Interpolation != b[i].Interpolation)
                || (a[i].TangentMode != b[i].TangentMode))
            {
                return false;
            }
        }

        return true;
    }

    /// Adds a curve with no keys; its index.
    public int AddCurve(CurveInfo info) => AddCurve(info, default);

    /// Adds a curve (copies of `info` and `keys` kept); its index.
    public int AddCurve(CurveInfo info, ReadOnlySpan<CurveKey> keys)
    {
        Curve curve = new Curve();
        curve.Info.Set(info);
        foreach (CurveKey key in keys)
        {
            curve.Keys.Add(key);
        }

        m_curves.Add(curve);
        Changed();
        return m_curves.Count - 1;
    }

    /// Sets a curve's keys from code: shown, no change told.
    public void SetKeys(int curve, ReadOnlySpan<CurveKey> keys)
    {
        if ((curve < 0) || (curve >= m_curves.Count))
        {
            return;
        }

        Assign(m_curves[curve].Keys, keys);
        Changed();
    }

    /// Its info, to change; InfoChanged after.
    public CurveInfo Info(int curve) => m_curves[curve].Info;

    /// Something changed an info: tell the views.
    public void InfoChanged() => Changed();

    /// Each commit, for whoever keeps the undo.
    public void SetOnCommit(System.Action<CurveChange>? callback) => m_onCommit = callback;

    /// Puts a change's keys back (`undo`: its befores; else its afters), no change told.
    public void Apply(CurveChange change, bool undo)
    {
        ArgumentNullException.ThrowIfNull(change);

        foreach (CurveEdit edit in change.Curves)
        {
            if ((edit.Curve >= 0) && (edit.Curve < m_curves.Count))
            {
                Assign(
                    m_curves[edit.Curve].Keys,
                    CollectionsMarshal.AsSpan(undo ? edit.Before : edit.After));
            }
        }

        Changed();
    }

    public override void GetCurveInfo(int curve, CurveInfo outInfo)
    {
        ArgumentNullException.ThrowIfNull(outInfo);

        outInfo.Set(
            ((curve >= 0) && (curve < m_curves.Count))
                ? m_curves[curve].Info
                : new CurveInfo());
    }

    public override ReadOnlySpan<CurveKey> GetKeys(int curve) =>
        ((curve >= 0) && (curve < m_curves.Count))
            ? CollectionsMarshal.AsSpan(m_curves[curve].Keys)
            : default;

    public override void BeginKeysEdit()
    {
        if (m_editing)
        {
            CancelKeysEdit();
        }

        m_editing = true;
        m_before.Clear();
        foreach (Curve curve in m_curves)
        {
            List<CurveKey> copy = [];
            Assign(copy, CollectionsMarshal.AsSpan(curve.Keys));
            m_before.Add(copy);
        }
    }

    public override void PreviewKeys(int curve, ReadOnlySpan<CurveKey> keys)
    {
        if (!m_editing || (curve < 0) || (curve >= m_curves.Count))
        {
            return;
        }

        Assign(m_curves[curve].Keys, keys);
        Changed();
    }

    public override void CommitKeysEdit()
    {
        if (!m_editing)
        {
            return;
        }

        m_editing = false;
        CurveChange change = new CurveChange();
        for (int c = 0; (c < m_curves.Count) && (c < m_before.Count); c++)
        {
            if (Same(
                CollectionsMarshal.AsSpan(m_before[c]),
                CollectionsMarshal.AsSpan(m_curves[c].Keys)))
            {
                continue;
            }

            CurveEdit edit = new CurveEdit
            {
                Curve = c,
            };

            Assign(edit.Before, CollectionsMarshal.AsSpan(m_before[c]));
            Assign(edit.After, CollectionsMarshal.AsSpan(m_curves[c].Keys));
            change.Curves.Add(edit);
        }

        m_before.Clear();
        if ((change.Curves.Count != 0) && (m_onCommit != null))
        {
            m_onCommit(change);
        }

        Changed();
    }

    public override void CancelKeysEdit()
    {
        if (!m_editing)
        {
            return;
        }

        m_editing = false;
        for (int c = 0; (c < m_curves.Count) && (c < m_before.Count); c++)
        {
            Assign(m_curves[c].Keys, CollectionsMarshal.AsSpan(m_before[c]));
        }

        m_before.Clear();
        Changed();
    }

    public string GetChannelPath(int channel) =>
        ((channel >= 0) && (channel < m_curves.Count)) ? m_curves[channel].Info.Name : string.Empty;

    public void GetKeyTimes(int channel, List<float> outTimes)
    {
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
        if ((channel >= 0) && (channel < m_curves.Count))
        {
            foreach (CurveKey key in m_curves[channel].Keys)
            {
                outTimes.Add(key.Time);
            }
        }
    }

    public void BeginKeysMove() => BeginKeysEdit();

    public void PreviewKeysMove(ReadOnlySpan<TimelineKeyRef> keys, float delta,
        List<TimelineKeyRef> moved)
    {
        ArgumentNullException.ThrowIfNull(moved);

        moved.Clear();
        if (!m_editing)
        {
            return;
        }

        for (int c = 0; (c < m_curves.Count) && (c < m_before.Count); c++)
        {
            bool any = false;
            foreach (TimelineKeyRef at in keys)
            {
                any = any || (at.Channel == c);
            }

            if (!any || m_curves[c].Info.Locked)
            {
                continue;
            }

            List<CurveKey> next = [];
            List<bool> chosen = [];
            for (int i = 0; i < m_before[c].Count; i++)
            {
                CurveKey key = m_before[c][i];
                bool selected = false;
                foreach (TimelineKeyRef at in keys)
                {
                    selected = selected || ((at.Channel == c) && (at.Index == i));
                }

                if (selected)
                {
                    key.Time = CoreMath.Max(0.0f, key.Time + delta);
                }

                next.Add(key);
                chosen.Add(selected);
            }

            // Sorted again, stably, the moved keys followed to their places.
            for (int i = 1; i < next.Count; i++)
            {
                for (int j = i; (j > 0) && (next[j].Time < next[j - 1].Time); j--)
                {
                    (next[j - 1], next[j]) = (next[j], next[j - 1]);
                    (chosen[j - 1], chosen[j]) = (chosen[j], chosen[j - 1]);
                }
            }

            CoreMath.ApplyCurveTangentModes(CollectionsMarshal.AsSpan(next));
            Assign(m_curves[c].Keys, CollectionsMarshal.AsSpan(next));
            for (int n = 0; n < chosen.Count; n++)
            {
                if (chosen[n])
                {
                    moved.Add(new TimelineKeyRef(c, n));
                }
            }
        }

        Changed();
    }

    public void CommitKeysMove() => CommitKeysEdit();

    public void CancelKeysMove() => CancelKeysEdit();

    public bool DeleteKeys(ReadOnlySpan<TimelineKeyRef> keys)
    {
        if (keys.IsEmpty)
        {
            return false;
        }

        BeginKeysEdit();
        bool any = false;
        for (int c = 0; c < m_curves.Count; c++)
        {
            if (m_curves[c].Info.Locked)
            {
                continue;
            }

            List<CurveKey> kept = [];
            for (int i = 0; i < m_curves[c].Keys.Count; i++)
            {
                bool gone = false;
                foreach (TimelineKeyRef at in keys)
                {
                    gone = gone || ((at.Channel == c) && (at.Index == i));
                }

                if (gone)
                {
                    any = true;
                }
                else
                {
                    kept.Add(m_curves[c].Keys[i]);
                }
            }

            CoreMath.ApplyCurveTangentModes(CollectionsMarshal.AsSpan(kept));
            Assign(m_curves[c].Keys, CollectionsMarshal.AsSpan(kept));
        }

        CommitKeysEdit();
        return any;
    }

    public bool InsertKey(int channel, float time, out TimelineKeyRef made)
    {
        made = default;
        if ((channel < 0) || (channel >= m_curves.Count))
        {
            return false;
        }

        Curve curve = m_curves[channel];
        if (curve.Info.Locked
            || ((curve.Info.MaxKeys != 0) && (curve.Keys.Count >= (int)curve.Info.MaxKeys)))
        {
            return false;
        }

        BeginKeysEdit();
        CurveKey key = new CurveKey
        {
            Time = time,
            Value = CoreMath.EvaluateCurve(CollectionsMarshal.AsSpan(curve.Keys), time),
            Interpolation = CurveKeyInterpolation.Cubic,
            TangentMode = CurveTangentMode.Auto,
        };

        int at = 0;
        while ((at < curve.Keys.Count) && (curve.Keys[at].Time <= time))
        {
            at++;
        }

        if (at > 0)
        {
            // The segment's it splits.
            key.Interpolation = curve.Keys[at - 1].Interpolation;
        }

        curve.Keys.Insert(at, key);
        CoreMath.ApplyCurveTangentModes(CollectionsMarshal.AsSpan(curve.Keys));
        CommitKeysEdit();
        made = new TimelineKeyRef(channel, at);
        return true;
    }

    public void AddTimelineClient(ITimelineSourceClient client) => m_timelineClients.Add(client);

    public void RemoveTimelineClient(ITimelineSourceClient client)
    {
        for (int i = 0; i < m_timelineClients.Count; i++)
        {
            if (ReferenceEquals(m_timelineClients[i], client))
            {
                m_timelineClients.RemoveAt(i);
                return;
            }
        }
    }

    private static void Assign(List<CurveKey> to, ReadOnlySpan<CurveKey> from)
    {
        if (from == CollectionsMarshal.AsSpan(to))
        {
            return;
        }

        to.Clear();
        foreach (CurveKey key in from)
        {
            to.Add(key);
        }
    }

    // Its views told: the curve views and the dopesheets.
    private void Changed()
    {
        NotifyCurvesChanged();
        for (int i = 0; i < m_timelineClients.Count; i++)
        {
            m_timelineClients[i].OnTimelineChanged();
        }
    }

    private sealed class Curve
    {
        public CurveInfo Info { get; } = new CurveInfo();

        public List<CurveKey> Keys { get; } = [];
    }
}
