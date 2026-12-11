using System;
using System.Text;

namespace Diligent.GUI;

// Rows built from markup templates, and the type-ahead.
//
// A TEMPLATE BECOMES A ROW FACTORY, so templated rows take exactly the same realisation and
// pooling path as rows a subclass builds in code. Nothing below this knows a template was
// involved; UseTemplates just installs three delegates and drops every row built the old way.
//
// THE BINDINGS ARE GATHERED ONCE, AT LOAD, AND REPLAYED PER ITEM. The markup loader records which
// attribute of which node each `{item.name}` text belongs to, so binding a row is a walk over that
// list writing text into attributes, with no markup parsed and no tree rebuilt. That is what makes
// a templated list scroll as cheaply as a coded one.
//
// A FIELD NAME IS ONE OF THREE THINGS: `index` for the row number, `item` for its first column,
// and `item.Column` for a named column, which is looked up by asking the model for each column's
// name rather than by any stored mapping, since a model may rename its columns.
//
// THE DEFAULT TEMPLATE IS THE ONE WITH NO TYPE, falling back to the first. So a list with a single
// untyped template uses it for everything, which is the common case, and a list with typed
// templates and no untyped one still has somewhere to send an item whose kind matches nothing.
//
// TYPE-AHEAD IS DRIVEN BY TYPED TEXT, not keystrokes, so it follows the keyboard layout and an
// IME. It always reports itself handled when there are items and text, even when nothing matched:
// the alternative is a letter falling through to a bare-key binding halfway through a search.

public abstract partial class ItemView
{
    /// Typing jumps to the next item whose text starts with what was typed, within a second of
    /// the last text; one character again cycles through the items starting with it.
    private bool TypeAhead(ReadOnlySpan<char> typed)
    {
        if ((typed.Length == 0) || (ItemCount() == 0))
        {
            return false;
        }

        EventDispatcher? d = EventDispatcher;

        // An item a user may not select matches nothing.
        int item = m_typeAhead.Find(typed, (d != null) ? d.Time : 0.0f, ItemCount(), CurrentItem,
            (i, outText) =>
            {
                if (IsItemSelectable(i))
                {
                    TypeAheadText(i, outText);
                }
            });

        if (item >= 0)
        {
            SelectOnly(item);
            NotifySelectionByUser();
            ScrollToItem(item);
        }

        return true;
    }

    /// Installs a row factory that builds its rows from this view's markup templates, and drops
    /// every row built the way before.
    private void UseTemplates()
    {
        RowFactory factory = new RowFactory
        {
            TypeOf = TemplateFor,
            Create = type =>
            {
                TemplateRowContent content = new TemplateRowContent();
                ElementSet? elements = ElementSet;
                if ((elements == null) || (type >= m_templates.Count))
                {
                    return content;
                }

                MarkupLoader loader = new MarkupLoader(elements);
                loader.SetItemBindings(content.Bindings);
                Node? tree = loader.LoadFromString(m_templates[(int)type].Markup);
                if (tree != null)
                {
                    content.AddChild(tree);
                }

                return content;
            },
            Bind = (content, index) =>
            {
                StringBuilder text = new StringBuilder();
                foreach (ItemBinding binding in ((TemplateRowContent)content).Bindings)
                {
                    text.Clear();
                    foreach (MarkupTemplatePart part in binding.Parts)
                    {
                        if (part.IsName)
                        {
                            ItemField(index, part.Text, text);
                        }
                        else
                        {
                            text.Append(part.Text);
                        }
                    }

                    MarkupLoader.ApplyAttribute(binding.Target, binding.Attribute,
                        text.ToString());
                }
            },
        };

        m_factory = factory;
        DropRows();
        RequestLayout();
    }

    /// The template an item takes: the one whose type is its row-type column's text, else the
    /// default. See the file comment on the default.
    private uint TemplateFor(ModelIndex index)
    {
        uint fallback = 0;
        for (int t = 0; t < m_templates.Count; t++)
        {
            if (m_templates[t].Type.Length == 0)
            {
                fallback = (uint)t;
                break;
            }
        }

        if (m_rowTypeColumn.Length == 0)
        {
            return fallback;
        }

        StringBuilder kind = new StringBuilder();
        ItemField(index, string.Concat("item.", m_rowTypeColumn), kind);
        string wanted = kind.ToString();
        for (int t = 0; t < m_templates.Count; t++)
        {
            if ((m_templates[t].Type.Length != 0) && (m_templates[t].Type == wanted))
            {
                return (uint)t;
            }
        }

        return fallback;
    }

    /// A template name's text for an item, appended. See the file comment on the three forms.
    private void ItemField(ModelIndex index, ReadOnlySpan<char> name, StringBuilder outText)
    {
        if (m_model == null)
        {
            return;
        }

        if (name.Equals("index", StringComparison.Ordinal))
        {
            outText.Append(index.Row);
            return;
        }

        if (name.Equals("item", StringComparison.Ordinal))
        {
            m_model.Data(index).AppendTo(outText);
            return;
        }

        const string Prefix = "item.";
        if ((name.Length <= Prefix.Length)
            || !name[..Prefix.Length].Equals(Prefix, StringComparison.Ordinal))
        {
            return;
        }

        ReadOnlySpan<char> column = name[Prefix.Length..];
        StringBuilder columnName = new StringBuilder();
        for (int c = 0; c < m_model.ColumnCount(); c++)
        {
            columnName.Clear();
            m_model.ColumnName(c, columnName);
            if (column.Equals(columnName.ToString(), StringComparison.Ordinal))
            {
                m_model.Data(m_model.Index(index.Row, c, m_model.ParentIndex(index)))
                    .AppendTo(outText);
                return;
            }
        }
    }
}
