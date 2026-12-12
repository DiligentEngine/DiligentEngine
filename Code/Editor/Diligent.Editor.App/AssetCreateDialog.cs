using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Core;

namespace Diligent.Editor.App;

// Create Asset: a window over its markup (Data/Editor/AssetCreate.xml) that names a new asset and
// the group it goes in, for any type: it creates nothing itself, its owner does with what Create
// answers. The groups are a tree in it, every one open, the group it starts in chosen and a click
// choosing another (the old dialog's); the name is checked as it is typed (AssetNames, the rule Save
// As keeps too), Create waiting while it is refused and the line under the name saying why, else
// what it will make. Enter in the name creates, Escape or Cancel closes.

/// The rule a new asset's name keeps, Create Asset's and Save As's: names are file names.
public static class AssetNames
{
    /// What a file cannot hold in its name, on any platform the project is opened on.
    public const string Refused = EditorProject.RefusedNameCharacters;

    /// Why `name` cannot name a new asset in `group` (empty, a character a file cannot hold, a
    /// space at an end or a dot at the end, taken there), appended to `outWhy`; nothing when it
    /// can.
    public static void Refusal(Group group, string name, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outWhy);
        int start = outWhy.Length;
        FormRefusal(name, outWhy);
        if ((outWhy.Length == start) && (group.GetInstance(name) != null))
        {
            _ = outWhy.Append(CultureInfo.InvariantCulture,
                $"{name} is already in {GroupPicker.ShownName(group)}.");
        }
    }

    /// Why `name` cannot name a new group in `parent` (as Refusal, a group of that name being what
    /// takes it), appended to `outWhy`; nothing when it can.
    public static void GroupRefusal(Group parent, string name, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(outWhy);
        int start = outWhy.Length;
        FormRefusal(name, outWhy);
        if ((outWhy.Length == start) && (parent.GetGroup(name) != null))
        {
            _ = outWhy.Append(CultureInfo.InvariantCulture,
                $"{GroupPicker.ShownName(parent)} already has a group named {name}.");
        }
    }

    /// Why `name` cannot name a file (empty, a character a file cannot hold, a space at an end, a
    /// dot at its end), appended to `outWhy`; nothing when it can. The project's rule, which an
    /// agent's rename keeps too.
    public static void FormRefusal(string name, StringBuilder outWhy) =>
        EditorProject.AssetNameRefusal(name, outWhy);
}

