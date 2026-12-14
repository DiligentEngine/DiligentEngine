using System;
using System.Collections.Generic;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Content;

/// A folder in the tree: child groups and instances.
///
/// Children stay NAME SORTED, case insensitively. A mount scan hands entries back in whatever
/// order the filesystem felt like, and imports append, so without an invariant every browser and
/// picker showed a different order each session.
///
/// Held by the database, along with everything under it. The Beef said OWNED and deleted the lot
/// together; the collector does that here, and what is left of the distinction is that these
/// lists are the database's index and nothing else prunes them.
public sealed class Group
{
    private readonly ContentDatabase m_database;
    private readonly List<Group> m_groups = [];
    private readonly List<Instance> m_instances = [];
    private string m_name;

    internal Group(ContentDatabase database, Group? parent, string name)
    {
        m_database = database;
        Parent = parent;
        m_name = name;
    }

    public string Name => m_name;

    public Group? Parent { get; }

    /// The database it is in.
    public ContentDatabase Database => m_database;

    public IReadOnlyList<Group> Groups => m_groups;

    public IReadOnlyList<Instance> Instances => m_instances;

    /// The mount-relative folder path: empty at the root, "materials/metal" deeper.
    ///
    /// Derived by walking up rather than stored, so renaming a group needs no fixup in anything
    /// beneath it.
    public string GetPath()
    {
        if (Parent is null)
        {
            return string.Empty; // the root is the mount itself
        }

        string parent = Parent.GetPath();
        return parent.Length == 0 ? m_name : Path.Join(parent, m_name);
    }

    public Group? GetGroup(ReadOnlySpan<char> name)
    {
        foreach (Group group in m_groups)
        {
            if (name.SequenceEqual(group.Name))
            {
                return group;
            }
        }

        return null;
    }

    public Instance? GetInstance(ReadOnlySpan<char> name)
    {
        foreach (Instance instance in m_instances)
        {
            if (name.SequenceEqual(instance.Name))
            {
                return instance;
            }
        }

        return null;
    }

    /// The child group whose name matches ignoring ASCII case: on a case-insensitive file system
    /// (Windows, macOS) "Rock" and "rock" are one directory, so a name is claimed case-folded.
    public Group? GetGroupIgnoringCase(ReadOnlySpan<char> name)
    {
        foreach (Group group in m_groups)
        {
            if (NamesEqualIgnoringCase(group.Name, name))
            {
                return group;
            }
        }

        return null;
    }

    /// The instance whose name matches ignoring ASCII case (one file, on such a system).
    public Instance? GetInstanceIgnoringCase(ReadOnlySpan<char> name)
    {
        foreach (Instance instance in m_instances)
        {
            if (NamesEqualIgnoringCase(instance.Name, name))
            {
                return instance;
            }
        }

        return null;
    }

    /// Whether two names are one ignoring ASCII case, as the children's sort compares them.
    ///
    /// ASCII only and by hand, as the Beef wrote it: a culture-aware fold would make the order
    /// and the claimed-name rule depend on the machine's locale, which a stored tree must not.
    public static bool NamesEqualIgnoringCase(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (ToLowerAscii(a[i]) != ToLowerAscii(b[i]))
            {
                return false;
            }
        }

        return true;
    }

    // ---- tooling ----

    /// The child group of this name (in any case: one directory), creating it if there is none.
    /// Nothing reaches disk until an instance under it is written.
    public Group CreateGroup(string name) => GetGroupIgnoringCase(name) ?? AddChildGroup(name);

    /// A new instance with a fresh identity. The file appears once WriteObject is called.
    ///
    /// A NAME ALREADY TAKEN RETURNS THE EXISTING INSTANCE, which is what makes a reimport or a
    /// re-cook idempotent. A creator making a brand new asset must therefore ask for
    /// UniqueInstanceName first, or it will write its starter object over whatever was already
    /// there. A name taken in another case ("rock" beside "Rock") is refused: null, as the two
    /// would be one file on a case-insensitive file system.
    public Instance? CreateInstance(string name, string typeName) =>
        CreateInstanceWithId(Guid.NewGuid(), name, typeName);

    /// The same, with a caller-chosen identity: a cook keeps the product's guid equal to the
    /// source's so the two stay linked across databases.
    public Instance? CreateInstanceWithId(Guid id, string name, string typeName)
    {
        Instance? existing = GetInstanceIgnoringCase(name);
        if (existing is not null)
        {
            return existing.Name == name ? existing : null;
        }

        return m_database.RegisterInstance(this, id, name, typeName);
    }

    /// The first free name from a base: the base itself, then "base.2", "base.3". The one general
    /// answer for a creator that must not overwrite.
    public string UniqueInstanceName(string baseName)
    {
        if (GetInstanceIgnoringCase(baseName) is null)
        {
            return baseName;
        }

        for (int suffix = 2; ; suffix++)
        {
            string candidate = $"{baseName}.{suffix}";
            if (GetInstanceIgnoringCase(candidate) is null)
            {
                return candidate;
            }
        }
    }

    /// The same convention for a child group.
    public string UniqueGroupName(string baseName)
    {
        if (GetGroupIgnoringCase(baseName) is null)
        {
            return baseName;
        }

        for (int suffix = 2; ; suffix++)
        {
            string candidate = $"{baseName}.{suffix}";
            if (GetGroupIgnoringCase(candidate) is null)
            {
                return candidate;
            }
        }
    }

    // ---- used by the scanner and the database ----

    /// `internal` where the Beef used its [Friend] access: the database and the scanner reach
    /// these, and nothing outside the module does.
    internal Group AddChildGroup(string name)
    {
        Group? existing = GetGroup(name);
        if (existing is not null)
        {
            return existing;
        }

        Group group = m_database.RegisterGroup(this, name);
        InsertSorted(m_groups, group, static (a, b) => NameLess(a.Name, b.Name));
        return group;
    }

    internal void AddInstanceNode(Instance instance) =>
        InsertSorted(m_instances, instance, static (a, b) => NameLess(a.Name, b.Name));

    /// Unlinks: the database holds every node and drops them together.
    internal void RemoveInstance(Instance instance)
    {
        m_database.Touch();
        _ = m_instances.Remove(instance);
    }

    internal void RemoveGroup(Group group) => m_groups.Remove(group);

    /// Re-establishes the order after a child was renamed under it.
    internal void ResortChildren()
    {
        m_database.Touch(); // a child renamed
        m_groups.Sort(static (a, b) => Compare(a.Name, b.Name));
        m_instances.Sort(static (a, b) => Compare(a.Name, b.Name));
    }

    internal void SetName(string name) => m_name = name;

    private static int Compare(string a, string b) =>
        NameLess(a, b) ? -1 : NameLess(b, a) ? 1 : 0;

    private static void InsertSorted<T>(List<T> list, T item, Func<T, T, bool> less)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (less(item, list[i]))
            {
                list.Insert(i, item);
                return;
            }
        }

        list.Add(item);
    }

    /// Case insensitive, so a browser's order does not depend on how a file was typed.
    private static bool NameLess(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        int shorter = a.Length < b.Length ? a.Length : b.Length;
        for (int i = 0; i < shorter; i++)
        {
            char ca = ToLowerAscii(a[i]);
            char cb = ToLowerAscii(b[i]);
            if (ca != cb)
            {
                return ca < cb;
            }
        }

        return a.Length < b.Length;
    }

    private static char ToLowerAscii(char c) => c is >= 'A' and <= 'Z' ? (char)(c - 'A' + 'a') : c;
}
