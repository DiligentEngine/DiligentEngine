using System.Collections.Generic;

namespace Diligent.RHI.Validation;

/// The live objects of ONE kind that a device handed out.
///
/// Tracking is what turns two silent mistakes into reported ones: destroying something twice, or
/// through the wrong device, and letting a device go while it still owns things. Both are invisible
/// without a list of what is outstanding.
///
/// One of these per resource kind, so the leak report can name what leaked.
///
/// Each entry carries the LABEL it was created with, which is what turns a leak report from a
/// count nobody can chase into a line a reader can grep for.
public sealed class TrackedResources
{
    public const string Unlabelled = "(unlabelled)";

    private readonly List<object> m_live = [];

    /// Aligned with m_live.
    private readonly List<string> m_labels = [];

    public TrackedResources(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public int Count => m_live.Count;

    /// The creation label of the entry at index, for the leak report.
    public string LabelAt(int index) => m_labels[index];

    public void Add(object? resource, string? label = Unlabelled)
    {
        if (resource == null)
        {
            return;
        }

        m_live.Add(resource);
        m_labels.Add(string.IsNullOrEmpty(label) ? Unlabelled : label);
    }

    /// The label a tracked resource was created with, or nothing when it is not tracked.
    public bool TryGetLabel(object resource, out string label)
    {
        for (int i = 0; i < m_live.Count; i++)
        {
            if (ReferenceEquals(m_live[i], resource))
            {
                label = m_labels[i];
                return true;
            }
        }

        label = string.Empty;
        return false;
    }

    /// Removes it, reporting whether it was actually there. FALSE means a double destroy, or an
    /// object from another device.
    public bool Remove(object resource)
    {
        for (int i = 0; i < m_live.Count; i++)
        {
            if (ReferenceEquals(m_live[i], resource))
            {
                m_live.RemoveAt(i);
                m_labels.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    public bool Contains(object resource)
    {
        foreach (object live in m_live)
        {
            if (ReferenceEquals(live, resource))
            {
                return true;
            }
        }

        return false;
    }
}
