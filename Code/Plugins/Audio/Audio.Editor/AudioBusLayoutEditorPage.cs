using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Audio.Pipeline;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI;
using ItemId = System.UInt64;
using Menu = Diligent.GUI.Menu;

namespace Diligent.Editor.Audio;

/// The mixer's buses, on the GUI from its markup (the package's Data/Editor/BusLayoutPage.xml). The
/// buses' tree (the four fixed ones, Master and Effects, Music and UI under it, and the custom ones
/// under their parents) on the GUI's tree beside the grid, which shows the chosen bus: a custom
/// one's name and parent (only the parents that make no cycle offered), then its mix (volume,
/// mute), its filters, its delay and its reverb (each off at 0). The tree's bar and a row's menu
/// add a bus and remove a custom one. Each edit is one undo step; the rules they keep (a name a
/// bus's own, children following a rename, moving to Master when their parent goes) are
/// BusLayoutModel's. A layout whose buses make a cycle (one the cook refuses) says so.
[UnconditionalSuppressMessage("Reliability", "CA1001",
    Justification = "The menu is a GUI node: the tree it opens over owns it, as it owns every node "
        + "the markup made.")]
public sealed class AudioBusLayoutEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/BusLayoutPage.xml";

    /// The settings' groups, each a section of the grid, in order.
    public static readonly string[] Groups = ["Mix", "Filters", "Delay", "Reverb"];

    private static readonly EffectRow[] Effects =
    [
        new EffectRow("volume", "Volume", 0, string.Empty, 0.0, 2.0, 0.01),
        new EffectRow("muted", "Muted", 0, string.Empty, 0.0, 0.0, 0.0, true),
        new EffectRow("lowpassHz", "Lowpass (Hz)", 1, "Cuts what is above it; 0 is off",
            0.0, 22000.0, 10.0),
        new EffectRow("highpassHz", "Highpass (Hz)", 1, "Cuts what is below it; 0 is off",
            0.0, 22000.0, 10.0),
        new EffectRow("delaySeconds", "Delay (s)", 2, "The echo's delay; 0 is off",
            0.0, 2.0, 0.01),
        new EffectRow("delayDecay", "Decay", 2, "How much of each echo comes back",
            0.0, 1.0, 0.01),
        new EffectRow("reverbWet", "Wet", 3, "How much reverb is heard; 0 is off",
            0.0, 1.0, 0.01),
        new EffectRow("reverbRoomSize", "Room Size", 3, string.Empty, 0.0, 1.0, 0.01),
        new EffectRow("reverbDamping", "Damping", 3, "How fast its high end fades",
            0.0, 1.0, 0.01),
    ];

    private readonly TreeModel m_model = new TreeModel();

    /// The tree's rows, by node id.
    private readonly List<BusRow> m_rows = [];

    /// The rows; the base's sections let go of them first (ClearSections).
    private readonly PropertyBag?[] m_effectRows = new PropertyBag?[4];

    // The markup's: the tree holds them.
    private readonly TreeView? m_tree;
    private readonly ButtonBase? m_remove;
    private readonly uint m_menuListener;

    private PropertyBag? m_busRows;

    private BusRef m_selected = BusRef.Master;

    /// Selecting from code: not the user's choice.
    private bool m_showing;

    /// Open over the tree while shown.
    private Menu? m_menu;

    /// It takes `services`.
    [RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage, which reflects; see open question 6.")]
    public AudioBusLayoutEditorPage(EditorContext context, AssetPageServices services,
        Instance instance)
        : base(context, services, instance, typeof(AudioBusLayoutAsset), MarkupPath)
    {
        // The layout's fields are a fixed bank of buses: its rows are the chosen bus's.
        HideAssetRows();

        m_tree = Find<TreeView>("bus-tree");
        m_remove = Find<ButtonBase>("bus-remove");
        Find<ButtonBase>("bus-add")?.SetOnClick(() => _ = AddBus());
        m_remove?.SetOnClick(() => _ = RemoveSelected());
        if (m_tree != null)
        {
            m_tree.Model = m_model;
            m_tree.SetOnSelectionChanged(index =>
            {
                if (m_showing || !index.IsValid)
                {
                    return;
                }

                int row = (int)index.InternalId;
                if ((row >= 0) && (row < m_rows.Count))
                {
                    Select(m_rows[row].Bus);
                }
            });

            m_menuListener = m_tree.AddEventListener(EventType.ContextMenu, e =>
            {
                Float2 at = ((MouseEvent)e).Position;
                ShowMenu(m_tree.ItemAt(at), at);
                e.Handled = true;
            });
        }

        BuildRows();
        ShowTree();
        ShowBus();
    }

    /// The bus the grid shows (Master when the page opens).
    public BusRef Selected => m_selected;

    public PropertyBag? BusRows => m_busRows;

    private AudioBusLayoutAsset? Layout => ObjectAs<AudioBusLayoutAsset>();

    public void Select(BusRef bus)
    {
        m_selected = bus;
        ShowTree();
        ShowBus();
    }

    /// A bus under Master in the first free slot, chosen; false when every slot is in use.
    public bool AddBus()
    {
        AudioBusLayoutAsset? layout = Layout;
        if (layout == null)
        {
            return false;
        }

        bool room = false;
        foreach (AudioCustomBusSlot slot in layout.Custom)
        {
            room = room || (slot.Name.Length == 0);
        }

        if (!room)
        {
            Context.SetStatus("Every custom bus slot is in use: remove one to add another.");
            return false;
        }

        int added = -1;
        EditWhole("edit_buslayout",
            edited => added = BusLayoutModel.AddBus((AudioBusLayoutAsset)edited));
        if (added >= 0)
        {
            Select(BusRef.OfSlot(added));
        }

        return added >= 0;
    }

    /// The chosen bus taken out (a custom one; its children move to Master), Master chosen.
    public bool RemoveSelected()
    {
        if ((Layout == null) || m_selected.IsFixed || !m_selected.IsValid)
        {
            return false;
        }

        int slot = m_selected.Slot;
        m_selected = BusRef.Master;
        EditWhole("edit_buslayout",
            edited => BusLayoutModel.RemoveBus((AudioBusLayoutAsset)edited, slot));
        return true;
    }

    // === For tests ===

    /// The tree's rows, indented by depth ("Master\n  Effects\n    Footsteps").
    public string Tree()
    {
        StringBuilder text = new StringBuilder();
        foreach (BusRow row in m_rows)
        {
            if (text.Length != 0)
            {
                _ = text.Append('\n');
            }

            for (int d = 0; d < row.Depth; d++)
            {
                _ = text.Append("  ");
            }

            _ = text.Append(row.Name);
        }

        return text.ToString();
    }

    /// The chosen bus's settings of one group: "Mix", "Filters", "Delay" or "Reverb".
    public PropertyBag? EffectRows(string group) => m_effectRows[GroupOf(group)];

    /// An edit of a row as the grid commits one (`rows` one of the page's bags).
    public void EditRow(PropertyBag rows, string path, Variant value)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // As the grid's commit leaves it.
        rows.SetValue(path, 0, value);
        Committed(rows, path, value);
    }

    public override void OnClose()
    {
        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        if (m_tree != null)
        {
            m_tree.RemoveEventListener(m_menuListener);
            m_tree.Model = null;
        }

        // The grid's sections let go of the rows before they go (the base's outlive these).
        ClearSections();
        m_busRows = null;
        for (int g = 0; g < m_effectRows.Length; g++)
        {
            m_effectRows[g] = null;
        }

        base.OnClose();
    }

    protected override void OnObjectChanged()
    {
        ShowTree();
        ShowBus();
    }

    private static int GroupOf(string group)
    {
        for (int g = 0; g < Groups.Length; g++)
        {
            if (Groups[g] == group)
            {
                return g;
            }
        }

        return 0;
    }

    private static Variant ReadEffect(AudioBusAuthoring bus, string path) => path switch
    {
        "volume" => new Variant((double)bus.Volume),
        "muted" => new Variant(bus.Muted),
        "lowpassHz" => new Variant((double)bus.LowpassHz),
        "highpassHz" => new Variant((double)bus.HighpassHz),
        "delaySeconds" => new Variant((double)bus.DelaySeconds),
        "delayDecay" => new Variant((double)bus.DelayDecay),
        "reverbWet" => new Variant((double)bus.ReverbWet),
        "reverbRoomSize" => new Variant((double)bus.ReverbRoomSize),
        "reverbDamping" => new Variant((double)bus.ReverbDamping),
        _ => new Variant(),
    };

    private static void WriteEffect(AudioBusAuthoring bus, string path, bool flag, float number)
    {
        switch (path)
        {
            case "volume":
                bus.Volume = number;
                break;

            case "muted":
                bus.Muted = flag;
                break;

            case "lowpassHz":
                bus.LowpassHz = number;
                break;

            case "highpassHz":
                bus.HighpassHz = number;
                break;

            case "delaySeconds":
                bus.DelaySeconds = number;
                break;

            case "delayDecay":
                bus.DelayDecay = number;
                break;

            case "reverbWet":
                bus.ReverbWet = number;
                break;

            case "reverbRoomSize":
                bus.ReverbRoomSize = number;
                break;

            case "reverbDamping":
                bus.ReverbDamping = number;
                break;

            default:
                break;
        }
    }

    private void BuildRows()
    {
        m_busRows = new PropertyBag();
        for (int g = 0; g < m_effectRows.Length; g++)
        {
            m_effectRows[g] = new PropertyBag();
        }

        PropertyInfo name = m_busRows.Add("name", PropertyKind.String);
        name.DisplayName = "Name";
        name.Description = "Its own: not a fixed bus's nor another's; its children follow it";

        PropertyInfo parent = m_busRows.Add("parent", PropertyKind.Enum);
        parent.DisplayName = "Parent";
        parent.Description =
            "The bus it mixes into: a fixed one, or a custom one that is not under it";

        foreach (EffectRow effect in Effects)
        {
            PropertyInfo info = m_effectRows[effect.Group]!.Add(effect.Path,
                effect.Flag ? PropertyKind.Bool : PropertyKind.Float);
            info.DisplayName = effect.Shown;
            if (effect.Description.Length != 0)
            {
                info.Description = effect.Description;
            }

            if (!effect.Flag)
            {
                info.HasRange = true;
                info.Min = effect.Min;
                info.Max = effect.Max;
                info.Step = effect.Step;
                info.Hint = "slider";
            }
        }

        foreach (PropertyBag rows in (PropertyBag[])[m_busRows, m_effectRows[0]!,
            m_effectRows[1]!, m_effectRows[2]!, m_effectRows[3]!])
        {
            rows.SetOnCommit(commit =>
            {
                if (commit.After.Count > 0)
                {
                    Committed(rows, commit.Path, commit.After[0]);
                }
            });

            // Add told the grid before the rows' names were set.
            rows.PropertiesChanged();
        }

        AddSection("bus", "Bus", m_busRows);
        for (int g = 0; g < Groups.Length; g++)
        {
            AddSection(Groups[g], Groups[g], m_effectRows[g]!);
        }
    }

    /// The tree from the layout, the chosen bus's row selected.
    private void ShowTree()
    {
        AudioBusLayoutAsset? layout = Layout;
        if (layout == null)
        {
            return;
        }

        m_rows.Clear();
        BusLayoutModel.BusTree(layout, m_rows);

        bool found = false;
        foreach (BusRow row in m_rows)
        {
            found = found || (row.Bus == m_selected);
        }

        if (!found)
        {
            // Gone (removed, an undo): Master.
            m_selected = BusRef.Master;
        }

        m_showing = true;
        m_model.Clear();

        // The last node at each depth.
        List<int> parents = [];
        int chosen = -1;
        foreach (BusRow row in m_rows)
        {
            int parent = ((row.Depth > 0) && ((row.Depth - 1) < parents.Count))
                ? parents[row.Depth - 1]
                : TreeModel.Root;
            int node = m_model.AddNode(parent, row.Name);
            m_model.SetIcon(node, "Editor/Icons/speaker.svg");
            while (parents.Count > row.Depth)
            {
                parents.RemoveAt(parents.Count - 1);
            }

            parents.Add(node);
            if (row.Bus == m_selected)
            {
                chosen = node;
            }
        }

        if (m_tree != null)
        {
            for (int node = 0; node < m_rows.Count; node++)
            {
                m_tree.SetIdExpanded((ItemId)node, true);
            }

            if (chosen >= 0)
            {
                m_tree.SetSelectedIds([(ItemId)chosen]);
            }
        }

        m_showing = false;
        if (m_remove != null)
        {
            m_remove.Enabled = !m_selected.IsFixed;
        }

        SetNotice("cycle", BusLayoutModel.HasBusCycle(layout)
            ? "Some buses are under each other in a loop: the cook refuses the layout until one "
                + "moves to a fixed bus."
            : string.Empty);
    }

    /// The chosen bus's rows: its name and parent shown for a custom one, its values.
    private void ShowBus()
    {
        AudioBusLayoutAsset? layout = Layout;
        if ((layout == null) || (m_busRows == null))
        {
            return;
        }

        AudioBusAuthoring? bus = BusLayoutModel.BusSettings(layout, m_selected);
        if (bus == null)
        {
            return;
        }

        // A custom bus's name and parent; a fixed one has neither to change.
        bool custom = !m_selected.IsFixed;
        PropertyInfo? name = m_busRows.FindInfo("name");
        PropertyInfo? parent = m_busRows.FindInfo("parent");
        if ((name == null) || (parent == null))
        {
            return;
        }

        name.Visible = custom;
        parent.Visible = custom;
        parent.Choices.Clear();
        if (custom)
        {
            List<string> choices = [];
            BusLayoutModel.BusParentChoices(layout, m_selected.Slot, choices);

            long current = 0;
            string own = layout.Custom[m_selected.Slot].Parent;
            for (int i = 0; i < choices.Count; i++)
            {
                parent.AddChoice(choices[i], i);
                if (BusLayoutModel.NamesMatch(choices[i],
                    (own.Length == 0) ? BusLayoutModel.FixedNames[0] : own))
                {
                    current = i;
                }
            }

            m_busRows.PropertiesChanged();
            m_busRows.SetValue("name", 0,
                new Variant(BusLayoutModel.BusName(layout, m_selected)));
            m_busRows.SetValue("parent", 0, new Variant(current));
        }
        else
        {
            m_busRows.PropertiesChanged();
        }

        foreach (EffectRow effect in Effects)
        {
            m_effectRows[effect.Group]!.SetValue(effect.Path, 0, ReadEffect(bus, effect.Path));
        }
    }

    private void Committed(PropertyBag rows, string path, Variant value)
    {
        AudioBusLayoutAsset? layout = Layout;
        if (layout == null)
        {
            return;
        }

        BusRef bus = m_selected;
        if (ReferenceEquals(rows, m_busRows))
        {
            if (bus.IsFixed)
            {
                return;
            }

            if (path == "name")
            {
                string name = value.AsString.Trim();

                // Refused (empty, a fixed bus's, another's): the row shows the name it has.
                int owner = BusLayoutModel.FindBusSlot(layout, name);
                if ((name.Length == 0) || BusLayoutModel.IsFixedBusName(name)
                    || ((owner >= 0) && (owner != bus.Slot)))
                {
                    const string Refused = "cannot name this bus: a name is a bus's own, and "
                        + "not a fixed bus's.";
                    Context.SetStatus(string.Create(CultureInfo.InvariantCulture,
                        $"\"{name}\" {Refused}"));
                    ShowBus();
                    return;
                }

                EditWhole("edit_buslayout", edited =>
                    _ = BusLayoutModel.RenameBus((AudioBusLayoutAsset)edited, bus.Slot, name));
            }
            else if (path == "parent")
            {
                List<string> choices = [];
                BusLayoutModel.BusParentChoices(layout, bus.Slot, choices);

                long index = value.AsInt;
                if ((index < 0) || (index >= choices.Count))
                {
                    return;
                }

                string chosen = choices[(int)index];
                EditWhole("edit_buslayout", edited =>
                    _ = BusLayoutModel.ReparentBus((AudioBusLayoutAsset)edited, bus.Slot,
                        chosen));
            }

            return;
        }

        foreach (EffectRow effect in Effects)
        {
            if (path != effect.Path)
            {
                continue;
            }

            bool flag = value.AsBool;
            float number = (float)value.AsFloat;
            string field = effect.Path;
            EditWhole("edit_buslayout", edited =>
            {
                AudioBusAuthoring? settings =
                    BusLayoutModel.BusSettings((AudioBusLayoutAsset)edited, bus);
                if (settings != null)
                {
                    WriteEffect(settings, field, flag, number);
                }
            });

            return;
        }
    }

    /// The menu of the row at item `item` (-1: the background's) at `at`, where the press was.
    private void ShowMenu(int item, Float2 at)
    {
        if (m_tree == null)
        {
            return;
        }

        // A press on a row chooses it first, so Remove acts on it.
        if (item >= 0)
        {
            ModelIndex index = m_tree.GetItemIndex(item);
            int row = (int)index.InternalId;
            if (index.IsValid && (row >= 0) && (row < m_rows.Count))
            {
                Select(m_rows[row].Bus);
            }
        }

        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        m_menu = new Menu();
        _ = m_menu.AddItem("Add Bus", () => _ = AddBus());
        if (!m_selected.IsFixed)
        {
            _ = m_menu.AddItem("Remove Bus", () => _ = RemoveSelected());
        }

        // `at` is a pointer's, in world space.
        m_menu.Open(m_tree, m_tree.RootNode.ConvertToNodeSpace(at));
    }

    /// A bus's setting as a row: its path, its name, its group (a section of the grid), what it says
    /// of itself, and its range (a number's; a flag has none).
    private readonly struct EffectRow
    {
        internal EffectRow(string path, string shown, int group, string description, double min,
            double max, double step, bool flag = false)
        {
            Path = path;
            Shown = shown;
            Group = group;
            Description = description;
            Min = min;
            Max = max;
            Step = step;
            Flag = flag;
        }

        internal string Path { get; }

        internal string Shown { get; }

        internal int Group { get; }

        internal string Description { get; }

        internal double Min { get; }

        internal double Max { get; }

        internal double Step { get; }

        internal bool Flag { get; }
    }
}
