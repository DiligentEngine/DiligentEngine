using System;
using System.Text;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Scenes;
using ItemId = System.UInt64;

namespace Diligent.Editor.Scene;

// An entity slot's pick (the mock's entity-picker.xml): the scene as its hierarchy shows it, the
// hierarchy's own tree model (SceneTreeModel) in a picker's frame. The scene is its top row (open,
// and no pick); each entity by its type's icon in its category's colour, opened and closed by its
// arrow; the way to the current entity open and its row lit. The search keeps each match with what
// holds it and opens every way to them. Up and Down move the light from the search, Enter or a
// double click picks; Esc or its close keeps the value (a slot's own clear sets nothing). It opens
// in the window's middle, as every picker does.

/// What an entity slot asks the picker for.
public sealed class EntityPickRequest
{
    /// Its value now (nil: none).
    public Guid Current = Guid.Empty;

    /// A pick (nil: None).
    public Action<Guid>? Chosen;
}

/// What the entity picker shows the scene by, as the page's hierarchy does.
public sealed class EntityPickerServices
{
    /// The entities' type icons; null: none.
    public EditorIcons? Icons;

    /// The top row's icon.
    public string SceneIcon = string.Empty;

    /// The top row's text; null: the scene's name.
    public Func<string>? SceneName;
}

