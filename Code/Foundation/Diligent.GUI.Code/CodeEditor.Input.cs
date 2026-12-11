using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// What the code editor does with the pointer, the keys, platform text input and a right click.
public partial class CodeEditor
{
    // Focus going into its find bar scrolls nothing: the bar is always in view.
    public override void OnDescendantFocused(Node focused)
    {
        for (Node? n = focused; (n != null) && (n != this); n = n.Parent)
        {
            if (n == m_findBar)
            {
                return;
            }
        }

        base.OnDescendantFocused(focused);
    }

    public override void OnScrollChange()
    {
        base.OnScrollChange();
        if (m_findBar.Displayed)
        {
            // The bar keeps its place in view.
            RequestLayout();
        }

        if (m_completing)
        {
            // The list stays at its word.
            PlaceCompletion();
        }
    }

    protected override void OnFocusGained()
    {
        base.OnFocusGained();
        ResetBlink();
        KeepTicking();
    }

    protected override void OnFocusLost()
    {
        base.OnFocusLost();
        m_composition = string.Empty;
        CloseCompletion();
        Invalidate();
    }

    protected override void OnMouseLeave(MouseEvent e)
    {
        base.OnMouseLeave(e);
        if (m_gutterHover)
        {
            m_gutterHover = false;
            Invalidate();
        }
    }

    protected override void OnTextInput(TextInputEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!IsTreeEnabled || m_readOnly || (e.Text.Length == 0))
        {
            return;
        }

