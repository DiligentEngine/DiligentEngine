using System;
using Diligent.Content;

namespace Diligent.Editor.App;

// The group picker: the picker over the project's groups, where an import or a new asset goes. The
// groups are a tree: each a row by its name, indented under what holds it, in the tree's order (a
// group, then what is under it, by name), the top one "Content"; the current group is checked and
// lit, and the search finds a group by its name, keeping the groups above it so two of one name read
// apart. Its key is the group's place: "Content", or "Content/" and its path.

/// A group's icon: a folder, and a linked folder for a link's group (a plugin's content,
/// Plugins/&lt;id&gt;), so it is told from the project's own at a glance.
public static class GroupIcons
{
    public const string Folder = "Editor/Icons/folder.svg";
    public const string LinkedFolder = "Editor/Icons/folder-link.svg";

    public static string Of(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return group.Database.IsLinked(group) ? LinkedFolder : Folder;
    }
}

/// The group picker's request, and the group a key names: Picker opens it.
public static class GroupPicker
{
    /// The top group's name and key: it has no name of its own.
    public const string Top = AssetsView.TopGroup;

    /// The picker's request over `sources`' groups, `current` checked (null: none).
    public static PickerRequest Request(ContentDatabase sources, Group? current)
    {
        ArgumentNullException.ThrowIfNull(sources);
        PickerRequest request = new PickerRequest
        {
            Placeholder = "Search groups",
            Tree = true,
        };
        if (current != null)
        {
            request.Current = KeyOf(current);
        }

        Group top = sources.RootGroup;
        if (top != null)
        {
            Collect(top, 0, request);
        }

        return request;
    }

    /// A group's key, where it is from the top.
    public static string KeyOf(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return (group.Parent == null) ? Top : (Top + "/" + group.GetPath());
    }

    /// How a group is named to the user, "Content" or its path.
    public static string ShownName(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return (group.Parent == null) ? Top : group.GetPath();
    }

    /// The group `key` names in `sources`; null when there is none.
    public static Group? Find(ContentDatabase sources, string key)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(key);
        Group? group = sources.RootGroup;
        if ((group == null) || !key.StartsWith(Top, StringComparison.Ordinal))
        {
            return null;
        }

        int at = Top.Length;
        while ((group != null) && (at < key.Length))
        {
            if (key[at] != '/')
            {
                // "Contents": another word, not the top.
                return null;
            }

            int end = at + 1;
            while ((end < key.Length) && (key[end] != '/'))
            {
                end++;
            }

            group = group.GetGroup(key.AsSpan(at + 1, end - at - 1));
            at = end;
        }

        return group;
    }

    /// `group`'s row, then its groups' (kept in name order by the database), depth first.
    private static void Collect(Group group, uint depth, PickerRequest request)
    {
        PickerItem item = request.Add(KeyOf(group),
            (group.Parent == null) ? Top : group.Name);
        item.Glyph = GroupIcons.Of(group);
        item.Depth = depth;
        foreach (Group child in group.Groups)
        {
            Collect(child, depth + 1, request);
        }
    }
}