public sealed class AssetCreate
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/AssetCreate.xml";

    public const float Width = 440.0f;

    public const float Height = 420.0f;

    /// The groups' tree, and its groups by node (the database's).
    private readonly TreeModel m_model = new TreeModel();

    private readonly List<Group?> m_groups = [];

    // The body's: the window holds them.
    private TreeView m_tree = null!;
    private TextField m_name = null!;
    private Label m_why = null!;
    private Button m_create = null!;
    private Window m_window = null!;

    /// The group it makes in now: the database's.
    private Group? m_group;

    private System.Action<Group, string>? m_onCreate;

    private AssetCreate()
    {
    }

    /// Its window.
    public Window Window => m_window;

    public bool IsOpen => m_window.IsOpen;

    /// The group it makes in now.
    public Group? TargetGroup => m_group;

    /// Opens it over `root` with `body` (the markup's), titled `title` ("New Material"), the group
    /// `group` of `sources` chosen in its tree to start, the name `suggested`. `create` is told the
    /// group and the name Create was pressed with, after it closes. Null when `body` lacks its
    /// parts.
    public static AssetCreate? Open(SceneRoot root, Node? body, ContentDatabase sources,
        Group group, string title, string suggested, System.Action<Group, string> create)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(create);
        if (body == null)
        {
            return null;
        }

        if ((body.FindElement("asset-create-groups") is not TreeView tree)
            || (body.FindElement("asset-create-name") is not TextField name)
            || (body.FindElement("asset-create-why") is not Label why)
            || (body.FindElement("asset-create-create") is not Button createButton)
            || (sources.RootGroup == null))
        {
            return null;
        }

        Button? cancel = body.FindElement("asset-create-cancel") as Button;
        AssetCreate dialog = new AssetCreate
        {
            m_tree = tree,
            m_name = name,
            m_why = why,
            m_create = createButton,
            m_group = group,
            m_onCreate = create,
        };

        Window window = new Window
        {
            Title = title,
            Size = new Float2(Width, Height),
        };
        dialog.m_window = window;
        window.AddClass("asset-create-window");
        window.Content.AddChild(body);
        dialog.AddGroups(sources.RootGroup, TreeModel.Root);
        tree.Model = dialog.m_model;

        // A tree has no size of its own: room for a few groups whatever the sheet says.
        tree.EditLayoutStyle(s => s.MinHeight = LayoutLength.Px(160.0f));
        for (int node = 0; node < dialog.m_groups.Count; node++)
        {
            tree.SetIdExpanded((ulong)node, true);
        }

        for (int node = 0; node < dialog.m_groups.Count; node++)
        {
            if (dialog.m_groups[node] == group)
            {
                tree.SetSelectedIds([(ulong)node]);
            }
        }

        tree.SetOnSelectionChanged(dialog.ChoseGroup);
        name.SetOnTextChanging(text => dialog.Check());
        name.SetOnSubmit(text => dialog.Commit());
        createButton.SetOnClick(dialog.Commit);
        cancel?.SetOnClick(window.Close);
        name.Text = suggested;
        dialog.Check();
        window.OpenModal(root);
        _ = name.FocusElement();
        name.SelectAll();
        return dialog;
    }

    /// Open as it goes, Create would make into nothing; its tree lets the model go first. What the
    /// Beef's destructor did.
    public void CloseIfOpen()
    {
        if (m_window.IsOpen)
        {
            m_window.Close();
        }

        m_tree.Model = null;
    }

    /// Create waits while the name is refused, the line under the name saying why (red), else what
    /// it makes.
    private void Check()
    {
        StringBuilder why = new StringBuilder();
        AssetNames.Refusal(m_group!, m_name.Text, why);
        m_create.Enabled = why.Length == 0;
        if (why.Length == 0)
        {
            m_why.RemoveClass("refused");
            m_why.Text = string.Create(CultureInfo.InvariantCulture,
                $"Makes {m_name.Text} in {GroupPicker.ShownName(m_group!)}.");
        }
        else
        {
            m_why.AddClass("refused");
            m_why.Text = why.ToString();
        }
    }

    /// `group` and every group under it (kept in name order by the database), by name ("Content"
    /// the top), each a node under `parent`.
    private void AddGroups(Group group, int parent)
    {
        int node = m_model.AddNode(parent,
            (group.Parent == null) ? GroupPicker.Top : group.Name);
        m_model.SetIcon(node, "Editor/Icons/folder.svg");
        while (m_groups.Count <= node)
        {
            m_groups.Add(null);
        }

        m_groups[node] = group;
        foreach (Group child in group.Groups)
        {
            AddGroups(child, node);
        }
    }

    /// A row of the tree chosen: its group.
    private void ChoseGroup(ModelIndex index)
    {
        int node = index.IsValid ? (int)index.InternalId : m_groups.Count;
        if ((node < 0) || (node >= m_groups.Count))
        {
            return;
        }

        m_group = m_groups[node];
        Check();
    }

    /// Create (or Enter in the name): a refused name waits, the line saying why; else it closes,
    /// then the owner is told what to make.
    private void Commit()
    {
        string chosen = m_name.Text;
        StringBuilder why = new StringBuilder();
        AssetNames.Refusal(m_group!, chosen, why);
        if (why.Length > 0)
        {
            // Create waits; the line says why.
            return;
        }

        System.Action<Group, string>? made = m_onCreate;
        m_onCreate = null;
        Group target = m_group!;
        m_window.Close();
        made?.Invoke(target, chosen);
    }
}