        e.Handled = true;
        m_composition = string.Empty;
        Type(e.Text);
    }

    protected override void OnComposition(CompositionEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!IsTreeEnabled || m_readOnly)
        {
            return;
        }

        e.Handled = true;
        m_composition = e.Text;
        m_styleText?.Invoke(m_compositionText);
        m_compositionText.SetString(m_composition);
        ResetBlink();
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!IsTreeEnabled || (e.Target != this))
        {
            return;
        }

        KeyCode key = (KeyCode)e.KeyCode;
        uint mods = e.Modifiers
            & (Events.KeyModCtrl | Events.KeyModAlt | Events.KeyModSuper
                | Events.KeyModShift);
        if (m_completing && (key == KeyCode.Tab) && (mods == 0))
        {
            // The list's, as Return (a captured Tab never reaches the keymap).
            _ = AcceptCompletion();
            e.Handled = true;
            return;
        }

        if ((key == KeyCode.Escape) && (mods == 0) && (m_selections.Count > 1)
            && !m_completing)
        {
            SetOnly(Primary);
            e.Handled = true;
            return;
        }

        if ((key == KeyCode.Tab) && ((mods == 0) || (mods == Events.KeyModShift))
            && !m_readOnly)
        {
            if (mods == Events.KeyModShift)
            {
                IndentLines(true);
            }
            else
            {
                Indent();
            }

            e.Handled = true;
            return;
        }

        // A key that types is its own (it neither activates nor moves focus).
        if (((mods & (Events.KeyModCtrl | Events.KeyModAlt | Events.KeyModSuper)) == 0)
            && ((key == KeyCode.Space) || ((key >= KeyCode.A) && (key <= KeyCode.Num9))))
        {
            e.Handled = true;
        }
    }

    // A right click opens the editor's menu (undo and redo, the clipboard's commands, select all,
    // toggle comment, each showing its keys), then the host's items. It moves the caret to the
    // click unless the click lands inside a selection.
    protected override void OnContextMenu(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!IsTreeEnabled || FromCompletion(e))
        {
            return;
        }

        e.Handled = true;
        CloseCompletion();
        RequestFocus();
        CodePosition at = PositionAt(ConvertToNodeSpace(e.Position));
        bool insideSelection = false;
        foreach (CodeSelection s in m_selections)
        {
            CodeRange range = s.Range;
            insideSelection = insideSelection
                || (!s.IsEmpty && (range.Start <= at) && (at <= range.End));
        }

        if (!insideSelection)
        {
            m_doc.BreakMerge();
            CodeSelection[] one = [new CodeSelection(at, at)];
            SetSelections(one);
        }

        if (m_contextMenu == null)
        {
            m_contextMenu = new Menu();
            m_contextMenu.SetAutoWidth(true);
        }

        m_contextMenu.ClearItems();

        // Each shows the keys bound to its command in the editor's own contexts.
        List<KeyContextLayer> contexts = [];
        SceneRoot? scene = SceneRoot;
        if (scene != null)
        {
            Diligent.GUI.SceneRoot.KeyContextsAt(this, contexts);
        }
        IClipboard? clipboard = Clipboard;
        bool hasText = (m_doc.LineCount > 1) || (m_doc.LineText(0).Length != 0);
        AddMenuEdit(
            "Undo", "gui.undo", TextEditCommand.Undo, !m_readOnly && m_doc.CanUndo, contexts);
        AddMenuEdit(
            "Redo", "gui.redo", TextEditCommand.Redo, !m_readOnly && m_doc.CanRedo, contexts);
        m_contextMenu.AddSeparator();

        // With no selection, Cut and Copy take the caret's line, so they need only text.
        AddMenuEdit(
            "Cut", "gui.cut", TextEditCommand.Cut, !m_readOnly && hasText, contexts);
        AddMenuEdit("Copy", "gui.copy", TextEditCommand.Copy, hasText, contexts);
        AddMenuEdit(
            "Paste",
            "gui.paste",
            TextEditCommand.Paste,
            !m_readOnly && (clipboard != null) && clipboard.HasText,
            contexts);
        m_contextMenu.AddSeparator();
        AddMenuEdit(
            "Select all", "gui.select-all", TextEditCommand.SelectAll, hasText, contexts);
        AddMenuItem(
            "Toggle comment",
            "gui.toggle-comment",
            Coding.CodeToggleComment,
            !m_readOnly && (m_language != null),
            ToggleComment,
            contexts);
        if (m_onContextMenu != null)
        {
            m_contextMenu.AddSeparator();
            m_onContextMenu(m_contextMenu, at.Line);
        }

        Node? root = RootNode;
        m_contextMenu.Open(
            this, (root != null) ? root.ConvertToNodeSpace(e.Position) : e.Position);
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!IsTreeEnabled || (e.Button != MouseButton.Left) || FromCompletion(e))
        {
            return;
        }

        e.Handled = true;
        CloseCompletion();
        RequestFocus();
        Float2 local = ConvertToNodeSpace(e.Position);
        CodePosition at = PositionAt(local);

        // The marker column: the host's (a breakpoint toggled), the caret staying.
        Rect content = ContentBounds;
        if ((local.X >= content.X) && (local.X < content.X + MarkerColumn))
        {
            m_onGutterClick?.Invoke(at.Line);
            return;
        }

        // The fold column: a fold's chevron folds or unfolds it.
        float foldX = content.X + GutterWidth - TextGap - FoldColumn;
        if ((local.X >= foldX) && (local.X < foldX + FoldColumn))
        {
            _ = ToggleFold(at.Line);
            return;
        }

        // A folded line's placeholder unfolds it.
        if (IsFolded(at.Line) && PlaceholderRect(at.Line).Contains(local))
        {
            _ = Unfold(at.Line);
            return;
        }

        m_dragUnit = (e.ClickCount >= 3) ? 3u : (e.ClickCount == 2) ? 2u : 1u;
        CodeRange unit = UnitAt(at, m_dragUnit);
        m_dragAdds = (e.Modifiers & Events.KeyModAlt) != 0;
        m_doc.BreakMerge();
        if (((e.Modifiers & Events.KeyModShift) != 0) && (m_dragUnit == 1))
        {
            CodeSelection s = Primary;
            s.Head = at;
            m_dragOrigin = new CodeRange(s.Anchor, s.Anchor);
            SetOnly(s);
        }
        else if (m_dragAdds)
        {
            m_columnX = local.X - TextLeft + ScrollShift.X;
            m_columnLine = at.Line;
            m_selections.Add(new CodeSelection(unit.Start, unit.End));
            m_primary = m_selections.Count - 1;
            Normalize();
            ResetGoals();
            SelectionsChanged();
            m_dragOrigin = unit;
        }
        else
        {
            SetOnly(new CodeSelection(unit.Start, unit.End));
            m_dragOrigin = unit;
        }

        m_dragging = true;
        EventDispatcher?.CapturePointer(this);
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (FromCompletion(e))
        {
            return;
        }

        if (!m_dragging)
        {
            Hovering(ConvertToNodeSpace(e.Position));
            return;
        }

        Float2 local = ConvertToNodeSpace(e.Position);
        CodePosition at = PositionAt(local);
        if (m_dragAdds && (m_dragUnit == 1) && (at.Line != m_columnLine))
        {
            // Alt+drag across lines: a column, a selection on each line between, at the two places
            // across, in place of the others (VS Code's box selection).
            float x = local.X - TextLeft + ScrollShift.X;
            List<CodeSelection> next = [];
            uint from = System.Math.Min(m_columnLine, at.Line);
            uint to = System.Math.Max(m_columnLine, at.Line);
            for (uint line = from; line <= to; line++)
            {
                if (!IsLineHidden(line))
                {
                    next.Add(new CodeSelection(
                        new CodePosition(line, ColumnAtX(line, m_columnX)),
                        new CodePosition(line, ColumnAtX(line, x))));
                }
            }

            m_selections.Clear();
            m_selections.AddRange(next);
            m_primary = m_selections.Count - 1;
            Normalize();
            ResetGoals();
            SelectionsChanged();
            return;
        }

        // From what the press selected to what the pointer is on, by the press's unit.
        CodeRange unit = UnitAt(at, m_dragUnit);
        m_selections[m_primary] = (at < m_dragOrigin.Start)
            ? new CodeSelection(m_dragOrigin.End, unit.Start)
            : new CodeSelection(m_dragOrigin.Start, unit.End);
        Normalize();
        ResetGoals();
        SelectionsChanged();
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_dragging || (e.Button != MouseButton.Left))
        {
            return;
        }

        m_dragging = false;
        EventDispatcher?.ReleasePointer(this);
    }

    // What a press of `unit` selects at `at` (1 a character, 2 a word, 3 a line).
    private CodeRange UnitAt(CodePosition at, uint unit)
    {
        if (unit == 2)
        {
            TextRange word = TextSegmentation.WordRangeAt(
                m_doc.LineText(at.Line), (int)at.Column);
            return new CodeRange(
                new CodePosition(at.Line, (uint)word.Start),
                new CodePosition(at.Line, (uint)word.End));
        }

        if (unit == 3)
        {
            return new CodeRange(
                new CodePosition(at.Line, 0),
                (at.Line + 1 < m_doc.LineCount)
                    ? new CodePosition(at.Line + 1, 0)
                    : m_doc.End());
        }

        return new CodeRange(at, at);
    }

    // Hovering: the diagnostics under the pointer, or on its line in the gutter, for the tooltip;
    // over a word, what the service says of it after them.
    private void Hovering(Float2 hover)
    {
        CodePosition over = PositionAt(hover);
        bool gutter = hover.X < TextLeft;
        if (gutter != m_gutterHover)
        {
            // The folds' chevrons show.
            m_gutterHover = gutter;
            Invalidate();
        }

        System.Text.StringBuilder tip = new System.Text.StringBuilder();
        if (gutter)
        {
            foreach (Diagnostic d in m_diagnostics)
            {
                if ((m_doc.GetAnchor(d.Start).Line <= over.Line)
                    && (over.Line <= m_doc.GetAnchor(d.End).Line))
                {
                    if (tip.Length != 0)
                    {
                        _ = tip.Append('\n');
                    }

                    _ = tip.Append(d.Message);
                }
            }
        }
        else
        {
            _ = tip.Append(DiagnosticsAt(over));

            // Over the word itself, not the space past a line's end.
            float x = hover.X - TextLeft + ScrollShift.X;
            if ((m_service != null) && (over.Line < m_doc.LineCount)
                && (x <= XOf(m_doc.Clamp(new CodePosition(over.Line, uint.MaxValue)))))
            {
                string info = HoverAt(over);
                if (info.Length != 0)
                {
                    if (tip.Length != 0)
                    {
                        _ = tip.Append('\n');
                    }

                    _ = tip.Append(info);
                }
            }
        }

        m_hoverTip = tip.ToString();
    }

    private void AddMenuEdit(string label, string key, TextEditCommand command, bool enabled,
        List<KeyContextLayer> contexts) =>
        AddMenuItem(
            label,
            key,
            TextEditModel.CommandName(command),
            enabled,
            () => _ = Run(command),
            contexts);

    // Its label translated where the GUI's tables have its key, otherwise English.
    private void AddMenuItem(string label, string key, string command, bool enabled,
        System.Action run, List<KeyContextLayer> contexts)
    {
        MenuItem item = m_contextMenu!.AddItem(label, run);
        _ = item.BindTranslation("text", key, null, null, default, label);
        item.Enabled = enabled;
        SceneRoot? scene = SceneRoot;
        if (scene != null)
        {
            System.Text.StringBuilder shortcut = new System.Text.StringBuilder();
            scene.Context.Keymap.ShortcutText(
                command,
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(contexts),
                shortcut);
            item.Shortcut = shortcut.ToString();
        }
    }
}
