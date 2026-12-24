using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Input;
using Diligent.Input.Pipeline;
using Diligent.Runtime.Client;
using ItemId = System.UInt64;

namespace Diligent.Editor.Input;

/// An input map on the GUI from its markup (Data/Editor/InputMapPage.xml). The sets and their
/// actions a tree beside the grid; the tree's bar adds a set and removes the chosen row, its search
/// keeping the actions whose name or input matches. The grid shows the chosen set by its fields
/// (FieldPropertySource): its name and priority, then its actions as the grid's list (Add adds to
/// this set), each opening in place to its kind, interaction, bindings and processing, named and
/// summed up in a line by the page (InputMapRows, through the field source's describe hook); an
/// action chosen in the tree opens there. A binding's input is captured by pressing it
/// (InputCaptureEditor, the page reading the devices each frame). Every edit is one undo step. A map
/// the game could not read says so over the rows, and Save refuses it.
public sealed class InputMapEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/InputMapPage.xml";

    /// The grid's section the chosen set's rows are in: its paths are "set/" and the set's own.
    public const string SetSection = "set";

    /// The chosen set's rows; the base's sections let go of them first (ClearSections).
    private readonly FieldPropertySource m_values;

    private readonly TreeModel m_model = new TreeModel();

    /// The tree's rows, by node id.
    private readonly List<TreeRow> m_rows = [];

    /// What the capture editors ask of the page; they borrow it.
    private readonly InputCaptureServices m_capture = new InputCaptureServices();

    /// The markup's: the tree holds it.
    private readonly TreeView? m_tree;

    private int m_set = -1;
    private TreeRow m_chosen = new TreeRow(-1, -1);

    /// Choosing from code: not the user's.
    private bool m_showing;

    private string m_search = string.Empty;

    /// The row listened for (empty: none).
    private string m_listenPath = string.Empty;

    private CaptureFilter m_listenFilter = new CaptureFilter();

    /// It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage and FieldPropertySource.FieldPropertySource, which reflect; see open question 6.")]
    public InputMapEditorPage(EditorContext context, AssetPageServices services, Instance instance)
        : base(context, services, instance, typeof(InputMapAsset), MarkupPath)
    {
        // The map's rows are the chosen set's, beside the tree.
        HideAssetRows();

        m_tree = Find<TreeView>("input-tree");
        Find<ButtonBase>("input-add-set")?.SetOnClick(() => AddSet());
        Find<ButtonBase>("input-remove")?.SetOnClick(() => _ = RemoveChosen());
        Find<TextField>("input-search")?.SetOnTextChanging(text => Search(text.ToString()));
        if (m_tree != null)
        {
            m_tree.Model = m_model;
            m_tree.SetOnSelectionChanged(index =>
            {
                if (m_showing || !index.IsValid)
                {
                    return;
                }

                int node = (int)index.InternalId;
                if ((node < 0) || (node >= m_rows.Count))
                {
                    return;
                }

                TreeRow row = m_rows[node];
                if (row.Action >= 0)
                {
                    ChooseAction(row.Set, row.Action);
                }
                else
                {
                    ChooseSet(row.Set);
                }
            });
        }

        // The capture's questions, answered by the page. The editor asks by the grid's path, the
        // set's section's ("set/Actions.0.Bindings.0.Code"): the page's are the set's own.
        m_capture.Describe = (path, outText) =>
        {
            if (!BindingOf(SetPath(path), out int action, out int binding, out int direction))
            {
                return;
            }

            Binding b = Map!.Sets[m_set].Actions[action].Bindings[binding];
            if (direction < 0)
            {
                BindingNames.DescribeBinding(b, outText);
                return;
            }

            uint[] codes = [b.NegX, b.PosX, b.NegY, b.PosY];
            if (codes[direction] != 0)
            {
                BindingNames.KeyName(codes[direction], outText);
            }
            else
            {
                _ = outText.Append("Not set");
            }
        };

        m_capture.Toggle = path => ToggleListen(SetPath(path));
        m_capture.Listening = path =>
            (m_listenPath.Length != 0) && (m_listenPath == SetPath(path));
        m_capture.Cancel = StopListen;
        if (Grid != null)
        {
            InputCaptureEditor.Register(Grid.Editors, m_capture);
        }

        // The chosen set's rows: its fields, said as the page says them, each edit one undo step.
        m_values = new FieldPropertySource(typeof(ActionSet), 1,
            index => SetAt(m_set),
            apply =>
            {
                int chosen = m_set;
                EditWhole("edit_input", value =>
                {
                    InputMap map = ((InputMapAsset)value).Map;
                    if ((chosen >= 0) && (chosen < map.Sets.Count))
                    {
                        apply(0, map.Sets[chosen]);
                    }
                });
            },
            context.Resources);

        m_values.SetOnDescribe((path, info) =>
        {
            ActionSet? set = SetAt(m_set);
            if (set != null)
            {
                InputMapRows.Describe(set, path, info);
            }
        });

        AddSection(SetSection, "Set", m_values);

        InputMap? map = Map;
        ChooseSet(((map != null) && (map.Sets.Count > 0)) ? 0 : -1);
        ShowValidity();
    }

    // === For tests ===

    /// The set the grid shows (-1: none, an empty map).
    public int ChosenSet => m_set;

    public IPropertySource SetRows => m_values;

    public bool IsListening => m_listenPath.Length != 0;

    public string ListenPath => m_listenPath;

    public InputCaptureServices CaptureServices => m_capture;

    private InputMap? Map => ObjectAs<InputMapAsset>()?.Map;

    /// The set's own path of a grid row's ("set/Actions.0" is "Actions.0").
    public static string SetPath(string gridPath)
    {
        ArgumentNullException.ThrowIfNull(gridPath);

        // "set/"
        int skip = SetSection.Length + 1;
        if (gridPath.StartsWith(SetSection, StringComparison.Ordinal)
            && (gridPath.Length >= skip) && (gridPath[skip - 1] == '/'))
        {
            return gridPath[skip..];
        }

        return gridPath;
    }

    /// Refused while the map is one the game could not read (it says why).
    public override Result Save()
    {
        InputMap? map = Map;
        if ((map != null) && !InputMapValidation.Validate(map, out string error))
        {
            Context.SetStatus(string.Create(CultureInfo.InvariantCulture,
                $"Not saved: the game cannot read this map yet: {error}"));
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        return base.Save();
    }

    public void ChooseSet(int set)
    {
        StopListen();
        m_set = set;
        m_chosen = new TreeRow(set, -1);
        BindSet();
        ShowTree();
    }

    /// The action's set chosen, the action opened in place and brought into view.
    public void ChooseAction(int set, int action)
    {
        if (set != m_set)
        {
            ChooseSet(set);
        }

        m_chosen = new TreeRow(set, action);

        // Opened in place: its list, then it, brought into view.
        PropertyGrid? grid = Grid;
        if (grid != null)
        {
            grid.SetOpen(PropertySections.PathIn(SetSection, "Actions"), true);
            string path = PropertySections.PathIn(SetSection,
                string.Create(CultureInfo.InvariantCulture, $"Actions.{action}"));
            grid.SetOpen(path, true);
            int row = grid.FindRow(path);
            if (row >= 0)
            {
                grid.ScrollToItem(row, ScrollAlign.Start);
            }
        }

        ShowTree();
    }

    /// A set added after the others, chosen.
    public void AddSet()
    {
        InputMap? map = Map;
        if (map == null)
        {
            return;
        }

        string name = string.Empty;
        for (int n = 1; ; n++)
        {
            name = string.Create(CultureInfo.InvariantCulture, $"Set {n}");
            bool taken = false;
            foreach (ActionSet set in map.Sets)
            {
                taken = taken || (set.Name == name);
            }

            if (!taken)
            {
                break;
            }
        }

        EditWhole("edit_input", value =>
        {
            ActionSet set = new ActionSet();
            set.Name = name;
            ((InputMapAsset)value).Map.Sets.Add(set);
        });

        ChooseSet(Map!.Sets.Count - 1);
    }

    /// The tree's chosen row taken out: an action, or a set with its actions.
    public bool RemoveChosen()
    {
        InputMap? map = Map;
        if ((map == null) || (m_chosen.Set < 0) || (m_chosen.Set >= map.Sets.Count))
        {
            return false;
        }

        TreeRow row = m_chosen;
        StopListen();
        m_chosen = new TreeRow(row.Set, -1);
        EditWhole("edit_input", value =>
        {
            List<ActionSet> sets = ((InputMapAsset)value).Map.Sets;
            if (row.Action < 0)
            {
                sets.RemoveAt(row.Set);
            }
            else if (row.Action < sets[row.Set].Actions.Count)
            {
                sets[row.Set].Actions.RemoveAt(row.Action);
            }
        });

        return true;
    }

    /// Keeps the actions whose name or input holds `text` (empty: every one).
    public void Search(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        m_search = text.Trim();
        ShowTree();
    }

    /// Listens for the input of the row `path` (a binding's, or one key of a four-key one), or
    /// stops.
    public void ToggleListen(string path)
    {
        if (m_listenPath == path)
        {
            StopListen();
            return;
        }

        if (!BindingOf(path, out int action, out _, out int direction))
        {
            return;
        }

        m_listenPath = path;

        // What the action's kind takes (one key for a four-key binding's direction).
        m_listenFilter = InputMapEdit.FilterFor(Map!.Sets[m_set].Actions[action].Kind,
            direction >= 0);
        Context.SetStatus(
            "Listening: press the input to bind (click its button again to stop)");

        // The row's editor shows that it listens itself (a refresh here could take its focus).
    }

    /// Lands what the devices gave while listening (the page's frame does it from the shell's
    /// input).
    public void LandCapture(Binding captured)
    {
        bool found = BindingOf(m_listenPath, out int action, out int binding, out int direction);
        int set = m_set;
        StopListen();
        if (!found)
        {
            return;
        }

        EditWhole("edit_input", value => InputMapEdit.ApplyCapture(
            ((InputMapAsset)value).Map, set, action, binding, direction, captured));

        StringBuilder said = new StringBuilder("Bound ");
        BindingNames.DescribeBinding(captured, said);
        Context.SetStatus(said.ToString());
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, dt);
        if (m_listenPath.Length == 0)
        {
            return;
        }

        // The devices read as the game reads them (Escape is a key a game binds: not a cancel).
        Shell.IInputManager? shellInput = host.Shell?.Input;
        if (shellInput == null)
        {
            return;
        }

        ShellInputSource devices = new ShellInputSource(shellInput);
        if (BindingCapture.Capture(devices, m_listenFilter, out Binding captured))
        {
            LandCapture(captured);
        }
    }

    /// The tree's rows, indented ("Gameplay\n  Move\n  Jump").
    public string Tree()
    {
        InputMap? map = Map;
        StringBuilder text = new StringBuilder();
        foreach (TreeRow row in m_rows)
        {
            if (text.Length != 0)
            {
                _ = text.Append('\n');
            }

            ActionSet set = map!.Sets[row.Set];
            _ = (row.Action < 0)
                ? text.Append(set.Name)
                : text.Append(CultureInfo.InvariantCulture,
                    $"  {set.Actions[row.Action].Name}");
        }

        return text.ToString();
    }

    public override void OnClose()
    {
        if (m_tree != null)
        {
            m_tree.Model = null;
        }

        // The grid's rows go first: their capture editors borrow m_capture, which goes before the
        // base lets go of the grid.
        if (Grid != null)
        {
            Grid.Source = null;
        }

        // The grid's sections let go of the rows before they go (the base's outlive these).
        ClearSections();
        base.OnClose();
    }

    protected override void OnObjectChanged()
    {
        // A whole edit, or its undo: the set may be gone.
        InputMap? map = Map;
        if ((map != null) && ((m_set < 0) || (m_set >= map.Sets.Count)))
        {
            m_set = (map.Sets.Count == 0) ? -1 : (map.Sets.Count - 1);
        }

        if ((m_chosen.Set != m_set)
            || ((m_chosen.Action >= 0) && (map != null) && (m_set >= 0)
                && (m_chosen.Action >= map.Sets[m_set].Actions.Count)))
        {
            m_chosen = new TreeRow(m_set, -1);
        }

        BindSet();
        ShowTree();
        ShowValidity();
    }

    private static void Counted(StringBuilder outText, int count, string one, string many) =>
        outText.Append(CultureInfo.InvariantCulture, $"{count} {((count == 1) ? one : many)}");

    private ActionSet? SetAt(int set)
    {
        InputMap? map = Map;
        return ((map != null) && (set >= 0) && (set < map.Sets.Count)) ? map.Sets[set] : null;
    }

    // The set's rows read again (the field source finds the set through its resolver each time).
    private void BindSet() => m_values?.Refresh();

    private void ShowTree()
    {
        InputMap? map = Map;
        if (map == null)
        {
            return;
        }

        m_showing = true;

        // A set the user folded stays folded through the rebuild (a choice, an edit, a search).
        List<int> folded = [];
        if (m_tree != null)
        {
            for (int node = 0; node < m_rows.Count; node++)
            {
                if ((m_rows[node].Action < 0) && !m_tree.IsIdExpanded((ItemId)node))
                {
                    folded.Add(m_rows[node].Set);
                }
            }
        }

        m_model.Clear();
        m_rows.Clear();

        int chosen = -1;
        List<int> shown = [];
        for (int s = 0; s < map.Sets.Count; s++)
        {
            ActionSet set = map.Sets[s];

            // A search keeps the actions whose name or input holds it, and the sets holding one.
            shown.Clear();
            for (int a = 0; a < set.Actions.Count; a++)
            {
                InputAction action = set.Actions[a];
                bool matches = (m_search.Length == 0)
                    || action.Name.Contains(m_search, StringComparison.OrdinalIgnoreCase);
                foreach (Binding binding in action.Bindings)
                {
                    StringBuilder text = new StringBuilder();
                    BindingNames.DescribeBinding(binding, text);
                    matches = matches
                        || text.ToString().Contains(m_search,
                            StringComparison.OrdinalIgnoreCase);
                }

                if (matches)
                {
                    shown.Add(a);
                }
            }

            if ((m_search.Length != 0) && (shown.Count == 0)
                && !set.Name.Contains(m_search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int setNode = m_model.AddNode(TreeModel.Root, set.Name);
            m_model.SetIcon(setNode, "Editor/Icons/Types/InputMapAsset.svg", "cat-scripting");
            m_rows.Add(new TreeRow(s, -1));
            if ((m_chosen.Set == s) && (m_chosen.Action < 0))
            {
                chosen = setNode;
            }

            foreach (int a in shown)
            {
                InputAction action = set.Actions[a];
                int node = m_model.AddNode(setNode, string.Create(CultureInfo.InvariantCulture,
                    $"{action.Name}   {InputMapEdit.KindTitle(action.Kind)}"));
                m_model.SetIcon(node, (action.Kind == ActionKind.Button)
                    ? "Editor/Icons/play.svg"
                    : "Editor/Icons/move.svg");
                m_rows.Add(new TreeRow(s, a));
                if ((m_chosen.Set == s) && (m_chosen.Action == a))
                {
                    chosen = node;
                }
            }
        }

        if (m_tree != null)
        {
            for (int node = 0; node < m_rows.Count; node++)
            {
                if (m_rows[node].Action < 0)
                {
                    m_tree.SetIdExpanded((ItemId)node, !folded.Contains(m_rows[node].Set));
                }
            }

            if (chosen >= 0)
            {
                m_tree.SetSelectedIds([(ItemId)chosen]);
            }
        }

        m_showing = false;
    }

    private void ShowValidity()
    {
        InputMap? map = Map;
        string error = string.Empty;
        bool valid = (map == null) || InputMapValidation.Validate(map, out error);
        SetNotice("invalid", valid
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture,
                $"The game cannot read this map yet: {error}"));

        // What it holds, in a line.
        if (map != null)
        {
            int actions = 0;
            int bindings = 0;
            foreach (ActionSet set in map.Sets)
            {
                foreach (InputAction action in set.Actions)
                {
                    actions++;
                    bindings += action.Bindings.Count;
                }
            }

            StringBuilder holds = new StringBuilder();
            Counted(holds, map.Sets.Count, "set", "sets");
            _ = holds.Append(", ");
            Counted(holds, actions, "action", "actions");
            _ = holds.Append(", ");
            Counted(holds, bindings, "binding", "bindings");
            SetFact("Holds", holds.ToString());
        }
    }

    private void StopListen()
    {
        if (m_listenPath.Length == 0)
        {
            return;
        }

        m_listenPath = string.Empty;

        // A values' refresh: the rows stay, their editors shown again (the one that listened too).
        Grid?.OnValuesChanged();
    }

    /// The binding (and the four-key slot: 0..3, -1 the whole) `path` names in the chosen set.
    private bool BindingOf(string path, out int action, out int binding, out int direction)
    {
        action = 0;
        binding = 0;
        direction = -1;

        ActionSet? set = SetAt(m_set);
        if (set == null)
        {
            return false;
        }

        int a = InputMapRows.IndexAfter(path, "Actions.", out string rest);
        string slot = string.Empty;
        int b = (a >= 0) ? InputMapRows.IndexAfter(rest, "Bindings.", out slot) : -1;
        if ((a < 0) || (b < 0) || (a >= set.Actions.Count)
            || (b >= set.Actions[a].Bindings.Count))
        {
            return false;
        }

        action = a;
        binding = b;
        direction = slot switch
        {
            "NegX" => 0,
            "PosX" => 1,
            "NegY" => 2,
            "PosY" => 3,
            _ => -1,
        };

        return true;
    }

    /// A row of the tree: a set's, or one of its actions'.
    private readonly struct TreeRow
    {
        internal TreeRow(int set, int action)
        {
            Set = set;
            Action = action;
        }

        internal int Set { get; }

        /// -1: the set's row.
        internal int Action { get; }
    }
}