public sealed class EntityPickerWindow
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/EntityPicker.xml";

    private readonly SceneEditContext m_edit;
    private readonly EntityPickerServices m_services;
    private readonly Node? m_content;
    private readonly SceneTreeModel m_model = new SceneTreeModel();

    // The frame's: the tree holds them.
    private readonly TextField? m_search;
    private readonly TreeView? m_tree;
    private readonly Label? m_state;
    private readonly Label? m_hint;
    private readonly uint m_keyListener;

    /// The root it opened over, held weakly: a window closing destroys its root before the pickers
    /// of the editor go, and one that is gone reads as closed, so nothing reaches it.
    private Element<SceneRoot>? m_root;

    /// What it was opened with last; an empty one before.
    private EntityPickRequest m_request = new EntityPickRequest();

    private string m_query = string.Empty;

    /// The picker over `edit`'s scene in `content` (the markup's `entity-picker-search`,
    /// `entity-picker-tree`, `entity-picker-state`, `entity-picker-hint` and `entity-picker-close`,
    /// by id). `edit` is borrowed and outlives it; null `content` makes a picker that never opens.
    public EntityPickerWindow(SceneEditContext edit, EntityPickerServices services, Node? content)
    {
        ArgumentNullException.ThrowIfNull(services);

        m_edit = edit;
        m_services = services;
        m_content = content;
        if (m_content == null)
        {
            return;
        }

        m_search = Find<TextField>("entity-picker-search");
        m_tree = Find<TreeView>("entity-picker-tree");
        m_state = Find<Label>("entity-picker-state");
        m_hint = Find<Label>("entity-picker-hint");
        m_search?.SetOnTextChanging(text => Search(text.ToString()));
        if (m_tree != null)
        {
            m_tree.Model = m_model;
            m_tree.SetOnActivated(index => PickEntity(m_model.EntityOfNode(index.InternalId)));
        }

        CloseButton?.SetOnClick(Close);

        // Up, Down and Enter before the search takes them.
        m_keyListener = m_content.AddEventListener(EventType.KeyDown, e =>
        {
            KeyEvent key = (KeyEvent)e;
            KeyCode code = (KeyCode)key.KeyCode;
            if (key.Modifiers != 0)
            {
                return;
            }

            if ((code == KeyCode.Down) || (code == KeyCode.Up))
            {
                Step((code == KeyCode.Down) ? 1 : -1);
                e.Handled = true;
            }
            else if ((code == KeyCode.Return) || (code == KeyCode.KeypadEnter))
            {
                PickLit();
                e.Handled = true;
            }
        }, true);
    }

    /// The content may outlive this: what of it calls back here goes first. What the Beef's
    /// destructor did.
    public void Detach()
    {
        Close();
        if (m_content != null)
        {
            _ = m_content.RemoveEventListener(m_keyListener);
        }

        if (m_tree != null)
        {
            m_tree.Model = null;
        }
    }

    /// Opens it over `root` for `request`, in the window's middle: the scene's tree, the way to the
    /// current entity open and its row lit, the search empty and focused. False with no frame, a
    /// root in no GUI, or one open already.
    public bool Open(SceneRoot root, EntityPickRequest request)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(request);

        EventDispatcher? dispatcher = root.EventDispatcher;
        if ((m_content == null) || (dispatcher == null) || IsOpen)
        {
            return false;
        }

        m_root = new Element<SceneRoot>(root);
        m_request = request;
        m_query = string.Empty;
        if (m_search != null)
        {
            m_search.Text = string.Empty;
        }

        Build();
        if (m_hint != null)
        {
            Diligent.Scenes.Scene scene = m_edit.Scene;
            EntityHandle current = (m_request.Current == Guid.Empty)
                ? new EntityHandle()
                : scene.FindEntity(m_request.Current);
            if (current.IsAssigned)
            {
                string name = scene.GetEntityName(current);
                m_hint.Text = $"Enter picks, Esc keeps {((name.Length == 0) ? "(unnamed)" : name)}";
            }
            else
            {
                m_hint.Text = "Enter picks, Esc closes";
            }
        }

        PopupOptions options = new PopupOptions
        {
            // Escape and a press outside close it, keeping the current value.
            Kind = PopupKind.Auto,
            Modal = true,
            TakesFocus = true,
            FitContent = true,
            Centered = true,
        };

        dispatcher.OpenPopup(root, m_content, options);
        if (m_search != null)
        {
            dispatcher.FocusNode = m_search;
        }

        return true;
    }

    public void Close()
    {
        if (IsOpen)
        {
            _ = Root!.EventDispatcher!.ClosePopup(m_content!);
        }
    }

    public bool IsOpen
    {
        get
        {
            SceneRoot? root = Root;
            return (root != null) && (m_content != null) && (root.EventDispatcher != null)
                && root.EventDispatcher.IsPopupOpen(m_content);
        }
    }

    /// Searches the scene for `text` (as typing it): a match kept with what holds it.
    public void Search(string text)
    {
        if (m_query == text)
        {
            return;
        }

        m_query = text ?? string.Empty;
        if ((m_search != null) && (m_search.Text != m_query))
        {
            m_search.Text = m_query;
        }

        Build();
    }

    /// Moves the light `by` rows (the scene's own row among them).
    public void Step(int by)
    {
        if ((m_tree == null) || (m_tree.GetItemCount() == 0))
        {
            return;
        }

        int lit = m_tree.SelectedItem;
        int last = m_tree.GetItemCount() - 1;
        m_tree.SelectedItem = (lit < 0) ? 0 : System.Math.Clamp(lit + by, 0, last);
    }

    /// Picks the lit entity; the scene's row, or none lit, picks nothing.
    public void PickLit()
    {
        if ((m_tree != null) && (m_tree.SelectedItem >= 0))
        {
            PickEntity(m_model.EntityOfNode(
                m_tree.GetItemIndex(m_tree.SelectedItem).InternalId));
        }
    }

    // === What it shows (for tests) ===

    public Node? Content => m_content;

    public TreeView? Tree => m_tree;

    public Diligent.GUI.Button? CloseButton => Find<Diligent.GUI.Button>("entity-picker-close");

    /// The shown rows' texts in order, the scene's first, nested by two spaces a level, joined by
    /// " | ", into `outText` (as the hierarchy's Rows).
    public void Rows(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (m_tree == null)
        {
            return;
        }

        StringBuilder text = new StringBuilder();
        for (int item = 0; item < m_tree.GetItemCount(); item++)
        {
            if (outText.Length > 0)
            {
                _ = outText.Append(" | ");
            }

            for (int depth = m_tree.ItemDepth(item); depth > 0; depth--)
            {
                _ = outText.Append("  ");
            }

            _ = text.Clear();
            m_tree.GetItemText(item, text);
            _ = outText.Append(text);
        }
    }

    /// The lit row's text, into `outText`; nothing lit, nothing.
    public void LitName(StringBuilder outText)
    {
        if ((m_tree != null) && (m_tree.SelectedItem >= 0))
        {
            m_tree.GetItemText(m_tree.SelectedItem, outText);
        }
    }

    public string Hint => m_hint?.Text ?? string.Empty;

    public string State => ((m_state != null) && m_state.Displayed) ? m_state.Text : string.Empty;

    private SceneRoot? Root => m_root?.Get();

    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    // The tree from the scene as it is now: the scene's row open; with a search every way to a
    // match open, else the way to the current entity; the current entity lit when shown.
    private void Build()
    {
        Diligent.Scenes.Scene scene = m_edit.Scene;
        m_model.Build(scene, (m_services.SceneName != null) ? m_services.SceneName() : scene.Name,
            m_services.SceneIcon, m_services.Icons, m_query);

        // The scene's row alone.
        bool empty = m_model.Rows.Count <= 1;
        if (m_tree != null)
        {
            m_tree.SetIdExpanded(SceneTreeModel.SceneRowId, true);
            if (m_query.Length > 0)
            {
                foreach (SceneTreeModel.Row row in m_model.Rows)
                {
                    if ((row.Entity != Guid.Empty) && (row.Children.Count > 0))
                    {
                        m_tree.SetIdExpanded(SceneTreeModel.IdOfEntity(row.Entity), true);
                    }
                }
            }
            else if (m_request.Current != Guid.Empty)
            {
                EntityHandle current = scene.FindEntity(m_request.Current);
                for (EntityHandle e = current.IsAssigned
                        ? scene.GetParent(current)
                        : new EntityHandle();
                    scene.IsValid(e); e = scene.GetParent(e))
                {
                    m_tree.SetIdExpanded(SceneTreeModel.IdOfEntity(scene.GetEntityId(e)), true);
                }
            }

            m_model.Reset();
            m_tree.Displayed = !empty;
            Light();
        }

        if (m_state != null)
        {
            m_state.Displayed = empty;
            m_state.Text = (m_query.Length > 0)
                ? $"No entity matches \"{m_query}\"."
                : "The scene has no entity to point at.";
        }
    }

    // The current entity lit; not shown (or none), the first match with a search, else nothing.
    private void Light()
    {
        Guid first = (m_query.Length == 0) ? Guid.Empty : FirstMatch();
        int lit = -1;
        for (int item = 0; item < m_tree!.GetItemCount(); item++)
        {
            Guid entity = m_model.EntityOfNode(m_tree.GetItemIndex(item).InternalId);
            if ((m_request.Current != Guid.Empty) && (entity != Guid.Empty)
                && (entity == m_request.Current))
            {
                lit = item;
            }
            else if ((lit < 0) && (first != Guid.Empty) && (entity == first))
            {
                lit = item;
            }
        }

        if (lit >= 0)
        {
            m_tree.SelectedItem = lit;
        }
        else
        {
            m_tree.SetSelectedIds(ReadOnlySpan<ItemId>.Empty);
        }
    }

    // The first entity, in the tree's order, whose own name or guid the search finds.
    private Guid FirstMatch()
    {
        Diligent.Scenes.Scene scene = m_edit.Scene;
        foreach (SceneTreeModel.Row row in m_model.Rows)
        {
            if (row.Entity == Guid.Empty)
            {
                continue;
            }

            EntityHandle e = scene.FindEntity(row.Entity);
            if (e.IsAssigned
                && SearchFilter.NameOrGuidMatches(scene.GetEntityName(e), row.Entity, m_query))
            {
                return row.Entity;
            }
        }

        return Guid.Empty;
    }

    // The scene's own row is no pick.
    private void PickEntity(Guid entity)
    {
        if (entity != Guid.Empty)
        {
            Pick(entity);
        }
    }

    private void Pick(Guid id)
    {
        Action<Guid>? chosen = m_request.Chosen;

        // Ours until it has answered.
        m_request.Chosen = null;
        Close();
        chosen?.Invoke(id);
    }
}
