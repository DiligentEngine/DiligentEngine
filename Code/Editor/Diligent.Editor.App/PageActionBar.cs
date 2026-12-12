using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Editor.Core;
using Diligent.GUI;

namespace Diligent.Editor.App;

// PageActionBar: a page's bar bound to the editor's actions over THAT page. The GUI's commands keep
// one state each for the whole window, but a page's Save, Undo or Simulate acts on and shows its own
// page: two pages side by side each have theirs. So each button is bound to an action id; a click
// executes the action with the page as its subject, and Sync, once a frame, gives the button the
// action's label and keys (its tooltip), whether it is enabled and checked over the page and why it
// is disabled, each only when it changed.

/// A page's buttons bound to actions over that page. The page's: its buttons outlive it.
public sealed class PageActionBar
{
    private readonly EditorActionRegistry m_actions;

    private readonly EditorPage m_page;

    private readonly List<Bound> m_bound = [];

    /// `actions` and `page` borrowed; both outlive the bar.
    public PageActionBar(EditorActionRegistry actions, EditorPage page)
    {
        ArgumentNullException.ThrowIfNull(actions);
        m_actions = actions;
        m_page = page;
    }

    public int Count => m_bound.Count;

    /// `button` runs action `id` over the page from now on; Sync shows the action on it. Null binds
    /// nothing (a bar's markup without that button).
    public void Bind(ButtonBase? button, string id)
    {
        if (button == null)
        {
            return;
        }

        Bound bound = new Bound
        {
            Button = button,
            Id = id,
        };
        EditorActionRegistry actions = m_actions;
        EditorPage page = m_page;
        button.SetOnClick(() => _ = actions.Execute(id, page));
        m_bound.Add(bound);
        Show(bound);
    }

    /// Each bound button as its action is now over the page.
    public void Sync()
    {
        foreach (Bound bound in m_bound)
        {
            Show(bound);
        }
    }

    private void Show(Bound bound)
    {
        EditorActionDeclaration? action = m_actions.Find(bound.Id);
        string label = action?.Label ?? string.Empty;
        string keys = m_actions.Shortcut(bound.Id).ToString();
        bool enabled = (action != null) && m_actions.IsEnabled(bound.Id, m_page);
        bool isChecked = (action != null) && m_actions.IsChecked(bound.Id, m_page);
        if (!bound.Shown || (label != bound.Label) || (keys != bound.Keys))
        {
            bound.Button!.OnBoundCommandText(label, default, keys);
            bound.Label = label;
            bound.Keys = keys;
        }

        StringBuilder reasonText = new StringBuilder();
        if (!enabled && (action != null))
        {
            m_actions.DisabledReason(bound.Id, m_page, reasonText);
        }

        string reason = reasonText.ToString();
        if (!bound.Shown || (enabled != bound.Enabled) || (isChecked != bound.Checked)
            || (reason != bound.Reason))
        {
            BoundCommandState state = new BoundCommandState
            {
                Available = enabled,
                Checked = isChecked,
                Reason = reason,
            };
            bound.Button!.OnBoundCommandState(state);
            bound.Enabled = enabled;
            bound.Checked = isChecked;
            bound.Reason = reason;
        }

        bound.Shown = true;
    }

    private sealed class Bound
    {
        /// The page's, which outlives its bar.
        public ButtonBase? Button;

        public string Id = string.Empty;

        public string Label = string.Empty;

        public string Keys = string.Empty;

        /// Why it is disabled, its tooltip's last line.
        public string Reason = string.Empty;

        public bool Enabled;

        public bool Checked;

        public bool Shown;
    }
}
