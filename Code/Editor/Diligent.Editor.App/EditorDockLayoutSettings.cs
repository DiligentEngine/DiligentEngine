using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using Diligent.GUI;

namespace Diligent.Editor.App;

/// The dock's layout section of the per-project editor settings: the GUI dock's
/// DockLayoutDocument, captured from its DockController and applied through Adopt; panels by their
/// ids, a panel the layout names that is not registered keeping its place until it is.
/// Hand-written for its legacy reader: version 1 held the old UI's dock tree, which is read once
/// into the new layout (its splits, shares, tab groups and chosen tabs) and saved as version 2
/// after.
public sealed class EditorDockLayoutSettings : ISerializable
{
    /// The identity version 1 was stored under, kept so its records are known as this type.
    public const ulong TypeId = 0x2D4D3B1B4A3D2B7EUL;

    public const uint DataVersion = 2;

    /// Version 1 still reads, into the new layout: a legacy reader one version back, removed once
    /// projects have saved past it.
    public const uint MinReadDataVersion = 1;

    /// Whether a layout was captured; false, the caller keeps its default layout.
    public bool Captured;

    public DockLayoutDocument Document { get; } = new DockLayoutDocument();

    /// The old dock's tree as the GUI dock's layout, into `outLayout` (what it held before goes):
    /// its first panel's group in the central stack, each split's halves beside one another with
    /// the same shares, each group's tabs in order with its chosen one. A panel named twice (a file
    /// edited by hand) is placed once, where the walk first puts it.
    public static void LayoutFromLegacy(LegacyDockNode root, DockLayout outLayout)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(outLayout);
        outLayout.Set(new DockLayout());
        PlaceLegacyNode(outLayout, root, outLayout.CentralStack);
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);
        VersionedPayload.Begin(ar, TypeId, DataVersion, MinReadDataVersion, true);
        if (!ar.IsPayloadOk)
        {
            VersionedPayload.End(ar);
            return;
        }

        ar.BeginObject();
        if ((ar.Mode == SerializeMode.Read) && (ar.Version == 1))
        {
            // The old dock's tree, taken into the GUI dock's layout (saved as version 2 after).
            bool hasRoot = false;
            Serializing.SerializeValue(ar, "hasRoot", ref hasRoot);
            Captured = false;
            if (hasRoot)
            {
                LegacyDockNode root = new LegacyDockNode();
                ar.Key("root");
                ReadLegacyNode(ar, root);
                LayoutFromLegacy(root, Document.Layout);

                // A tree that names no panel places none: the caller keeps its default.
                Captured = ar.IsPayloadOk && (root.FirstPanel() != null);
            }
        }
        else
        {
            Serializing.SerializeValue(ar, "captured", ref Captured);
            if (Captured)
            {
                ar.Key("layout");
                ar.BeginObject();
                Document.Serialize(ar);
                ar.EndObject();
            }
        }

        ar.EndObject();
        VersionedPayload.End(ar);
    }

    /// One node of version 1's tree into `node`, its children behind their presence flags. Read
    /// whole so a positional backend lands where the next value starts.
    private static void ReadLegacyNode(ISerializer ar, LegacyDockNode node)
    {
        ar.BeginObject();

        // The node is told by its children, not this.
        byte type = 0;
        Serializing.SerializeValue(ar, "type", ref type);
        Serializing.SerializeValue(ar, "direction", ref node.Direction);
        Serializing.SerializeValue(ar, "ratio", ref node.Ratio);
        Serializing.SerializeValue(ar, "activeTab", ref node.ActiveTab);
        ar.Key("panels");
        Serializing.SerializeList(ar, node.Panels);
        bool hasFirst = false;
        bool hasSecond = false;
        Serializing.SerializeValue(ar, "hasFirst", ref hasFirst);
        Serializing.SerializeValue(ar, "hasSecond", ref hasSecond);
        if (hasFirst)
        {
            node.First = new LegacyDockNode();
            ar.Key("first");
            ReadLegacyNode(ar, node.First);
        }

        if (hasSecond)
        {
            node.Second = new LegacyDockNode();
            ar.Key("second");
            ReadLegacyNode(ar, node.Second);
        }

        ar.EndObject();
    }

    /// Places `node`'s panels into `stack` and the stacks split from it. `stack` holds nothing yet,
    /// or the node's first panel: a split puts its second half's first panel beside it (taking the
    /// second half's share), so each half then splits only its own stack.
    private static void PlaceLegacyNode(DockLayout layout, LegacyDockNode node, DockNodeId stack)
    {
        if (!node.IsSplit)
        {
            foreach (string panel in node.Panels)
            {
                if (layout.StackOf(panel) == Docking.NoDock)
                {
                    _ = layout.InsertTab(panel, stack);
                }
            }

            // The chosen tab, when it is this group's (a panel named twice is chosen where it first
            // was, not here).
            if ((node.ActiveTab >= 0) && (node.ActiveTab < node.Panels.Count))
            {
                string chosen = node.Panels[node.ActiveTab];
                if (layout.StackOf(chosen) == stack)
                {
                    _ = layout.Activate(chosen);
                }
            }

            return;
        }

        string? firstPanel = node.First!.FirstPanel();
        string? secondPanel = node.Second!.FirstPanel();
        if ((firstPanel == null) || (secondPanel == null))
        {
            PlaceLegacyNode(layout, (firstPanel != null) ? node.First : node.Second, stack);
            return;
        }

        if (layout.StackOf(firstPanel) == Docking.NoDock)
        {
            _ = layout.InsertTab(firstPanel, stack);
        }

        // The old UI's Orientation: Horizontal (0) put the second child right of the first,
        // Vertical (1) below it.
        DockSide side = (node.Direction == 0) ? DockSide.End : DockSide.Bottom;
        float share = System.Math.Clamp(1.0f - node.Ratio, 0.05f, 0.95f);
        if (!layout.InsertBeside(secondPanel, stack, side, share).Ok)
        {
            // A panel named twice: the first half alone.
            PlaceLegacyNode(layout, node.First, stack);
            return;
        }

        DockNodeId beside = layout.StackOf(secondPanel);
        PlaceLegacyNode(layout, node.First, stack);
        PlaceLegacyNode(layout, node.Second, beside);
    }
}

/// One node of version 1's tree, as the old UI's DockLayoutNode wrote it: a split of two children,
/// the first's share `Ratio` (left or top), side by side (`Direction` 0, the old
/// Orientation.Horizontal) or one over the other (1, Vertical); or a tab group of panels in tab
/// order, `ActiveTab` the chosen one. Its written `type` is not kept: a node with both children is
/// a split, else a group.
public sealed class LegacyDockNode
{
    public byte Direction;

    public float Ratio = 0.5f;

    public int ActiveTab;

    public List<string> Panels { get; } = [];

    public LegacyDockNode? First;

    public LegacyDockNode? Second;

    public bool IsSplit => (First != null) && (Second != null);

    /// The first panel of the subtree, in order (left or top first); null when it holds none.
    public string? FirstPanel()
    {
        if (IsSplit)
        {
            return First!.FirstPanel() ?? Second!.FirstPanel();
        }

        return (Panels.Count == 0) ? null : Panels[0];
    }
}
