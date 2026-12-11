using System;
using System.Collections.Generic;

namespace Diligent.GUI;

/// What a tab torn out of its stack leaves while it is dragged (DockSpace.TornTab).
public enum DockTornTab : byte
{
    /// It stays, dimmed (the default).
    Dim,

    /// Its strip closes up, a neighbour's panel shown.
    Close,
}

/// A way on the screen, for the directional commands.
public enum DockDirection : byte
{
    Left,
    Right,
    Up,
    Down,
}

/// What a DockSpace's keys and its Move to menu reach past its own surface: the other surfaces
/// shown with it (a DockArea's main surface and its floats).
public interface IDockSurroundings
{
    /// The stack of another surface past `stack`'s surface the way `way` goes (what lies just
    /// beyond its edge there); NoDock when none does.
    DockNodeId StackBeyond(DockSpace from, DockNodeId stack, DockDirection way);

    /// The stacks the other surfaces show, for the Move to menu, appended to `outStacks`.
    void OtherStacks(DockSpace from, List<DockNodeId> outStacks);

    /// Focuses a stack any of them shows (its chosen tab); false when none does.
    bool FocusStackAnywhere(DockNodeId stack);
}

public static partial class Docking
{
    /// Docking's default sheet, written against the theme's tokens (an application puts it after
    /// the theme in its user agent sheet).
    public static string DockingSheetCSS() => DockSpaceDetail.Css;

    /// Docking's commands: `dock.focus-*` and `dock.move-*` (left, right, up, down) focus the
    /// stack that way, or move the focused stack's panel into it (past the surface's edge into
    /// what lies beyond it, in a DockArea; else along that edge); `dock.maximize` shows the
    /// focused stack alone or all again; `dock.close` closes its panel; `dock.move-to` opens the
    /// menu of where it may go (what a tab's context menu opens too, with Close); `dock.float`
    /// floats it. A DockSpace takes them for the stack the focus is in. `dock.next-surface` and
    /// `dock.previous-surface` take the focus to a DockArea's next surface (its main one, then its
    /// floats), to the stack last focused there.
    ///
    /// None is bound to a key: docking is the pointer's (a drag, Shift to float), and the keys a
    /// desktop leaves free differ (Ctrl+Alt and an arrow is GNOME's, Ctrl+Alt is AltGr on many
    /// layouts). The keyboard's way in is a tab's context menu (Shift+F10, the Menu key), which is
    /// Move to, and `drag.pick` (Ctrl+Shift+D); an application binds these where it wants keys, or
    /// shows them in a menu.
    public static void DefineDockingCommands(GUIContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (DockSpaceDetail.NamedCommand named in DockSpaceDetail.Commands)
        {
            if (context.Commands.Find(named.Id) == null)
            {
                context.DefineCommand(named.Id).Label = named.Label;
            }
        }
    }
}

/// What DockSpace keeps out of the public surface: the sheet's text and the commands' names.
internal static class DockSpaceDetail
{
    public static readonly NamedCommand[] Commands =
    [
        new NamedCommand("dock.focus-left", "Focus the Stack to the Left"),
        new NamedCommand("dock.focus-right", "Focus the Stack to the Right"),
        new NamedCommand("dock.focus-up", "Focus the Stack Above"),
        new NamedCommand("dock.focus-down", "Focus the Stack Below"),
        new NamedCommand("dock.move-left", "Move the Panel Left"),
        new NamedCommand("dock.move-right", "Move the Panel Right"),
        new NamedCommand("dock.move-up", "Move the Panel Up"),
        new NamedCommand("dock.move-down", "Move the Panel Down"),
        new NamedCommand("dock.maximize", "Maximize the Stack"),
        new NamedCommand("dock.close", "Close the Panel"),
        new NamedCommand("dock.move-to", "Move the Panel To..."),
        new NamedCommand("dock.float", "Float the Panel"),
        new NamedCommand("dock.next-surface", "Focus the Next Dock Surface"),
        new NamedCommand("dock.previous-surface", "Focus the Previous Dock Surface"),
    ];

    public static readonly DirectionalCommand[] Directional =
    [
        new DirectionalCommand("dock.focus-left", DockDirection.Left, false),
        new DirectionalCommand("dock.focus-right", DockDirection.Right, false),
        new DirectionalCommand("dock.focus-up", DockDirection.Up, false),
        new DirectionalCommand("dock.focus-down", DockDirection.Down, false),
        new DirectionalCommand("dock.move-left", DockDirection.Left, true),
        new DirectionalCommand("dock.move-right", DockDirection.Right, true),
        new DirectionalCommand("dock.move-up", DockDirection.Up, true),
        new DirectionalCommand("dock.move-down", DockDirection.Down, true),
    ];

    public const string Css = """
            dockspace { background-color: var(--dock-background, var(--surface)); }
            tabview.dock-stack { background-color: var(--dock-stack-background, var(--panel)); }
            tabview.dock-central { background-color: var(--dock-central-background, var(--surface)); }
            label.dock-placeholder { color: var(--dock-placeholder, var(--muted)); padding: 16px; }
            dockspace { edge-band: var(--dock-edge, 64px); surface-band: var(--dock-surface-edge, 20px);
                        torn-tab: var(--dock-torn-tab, dim); }
            tab.dock-torn, tabview.dock-torn { opacity: var(--dock-torn-opacity, 0.45); }
            tabview.dock-stack tablist, tabview.dock-stack closeall { color: var(--dock-strip-button, var(--text-dim)); }
            tabview.dock-stack tablist:hover, tabview.dock-stack closeall:hover {
                background-color: var(--dock-strip-button-hover, var(--control-hover));
            }
            window.dock-float.dock-dragging { opacity: var(--dock-dragging-opacity, 0.6); }
            panel.dock-preview {
                background-color: var(--dock-preview, rgba(80, 150, 255, 0.25));
                border: 2px solid var(--dock-preview-border, var(--accent));
                border-radius: 4px;
            }
        """;

    public readonly struct NamedCommand
    {
        public NamedCommand(string id, string label)
        {
            Id = id;
            Label = label;
        }

        public string Id { get; }

        public string Label { get; }
    }

    public readonly struct DirectionalCommand
    {
        public DirectionalCommand(string id, DockDirection way, bool move)
        {
            Id = id;
            Way = way;
            Move = move;
        }

        public string Id { get; }

        public DockDirection Way { get; }

        public bool Move { get; }
    }
}
