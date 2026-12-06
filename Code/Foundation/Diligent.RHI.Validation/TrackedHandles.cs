using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.RHI.Validation;

/// What the leak report reads of a kind of tracked handles.
public interface ITrackedHandles
{
    string Name { get; }

    int Count { get; }

    /// The creation label of the live one at index, in creation order.
    string LabelAt(int index);
}

/// The live resources of one kind a device handed out, by handle, with the label each was created
/// with.
///
/// The labels of the last ones destroyed are kept a while too: a handle used after its resource is
/// gone is reported by the name it was created under, which is what a reader can chase.
public sealed class TrackedHandles<TTag> : ITrackedHandles
{
    /// How many destroyed resources' labels are remembered.
    public const int DestroyedLabelCount = 1024;

    private readonly Dictionary<Handle<TTag>, string> m_live = [];

    /// In creation order, for the leak report.
    private readonly List<Handle<TTag>> m_order = [];

    private readonly (Handle<TTag> Handle, string? Label)[] m_destroyed =
        new (Handle<TTag>, string?)[DestroyedLabelCount];

    private int m_destroyedCursor;

    public TrackedHandles(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public int Count => m_order.Count;

    public string LabelAt(int index) => m_live[m_order[index]];

    public void Add(Handle<TTag> handle, string? label)
    {
        if (!handle.IsValid || m_live.ContainsKey(handle))
        {
            return;
        }

        m_live[handle] = string.IsNullOrEmpty(label) ? TrackedResources.Unlabelled : label;
        m_order.Add(handle);
    }

    /// Removes it, keeping its label among the recently destroyed. FALSE means a double destroy,
    /// or a handle from another device.
    public bool Remove(Handle<TTag> handle)
    {
        if (!m_live.Remove(handle, out string? label))
        {
            return false;
        }

        _ = m_order.Remove(handle);
        m_destroyed[m_destroyedCursor] = (handle, label);
        m_destroyedCursor = (m_destroyedCursor + 1) % DestroyedLabelCount;
        return true;
    }

    public bool Contains(Handle<TTag> handle) => m_live.ContainsKey(handle);

    /// The label handle was created with: live, or destroyed not long ago.
    public string LabelOf(Handle<TTag> handle)
    {
        if (m_live.TryGetValue(handle, out string? label))
        {
            return label;
        }

        foreach ((Handle<TTag> Handle, string? Label) destroyed in m_destroyed)
        {
            if ((destroyed.Label != null) && (destroyed.Handle == handle))
            {
                return destroyed.Label;
            }
        }

        return "(destroyed long ago, or another device's)";
    }
}
