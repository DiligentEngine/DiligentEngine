using System;
using System.Collections.Generic;
using Diligent.GUI;

namespace Diligent.Editor.App;

/// A property source made of others, one section each, for an editor's grid to show what no one
/// source stands for (a scene inspector: an entity's name, its transform and each of its components,
/// each a source of its own). The grid shows the sections in their order, each section's top-level
/// properties under its title as their category (a header the grid folds). A section's paths are its
/// source's under a key of its own ("s2/position.x"), so every call is the section's source's for its
/// own path; what a section's source tells its client reaches this one's. The sources stay their
/// owners' and outlive being sections. The editor's for now; it moves to GUI.Toolkit if something
/// outside the editor needs it.
public sealed class PropertySections : IPropertySource
{
    private readonly List<Section> m_sections = [];

    private readonly Forwarder m_forwarder;

    private bool m_readOnly;

    public PropertySections() => m_forwarder = new Forwarder(this);

    public int SectionCount => m_sections.Count;

    /// Every row read only, every edit through it refused (a scene page while it simulates).
    public bool ReadOnly
    {
        get => m_readOnly;
        set
        {
            if (m_readOnly == value)
            {
                return;
            }

            m_readOnly = value;
            NotifyPropertiesChanged();
        }
    }

    public override int ObjectCount
    {
        get
        {
            int count = 0;
            foreach (Section section in m_sections)
            {
                count = System.Math.Max(count, section.Source!.ObjectCount);
            }

            return count;
        }
    }

    /// A section's path for its source's `inner` path (`inner` empty: the section itself).
    public static string PathIn(string key, string inner) => key + "/" + inner;

    /// A section after the others: `source`'s properties under `title` (`key`: what its paths start
    /// with and a caller finds it by again; unique among the sections, no '.' or '/').
    public void Add(string key, string title, IPropertySource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        m_sections.Add(new Section
        {
            Key = key,
            Title = title,
            Source = source,
        });
        source.Client = m_forwarder;
        NotifyPropertiesChanged();
    }

    /// No sections; their sources let go.
    public void Clear()
    {
        Release();
        NotifyPropertiesChanged();
    }

    /// Its sources let go, its client told nothing: whoever it told may be gone already. What the
    /// Beef's destructor did.
    public void Release()
    {
        foreach (Section section in m_sections)
        {
            if (section.Source!.Client == m_forwarder)
            {
                section.Source.Client = null;
            }
        }

        m_sections.Clear();
    }

    /// The section a path is in (a header's `#title`, a property's own path); empty when none.
    public string SectionOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if ((path.Length != 0) && (path[0] == '#'))
        {
            string title = path[1..];
            foreach (Section section in m_sections)
            {
                if (section.Title == title)
                {
                    return section.Key;
                }
            }

            return string.Empty;
        }

        return Find(path)?.Key ?? string.Empty;
    }

    public override void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(outInfos);
        if (parent.Length == 0)
        {
            foreach (Section section in m_sections)
            {
                int first = outInfos.Count;
                section.Source!.GetProperties(default, outInfos);
                for (int i = first; i < outInfos.Count; i++)
                {
                    PropertyInfo info = outInfos[i];
                    info.ReadOnly = info.ReadOnly || m_readOnly;
                    if (info.DisplayName.Length == 0)
                    {
                        info.DisplayName = info.Name;
                    }

                    info.Name = PathIn(section.Key, info.Name);
                    info.Category = section.Title;
                }
            }

            return;
        }

        Section? found = Find(parent);
        if (found == null)
        {
            return;
        }

        int at = outInfos.Count;
        found.Source!.GetProperties(Inner(parent), outInfos);
        for (int i = at; i < outInfos.Count; i++)
        {
            outInfos[i].ReadOnly = outInfos[i].ReadOnly || m_readOnly;
        }
    }

    public override Variant GetValue(ReadOnlySpan<char> path, int objectIndex)
    {
        Section? section = Find(path);
        return ((section != null) && (objectIndex < section.Source!.ObjectCount))
            ? section.Source.GetValue(Inner(path), objectIndex)
            : default;
    }

    public override void BeginEdit(ReadOnlySpan<char> path)
    {
        Section? section = m_readOnly ? null : Find(path);
        section?.Source!.BeginEdit(Inner(path));
    }

    public override void PreviewEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        Section? section = m_readOnly ? null : Find(path);
        section?.Source!.PreviewEdit(Inner(path), write);
    }

    public override void CommitEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        Section? section = m_readOnly ? null : Find(path);
        section?.Source!.CommitEdit(Inner(path), write);
    }

    public override void CancelEdit(ReadOnlySpan<char> path)
    {
        Section? section = Find(path);
        section?.Source!.CancelEdit(Inner(path));
    }

    public override bool EditList(ReadOnlySpan<char> path, ListEdit edit)
    {
        Section? section = m_readOnly ? null : Find(path);
        return (section != null) && section.Source!.EditList(Inner(path), edit);
    }

    public override Variant GetDefault(ReadOnlySpan<char> path, int objectIndex)
    {
        Section? section = Find(path);
        return (section != null) ? section.Source!.GetDefault(Inner(path), objectIndex) : default;
    }

    public override bool Revert(ReadOnlySpan<char> path)
    {
        Section? section = m_readOnly ? null : Find(path);
        return (section != null) && section.Source!.Revert(Inner(path));
    }

    public override string GetRevertText(ReadOnlySpan<char> path)
    {
        Section? section = Find(path);
        return (section != null) ? section.Source!.GetRevertText(Inner(path)) : string.Empty;
    }

    public override string CopyValue(ReadOnlySpan<char> path)
    {
        Section? section = Find(path);
        return (section != null) ? section.Source!.CopyValue(Inner(path)) : string.Empty;
    }

    public override bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason)
    {
        if (m_readOnly)
        {
            reason = "Read only";
            return false;
        }

        Section? section = Find(path);
        if (section == null)
        {
            reason = string.Empty;
            return false;
        }

        return section.Source!.PasteValue(Inner(path), text, out reason);
    }

    // A path's key: what comes before its first '/'.
    private static ReadOnlySpan<char> KeyOf(ReadOnlySpan<char> path)
    {
        int slash = path.IndexOf('/');
        return (slash >= 0) ? path[..slash] : default;
    }

    // A path as its section's source knows it: what comes after its first '/'.
    private static ReadOnlySpan<char> Inner(ReadOnlySpan<char> path)
    {
        int slash = path.IndexOf('/');
        return (slash >= 0) ? path[(slash + 1)..] : path;
    }

    private Section? Find(ReadOnlySpan<char> path)
    {
        ReadOnlySpan<char> key = KeyOf(path);
        foreach (Section section in m_sections)
        {
            if (key.SequenceEqual(section.Key))
            {
                return section;
            }
        }

        return null;
    }

    private sealed class Section
    {
        public string Key = string.Empty;

        public string Title = string.Empty;

        // Not owned.
        public IPropertySource? Source;
    }

    // What a section's source tells reaches this one's client.
    private sealed class Forwarder : IPropertySourceClient
    {
        private readonly PropertySections m_owner;

        public Forwarder(PropertySections owner) => m_owner = owner;

        public void OnPropertiesChanged() => m_owner.NotifyPropertiesChanged();

        public void OnValuesChanged() => m_owner.NotifyValuesChanged();
    }
}
