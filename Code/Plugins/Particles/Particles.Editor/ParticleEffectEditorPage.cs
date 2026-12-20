using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Preview;
using Diligent.Engine.Render;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using static Diligent.Core.Math;
using ItemId = System.UInt64;

namespace Particles;

/// A row of the page's tree: what it stands for.
public enum ParticleRowKind : byte
{
    System,
    Emitter,
    Initializers,
    Behaviors,
    Initializer,
    Behavior,

    /// A system's sub-emitters, after its modules.
    SubEmitters,
    SubEmitter,
}

public readonly struct ParticleTreeRow : IEquatable<ParticleTreeRow>
{
    public ParticleTreeRow(ParticleRowKind kind, int system, int module)
    {
        Kind = kind;
        System = system;
        Module = module;
    }

    public ParticleRowKind Kind { get; }

    public int System { get; }

    /// An initializer's, a behavior's or a sub-emitter's index (-1: not one).
    public int Module { get; }

    public static ParticleTreeRow None => new ParticleTreeRow(ParticleRowKind.System, -1, -1);

    public static bool operator ==(ParticleTreeRow a, ParticleTreeRow b) => a.Equals(b);

    public static bool operator !=(ParticleTreeRow a, ParticleTreeRow b) => !a.Equals(b);

    public bool Equals(ParticleTreeRow other) => (Kind == other.Kind) && (System == other.System)
        && (Module == other.Module);

    public override bool Equals(object? obj) =>
        (obj is ParticleTreeRow other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Kind, System, Module);
}

/// The tree's model: a system's row renamed in place (F2, or Rename on its menu).
public sealed class ParticleTreeModel : TreeModel
{
    private readonly Func<int, bool> m_editable;

    private readonly Func<int, string, bool> m_rename;

    public ParticleTreeModel(Func<int, bool> editable, Func<int, string, bool> rename)
    {
        m_editable = editable;
        m_rename = rename;
    }

    public override bool IsEditable(ModelIndex index) => m_editable((int)index.InternalId);

    public override bool SetData(ModelIndex index, Variant value)
    {
        string name = value.AsString;
        return (name.Length != 0) && m_rename((int)index.InternalId, name);
    }
}

/// A particle effect on the GUI from its markup (the package's Data/Editor/ParticleEffectPage.xml).
/// The effect's systems a tree (each its emitter, its initializers and its behaviors), the live
/// preview beside it, and the grid showing the chosen system by its fields (FieldPropertySource,
/// the user's ruling): its options, each shown where its render mode uses it, its emitter, and its
/// modules as the grid's lists, an add choosing the module's type among those deriving from the
/// list's base, so the page names no module type. A module chosen in the tree opens in place there.
/// Curves and gradients are the toolkit's editors over the particle curve types, registered with
/// the field source. Each system's sub-emitters (the old page had none) are its own, a folder in
/// the tree beside its modules and a list in its rows: each spawns, on this system's particles'
/// births or deaths, into another system it names (a choice of the others by name), named in a line
/// by what sets it off and where it spawns ("On death into Sparks"). The tree's bar adds a system
/// and removes the chosen system (while another remains), module or sub-emitter. Every edit is one
/// undo step: a row's value its own step (the running preview keeps going), a list's change, a
/// system added or removed the whole asset.
///
/// The preview simulates the authored effect itself, so an edit shows at once; when the modules or
/// the systems change it starts again over them, and when what they draw with changes (a texture, a
/// mesh, a material) it binds them again. Its transport plays, pauses and clears it and never writes
/// the effect: the old page's Stop and Play set every system emitting (a sub-emitter's child too,
/// which emits only when spawned) and so changed what was saved. Its speed is the page's alone.
[UnconditionalSuppressMessage("Reliability", "CA1001",
    Justification = "The page's nodes belong to the content's tree, which owns every node the "
        + "markup and the page added to it; OnClose lets go of the rest.")]
public sealed class ParticleEffectEditorPage : AssetObjectPage, IPlaybackPage
{
    public const string MarkupPath = "Editor/ParticleEffectPage.xml";

    /// The grid's section the chosen system's rows are in: its paths are "system/" and the system's
    /// own.
    public const string SystemSection = "system";

    private readonly ParticleTreeModel m_model;

    /// The tree's rows, by node id.
    private readonly List<ParticleTreeRow> m_rows = [];

    /// The systems and modules the preview runs over, and what they draw with, as last seen.
    private readonly List<object?> m_shape = [];
    private readonly List<Guid> m_bindings = [];

    private readonly SerializerFactory m_serializers =
        (stream, mode) => new BinarySerializerContext(stream, mode);

    private readonly PreviewPane? m_pane;

    /// The chosen system's rows; the base's sections let go of them first.
    private FieldPropertySource? m_values;

    /// A tree row's menu.
    private Menu? m_rowMenu;
    private readonly uint m_treeMenuListener;

    /// The markup's: the tree holds it.
    private readonly TreeView? m_tree;

    private int m_system = -1;
    private ParticleTreeRow m_chosen = ParticleTreeRow.None;

    /// Choosing from code: not the user's.
    private bool m_showing;

    private EntityHandle m_emitter = EntityHandle.Invalid;

    /// The effect's references bound, for the preview's drawing (the component borrows it).
    private ParticleEffectResource? m_previewResource;

    private int m_restarts;
    private bool m_paused;
    private bool m_stopped;

    /// The markup's.
    private readonly Label? m_count;

    /// It takes `services`.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public ParticleEffectEditorPage(EditorContext context, AssetPageServices services,
        Instance instance)
        : base(context, services, instance, typeof(ParticleEffectAsset), MarkupPath)
    {
        // The modules' types for the lists' adds, the curves as one value.
        ParticleEditor.RegisterRowTypes();

        // The effect's rows are the chosen system's, beside the tree.
        HideAssetRows();
        m_model = new ParticleTreeModel(
            node => (node >= 0) && (node < m_rows.Count)
                && (m_rows[node].Kind == ParticleRowKind.System),
            (node, name) => (node >= 0) && (node < m_rows.Count)
                && RenameSystem(m_rows[node].System, name));
        m_tree = Find<TreeView>("particle-tree");
        Find<ButtonBase>("particle-add-system")?.SetOnClick(AddSystem);
        Find<ButtonBase>("particle-remove")?.SetOnClick(() => _ = RemoveChosen());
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
                if ((node >= 0) && (node < m_rows.Count))
                {
                    Choose(m_rows[node]);
                }
            });

            // A row's menu (the old page's): what adds, moves, renames or removes there.
            m_treeMenuListener = m_tree.AddEventListener(EventType.ContextMenu, e =>
            {
                Float2 at = ((MouseEvent)e).Position;
                int item = m_tree.ItemAt(at);
                int node = (item >= 0) ? (int)m_tree.GetItemIndex(item).InternalId : m_rows.Count;
                if ((node < 0) || (node >= m_rows.Count))
                {
                    return;
                }

                ShowRowMenu(m_rows[node], m_tree, at);
                e.Handled = true;
            });
        }

        // The chosen system's rows: its fields', its curves and gradients the toolkit's; a value's
        // edit its own step, a list's the whole asset.
        m_values = new FieldPropertySource(typeof(ParticleSystem), 1,
            index => SystemAt(m_system),
            apply => Commit(m_system, apply), context.Resources);
        m_values.SetOnDescribe(DescribeRow);
        AddSection(SystemSection, "System", m_values);

        if (Content != null)
        {
            m_pane = new PreviewPane(Content, Services, "particle.preview")
            {
                OnFrame = FramePreview,
            };

            BindAction(Find<ButtonBase>("particle-restart"), "playback.restart");
            BindAction(Find<ButtonBase>("particle-play"), "playback.play");
            BindAction(Find<ButtonBase>("particle-stop"), "playback.stop");
            m_count = Find<Label>("particle-count");
            Find<Slider>("particle-speed")?.SetOnValueChanging(value =>
                m_pane?.Viewport?.SetTimeScale((float)value));
            BuildPreviewScene();
        }

        ParticleEffect? effect = Effect;
        Choose(new ParticleTreeRow(ParticleRowKind.System,
            ((effect != null) && (effect.SystemCount > 0)) ? 0 : -1, -1));
        FollowEffect();
        ShowFacts();
    }

    /// The system the grid shows (-1: none, an empty effect).
    public int ChosenSystem => m_system;

    /// The effect the page edits; null when the asset did not read.
    public ParticleEffect? Effect => ObjectAs<ParticleEffectAsset>()?.Effect;

    /// The chosen system's rows.
    public IPropertySource? SystemRows => m_values;

    /// How many times the preview started again over a changed set of modules or systems.
    public int PreviewRestarts => m_restarts;

    /// The tree row's menu, while it is open.
    public Menu? RowMenu => ((m_rowMenu != null) && m_rowMenu.IsOpen) ? m_rowMenu : null;

    public bool CanPlay => PreviewInstance != null;

    public bool IsPlaying => !m_paused && !m_stopped;

    /// The system's own path of a grid row's ("system/Emitter.Mode" is "Emitter.Mode").
    public static string SystemPath(string gridPath)
    {
        ArgumentNullException.ThrowIfNull(gridPath);

        // "system/"
        int skip = SystemSection.Length + 1;
        return (gridPath.StartsWith(SystemSection, StringComparison.Ordinal)
            && (gridPath.Length >= skip) && (gridPath[skip - 1] == '/'))
            ? gridPath[skip..]
            : gridPath;
    }

    /// What the tree has chosen: its system shown, and the place it names opened in the grid.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public void Choose(ParticleTreeRow row)
    {
        ParticleEffect? effect = Effect;
        m_system = ((effect != null) && (row.System >= 0) && (row.System < effect.SystemCount))
            ? row.System
            : -1;
        m_chosen = (m_system >= 0) ? row : ParticleTreeRow.None;
        m_values?.Refresh();

        // The place it names opened in place (a list's row: its list, then it) and brought into
        // view.
        string place = PlaceOf(m_chosen);
        if ((Grid != null) && (place.Length != 0))
        {
            if (m_chosen.Module >= 0)
            {
                string list = PlaceOf(new ParticleTreeRow(FolderOf(m_chosen.Kind),
                    m_chosen.System, -1));
                Grid.SetOpen(PropertySections.PathIn(SystemSection, list), true);
            }

            string path = PropertySections.PathIn(SystemSection, place);
            Grid.SetOpen(path, true);
            int found = Grid.FindRow(path);
            if (found >= 0)
            {
                Grid.ScrollToItem(found, ScrollAlign.Start);
            }
        }

        ShowTree();
    }

    /// A system added after the others (the new asset's default one), chosen.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public void AddSystem()
    {
        if (Effect == null)
        {
            return;
        }

        EditWhole("edit_particle",
            edited => _ = ParticleCreators.AddDefaultSystem(((ParticleEffectAsset)edited).Effect));
        Choose(new ParticleTreeRow(ParticleRowKind.System, Effect!.SystemCount - 1, -1));
    }

    /// A system's name, one undo step (its tree row renamed in place, or its Name row).
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public bool RenameSystem(int system, string name)
    {
        ParticleEffect? effect = Effect;
        if ((effect == null) || (system < 0) || (system >= effect.SystemCount)
            || string.IsNullOrEmpty(name) || (m_values == null))
        {
            return false;
        }

        Choose(new ParticleTreeRow(ParticleRowKind.System, system, -1));
        m_values.BeginEdit("Name");

        // One step, as the grid's Name row.
        m_values.CommitEdit("Name", new PropertyWrite(new Variant(name)));
        return true;
    }

    /// Its tree row's name to type (F2; Rename on its menu).
    public bool BeginRename(int system)
    {
        if (m_tree == null)
        {
            return false;
        }

        for (int item = 0; item < m_tree.GetItemCount(); item++)
        {
            int node = (int)m_tree.GetItemIndex(item).InternalId;
            if ((node >= 0) && (node < m_rows.Count)
                && (m_rows[node].Kind == ParticleRowKind.System)
                && (m_rows[node].System == system))
            {
                return m_tree.BeginEdit(item);
            }
        }

        return false;
    }

    /// What the Initializers' or Behaviors' folder adds, by type name, appended.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public void ModuleTypes(ParticleRowKind folder, List<string> outTypes)
    {
        ArgumentNullException.ThrowIfNull(outTypes);

        if (((folder != ParticleRowKind.Initializers) && (folder != ParticleRowKind.Behaviors))
            || (m_values == null))
        {
            return;
        }

        string list = (folder == ParticleRowKind.Initializers) ? "m_initializers" : "m_behaviors";
        List<PropertyInfo> rows = [];
        m_values.GetProperties(string.Empty, rows);
        foreach (PropertyInfo info in rows)
        {
            if (info.Name == list)
            {
                outTypes.AddRange(info.ElementTypes);
            }
        }
    }

    /// A module of `type` added at the end of `folder`'s list, chosen; one step.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public bool AddModule(ParticleTreeRow folder, string type)
    {
        if ((folder.Kind != ParticleRowKind.Initializers)
            && (folder.Kind != ParticleRowKind.Behaviors))
        {
            return false;
        }

        Choose(folder);
        ParticleSystem? system = SystemAt(folder.System);
        if ((system == null) || (m_values == null))
        {
            return false;
        }

        int index = (folder.Kind == ParticleRowKind.Initializers)
            ? system.InitializerCount
            : system.BehaviorCount;
        ListEdit edit = new ListEdit(ListEdit.ListOp.Insert, index)
        {
            ElementType = type,
        };

        ParticleRowKind kind = (folder.Kind == ParticleRowKind.Initializers)
            ? ParticleRowKind.Initializer
            : ParticleRowKind.Behavior;
        if (!m_values.EditList(PlaceOf(folder), edit))
        {
            return false;
        }

        // The new module opened.
        Choose(new ParticleTreeRow(kind, folder.System, index));
        return true;
    }

    /// A module, or a sub-emitter link, moved `by` places in its list, still chosen; one step.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public bool MoveModule(ParticleTreeRow row, int by)
    {
        if ((row.Module < 0) || (row.Kind == ParticleRowKind.System))
        {
            return false;
        }

        ParticleSystem? system = SystemAt(row.System);
        if ((system == null) || (m_values == null))
        {
            return false;
        }

        int count = (row.Kind == ParticleRowKind.Initializer)
            ? system.InitializerCount
            : ((row.Kind == ParticleRowKind.Behavior)
                ? system.BehaviorCount
                : system.SubEmitters.Count);
        int to = row.Module + by;
        if ((to < 0) || (to >= count))
        {
            return false;
        }

        Choose(row);
        if (!m_values.EditList(PlaceOf(new ParticleTreeRow(FolderOf(row.Kind), row.System, -1)),
            new ListEdit(ListEdit.ListOp.Move, row.Module, to)))
        {
            return false;
        }

        // It stays chosen where it went.
        Choose(new ParticleTreeRow(row.Kind, row.System, to));
        return true;
    }

    /// The tree row's menu at `at` over `owner`: a system's Add System, Rename and Delete; a
    /// folder's modules to add by type; a module's Move Up, Move Down and Delete.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public void ShowRowMenu(ParticleTreeRow row, Node owner, Float2 at)
    {
        ArgumentNullException.ThrowIfNull(owner);

        if ((m_rowMenu != null) && m_rowMenu.IsOpen)
        {
            m_rowMenu.Close();
        }

        m_rowMenu = new Menu();
        ParticleEffect? effect = Effect;
        int systems = (effect != null) ? effect.SystemCount : 0;
        switch (row.Kind)
        {
            case ParticleRowKind.System:
                _ = m_rowMenu.AddItem("Add System", AddSystem);
                m_rowMenu.AddItem("Rename", () => _ = BeginRename(row.System)).Shortcut = "F2";
                m_rowMenu.AddSeparator();

                // An effect keeps a system.
                m_rowMenu.AddItem("Delete System", () =>
                {
                    Choose(row);
                    _ = RemoveChosen();
                }).Enabled = systems > 1;
                break;

            case ParticleRowKind.Initializers:
            case ParticleRowKind.Behaviors:
                List<string> types = [];
                ModuleTypes(row.Kind, types);
                foreach (string type in types)
                {
                    _ = m_rowMenu.AddItem($"Add {type}", () => _ = AddModule(row, type));
                }

                break;

            case ParticleRowKind.Initializer:
            case ParticleRowKind.Behavior:
            case ParticleRowKind.SubEmitter:
                _ = m_rowMenu.AddItem("Move Up", () => _ = MoveModule(row, -1));
                _ = m_rowMenu.AddItem("Move Down", () => _ = MoveModule(row, 1));
                m_rowMenu.AddSeparator();
                _ = m_rowMenu.AddItem("Delete", () =>
                {
                    Choose(row);
                    _ = RemoveChosen();
                });
                break;

            default:
                // The emitter is the system's own; a link is added in the grid, where its child is
                // chosen.
                return;
        }

        // `at` is a pointer's, in world space.
        m_rowMenu.Open(owner, owner.RootNode!.ConvertToNodeSpace(at));
    }

    /// The tree's chosen row taken out: a module or a sub-emitter, or a system while another
    /// remains.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public bool RemoveChosen()
    {
        ParticleEffect? effect = Effect;
        if ((effect == null) || (m_chosen.System < 0) || (m_chosen.System >= effect.SystemCount)
            || (m_values == null))
        {
            return false;
        }

        ParticleTreeRow row = m_chosen;
        if (row.Module >= 0)
        {
            // Through the rows, as the grid's own remove: one step.
            m_chosen = new ParticleTreeRow(FolderOf(row.Kind), row.System, -1);
            return m_values.EditList(PlaceOf(m_chosen),
                new ListEdit(ListEdit.ListOp.Remove, row.Module));
        }

        if ((row.Kind != ParticleRowKind.System) || (effect.SystemCount < 2))
        {
            // An effect keeps a system; the emitter and the lists are the system's rows'.
            return false;
        }

        int index = row.System;
        EditWhole("edit_particle",
            edited => ((ParticleEffectAsset)edited).Effect.RemoveSystem(index));
        Choose(new ParticleTreeRow(ParticleRowKind.System,
            System.Math.Min(index, Effect!.SystemCount - 1), -1));
        return true;
    }

    // === For tests ===

    /// The tree's rows, indented ("Sparks\n  Emitter\n  Initializers\n    Lifetime").
    public string Tree()
    {
        ParticleEffect? effect = Effect;
        if (effect == null)
        {
            return string.Empty;
        }

        System.Text.StringBuilder text = new System.Text.StringBuilder();
        foreach (ParticleTreeRow row in m_rows)
        {
            if (text.Length != 0)
            {
                _ = text.Append('\n');
            }

            ParticleSystem? system = effect.GetSystem(row.System);
            switch (row.Kind)
            {
                case ParticleRowKind.System:
                    _ = text.Append(SystemName(system, row.System));
                    break;
                case ParticleRowKind.Emitter:
                    _ = text.Append("  Emitter");
                    break;
                case ParticleRowKind.Initializers:
                    _ = text.Append("  Initializers");
                    break;
                case ParticleRowKind.Behaviors:
                    _ = text.Append("  Behaviors");
                    break;
                case ParticleRowKind.Initializer:
                    _ = text.Append("    ").Append(ModuleName(system?.GetInitializer(row.Module)));
                    break;
                case ParticleRowKind.Behavior:
                    _ = text.Append("    ").Append(ModuleName(system?.GetBehavior(row.Module)));
                    break;
                case ParticleRowKind.SubEmitters:
                    _ = text.Append("  Sub-emitters");
                    break;
                default:
                    _ = text.Append("    ")
                        .Append(LinkName(effect, system!.SubEmitters[row.Module]));
                    break;
            }
        }

        return text.ToString();
    }

    // === IPlaybackPage: the preview's transport, the preview's alone, never the effect's ===

    public void Play()
    {
        ParticleEffectInstance? instance = PreviewInstance;
        if (instance == null)
        {
            return;
        }

        if (m_stopped)
        {
            // From the start.
            instance.Reset();
        }

        m_paused = false;
        m_stopped = false;
        instance.IsActive = true;
    }

    public void Pause()
    {
        ParticleEffectInstance? instance = PreviewInstance;
        if ((instance == null) || m_stopped)
        {
            return;
        }

        m_paused = true;
        instance.IsActive = false;
    }

    /// NOT `Stop`, which the Beef called it: see IPlaybackPage, where CA1716 renamed it.
    public void StopPlayback()
    {
        ParticleEffectInstance? instance = PreviewInstance;
        if (instance == null)
        {
            return;
        }

        // Its particles gone.
        instance.Reset();
        instance.IsActive = false;
        m_paused = false;
        m_stopped = true;
    }

    public void Restart()
    {
        ParticleEffectInstance? instance = PreviewInstance;
        if (instance == null)
        {
            return;
        }

        instance.Reset();
        m_paused = false;
        m_stopped = false;
        instance.IsActive = true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads a system's fields by reflection; the editor is not trimmed.")]
    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);
        ShowTransport();
        DrawEmissionShape();
        m_pane?.Update(dt);
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>
        m_pane?.Render(ref frame);

    public override void OnClose()
    {
        if ((m_rowMenu != null) && m_rowMenu.IsOpen)
        {
            m_rowMenu.Close();
        }

        if (m_tree != null)
        {
            m_tree.RemoveEventListener(m_treeMenuListener);
            m_tree.Model = null;
        }

        DetachPreview();
        m_pane?.Close();
        m_previewResource = null;

        // The grid's sections let go of the rows before they go (the base's outlive these).
        ClearSections();
        m_values = null;
        base.OnClose();
    }

    /// After any edit, its undo or its redo: a name, a module added or taken away, a render mode, a
    /// link: the rows, the tree, the facts, the links' names, the preview.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public void Changed()
    {
        m_values?.Refresh();
        ParticleEffect? effect = Effect;
        if ((effect != null) && (m_chosen.Module >= 0))
        {
            ParticleSystem? system = effect.GetSystem(m_chosen.System);
            int count = 0;
            if (system != null)
            {
                count = m_chosen.Kind switch
                {
                    ParticleRowKind.Initializer => system.InitializerCount,
                    ParticleRowKind.Behavior => system.BehaviorCount,
                    _ => system.SubEmitters.Count,
                };
            }

            if (m_chosen.Module >= count)
            {
                m_chosen = new ParticleTreeRow(FolderOf(m_chosen.Kind), m_chosen.System, -1);
            }
        }

        ShowTree();
        ShowFacts();
        FollowEffect();
    }

    /// A row's value written into system `system`, and the page told: what a row's step does and
    /// undoes.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    public void WriteRow(int system, string path, Variant value)
    {
        ParticleSystem? target = SystemAt(system);
        if (target == null)
        {
            return;
        }

        FieldPropertySource rows = new FieldPropertySource(typeof(ParticleSystem), 1,
            index => target, apply => apply(0, target), Context.Resources);
        rows.WriteValues(0, [path], [value]);
        MarkDirty();
        Changed();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads a system's fields by reflection; the editor is not trimmed.")]
    protected override void OnObjectChanged()
    {
        // A whole edit, or its undo: the system may be gone, and its address moved; the asset read
        // again (written outside the page): the effect itself is another, which the rows find
        // through their resolvers and the preview follows.
        ParticleEffect? effect = Effect;
        int count = (effect != null) ? effect.SystemCount : 0;
        if (m_system >= count)
        {
            m_system = count - 1;
        }

        if (m_chosen.System != m_system)
        {
            m_chosen = new ParticleTreeRow(ParticleRowKind.System, m_system, -1);
        }

        Changed();
    }

    // === Rows ===

    // The grid's place a tree row names in its system (empty: the system's top).
    private static string PlaceOf(ParticleTreeRow row) => row.Kind switch
    {
        ParticleRowKind.Emitter => "Emitter",
        ParticleRowKind.Initializers => "m_initializers",
        ParticleRowKind.Behaviors => "m_behaviors",
        ParticleRowKind.Initializer =>
            string.Create(CultureInfo.InvariantCulture, $"m_initializers.{row.Module}"),
        ParticleRowKind.Behavior =>
            string.Create(CultureInfo.InvariantCulture, $"m_behaviors.{row.Module}"),
        ParticleRowKind.SubEmitters => "SubEmitters",
        ParticleRowKind.SubEmitter =>
            string.Create(CultureInfo.InvariantCulture, $"SubEmitters.{row.Module}"),
        _ => string.Empty,
    };

    // The folder a list's row is in (an initializer's Initializers).
    private static ParticleRowKind FolderOf(ParticleRowKind kind) => kind switch
    {
        ParticleRowKind.Initializer => ParticleRowKind.Initializers,
        ParticleRowKind.Behavior => ParticleRowKind.Behaviors,
        ParticleRowKind.SubEmitter => ParticleRowKind.SubEmitters,
        _ => kind,
    };

    private static string SystemName(ParticleSystem? system, int index) =>
        ((system == null) || (system.Name.Length == 0))
            ? string.Create(CultureInfo.InvariantCulture, $"System {index + 1}")
            : system.Name;

    // A module as the tree names it: its type's [DisplayName], else its name.
    private static string ModuleName(object? module)
    {
        if (module == null)
        {
            return string.Empty;
        }

        Type type = module.GetType();
        DisplayNameAttribute? shown = (DisplayNameAttribute?)Attribute.GetCustomAttribute(type,
            typeof(DisplayNameAttribute));
        return (shown != null) ? shown.Name : type.Name;
    }

    // A sub-emitter as a line: what sets it off and where it spawns ("On death into Sparks").
    private static string LinkName(ParticleEffect effect, SubEmitterLink link)
    {
        string head = link.Trigger switch
        {
            ParticleEventType.OnDeath => "On death into ",
            ParticleEventType.OnBirth => "On birth into ",
            ParticleEventType.Interval => $"Every {link.Every:0.##} s into ",
            _ => $"Every {link.Every:0.##} units into ",
        };
        ParticleSystem? child = effect.GetSystem(link.ChildSystemIndex);
        return head + ((child != null)
            ? SystemName(child, link.ChildSystemIndex)
            : "nothing");
    }

    private static bool Same(List<Guid> a, List<Guid> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    private static bool Same(List<object?> a, List<object?> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (!ReferenceEquals(a[i], b[i]))
            {
                return false;
            }
        }

        return true;
    }

    // The rows' commit: a value edited (the grid's edit open) is a step of its own over that row, so
    // the preview runs on; a list changed, a paste or a revert is the whole asset's.
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    private void Commit(int system, Action<int, object> apply)
    {
        string path = (m_values != null) ? m_values.EditPath : string.Empty;
        if (path.Length == 0)
        {
            EditWhole("edit_particle", edited =>
            {
                ParticleSystem? target = ((ParticleEffectAsset)edited).Effect.GetSystem(system);
                if (target != null)
                {
                    apply(0, target);
                }
            });
            return;
        }

        // The row's value before (the source put its originals back) and after.
        ParticleSystem? current = SystemAt(system);
        if ((current == null) || (m_values == null))
        {
            return;
        }

        Variant before = m_values.GetValue(path, 0);
        apply(0, current);
        Variant after = m_values.GetValue(path, 0);
        _ = Commands.Execute(new ParticleRowEditCommand(this, system, path, before, after));
    }

    // A row as the page says it: a mesh's materials by their slots, the first the whole mesh's; a
    // sub-emitter named by what sets it off and where it spawns, where a choice of the other systems
    // by name (its index alone says nothing).
    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    private void DescribeRow(string path, PropertyInfo info)
    {
        const string Materials = "MaterialRefs.";
        if (path.StartsWith(Materials, StringComparison.Ordinal))
        {
            if (int.TryParse(path[Materials.Length..], CultureInfo.InvariantCulture, out int slot))
            {
                info.DisplayName = (slot == 0)
                    ? "Slot 1 (whole mesh)"
                    : string.Create(CultureInfo.InvariantCulture, $"Slot {slot + 1}");
            }

            return;
        }

        ParticleEffect? effect = Effect;
        ParticleSystem? system = SystemAt(m_system);
        const string Links = "SubEmitters.";
        if ((system == null) || (effect == null) || !path.StartsWith(Links, StringComparison.Ordinal))
        {
            return;
        }

        string rest = path[Links.Length..];
        int dot = rest.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            dot = rest.Length;
        }

        if (!int.TryParse(rest[..dot], CultureInfo.InvariantCulture, out int index)
            || (index < 0) || (index >= system.SubEmitters.Count))
        {
            return;
        }

        if (dot == rest.Length)
        {
            info.DisplayName = LinkName(effect, system.SubEmitters[index]);
            return;
        }

        if (rest[(dot + 1)..] != "ChildSystemIndex")
        {
            return;
        }

        info.Kind = PropertyKind.Enum;
        info.HasRange = false;
        info.Hint = string.Empty;
        info.Choices.Clear();
        info.AddChoice("Nothing", -1);
        for (int s = 0; s < effect.SystemCount; s++)
        {
            if (s != m_system)
            {
                // Never into itself.
                info.AddChoice(SystemName(effect.GetSystem(s), s), s);
            }
        }
    }

    private ParticleSystem? SystemAt(int index) => Effect?.GetSystem(index);

    [RequiresUnreferencedCode("Reads a system's fields by reflection.")]
    private void ShowTree()
    {
        ParticleEffect? effect = Effect;
        if (effect == null)
        {
            return;
        }

        m_showing = true;

        // What the user folded stays folded through the rebuild (a choice, an edit); a row new to
        // the tree opens.
        List<ParticleTreeRow> folded = [];
        if (m_tree != null)
        {
            for (int node = 0; node < m_rows.Count; node++)
            {
                if ((m_rows[node].Module < 0) && !m_tree.IsIdExpanded((ItemId)node))
                {
                    folded.Add(m_rows[node]);
                }
            }
        }

        m_model.Clear();
        m_rows.Clear();
        int chosen = -1;
        for (int s = 0; s < effect.SystemCount; s++)
        {
            ParticleSystem system = effect.GetSystem(s)!;
            int systemNode = AddRow(TreeModel.Root, SystemName(system, s),
                new ParticleTreeRow(ParticleRowKind.System, s, -1), ref chosen);
            m_model.SetIcon(systemNode, "Editor/Icons/Types/ParticleEffectAsset.svg",
                "cat-rendering");
            m_model.SetIcon(AddRow(systemNode, "Emitter",
                new ParticleTreeRow(ParticleRowKind.Emitter, s, -1), ref chosen),
                "Editor/Icons/particles.svg");

            int initializers = AddRow(systemNode, "Initializers",
                new ParticleTreeRow(ParticleRowKind.Initializers, s, -1), ref chosen);
            m_model.SetIcon(initializers, "Editor/Icons/folder.svg");
            for (int i = 0; i < system.InitializerCount; i++)
            {
                _ = AddRow(initializers, ModuleName(system.GetInitializer(i)),
                    new ParticleTreeRow(ParticleRowKind.Initializer, s, i), ref chosen);
            }

            int behaviors = AddRow(systemNode, "Behaviors",
                new ParticleTreeRow(ParticleRowKind.Behaviors, s, -1), ref chosen);
            m_model.SetIcon(behaviors, "Editor/Icons/folder.svg");
            for (int b = 0; b < system.BehaviorCount; b++)
            {
                _ = AddRow(behaviors, ModuleName(system.GetBehavior(b)),
                    new ParticleTreeRow(ParticleRowKind.Behavior, s, b), ref chosen);
            }

            int links = AddRow(systemNode, "Sub-emitters",
                new ParticleTreeRow(ParticleRowKind.SubEmitters, s, -1), ref chosen);
            m_model.SetIcon(links, "Editor/Icons/hierarchy.svg");
            for (int l = 0; l < system.SubEmitters.Count; l++)
            {
                _ = AddRow(links, LinkName(effect, system.SubEmitters[l]),
                    new ParticleTreeRow(ParticleRowKind.SubEmitter, s, l), ref chosen);
            }
        }

        if (m_tree != null)
        {
            for (int node = 0; node < m_rows.Count; node++)
            {
                if (m_rows[node].Module < 0)
                {
                    m_tree.SetIdExpanded((ItemId)node, !folded.Contains(m_rows[node]));
                }
            }

            if (chosen >= 0)
            {
                m_tree.SetSelectedIds([(ItemId)chosen]);
            }
        }

        m_showing = false;
    }

    private int AddRow(int parent, string text, ParticleTreeRow row, ref int chosen)
    {
        int node = m_model.AddNode(parent, text);
        m_rows.Add(row);
        if (row == m_chosen)
        {
            chosen = node;
        }

        return node;
    }

    private void ShowFacts()
    {
        ParticleEffect? effect = Effect;
        if (effect == null)
        {
            return;
        }

        int budget = 0;
        for (int s = 0; s < effect.SystemCount; s++)
        {
            budget += effect.GetSystem(s)!.MaxParticles;
        }

        SetFact("Systems", effect.SystemCount.ToString(CultureInfo.InvariantCulture));
        SetFact("Particle Budget", budget.ToString(CultureInfo.InvariantCulture));
    }

    // === The preview ===

    private Scene? PreviewScene => m_pane?.Viewport?.Scene;

    private ParticleEffectComponentManager? PreviewEffects =>
        PreviewScene?.GetSystem<ParticleEffectComponentManager>();

    /// The preview emitter's component is there to reach.
    private bool HasPreviewComponent
    {
        get
        {
            ParticleEffectComponentManager? effects = PreviewEffects;
            return (effects != null) && m_emitter.IsAssigned && effects.Has(m_emitter);
        }
    }

    private ParticleEffectInstance? PreviewInstance =>
        HasPreviewComponent ? PreviewEffects!.Get(m_emitter).Instance : null;

    private void BuildPreviewScene()
    {
        Scene? scene = PreviewScene;
        if ((scene == null) || (Effect == null) || (m_pane?.Viewport == null))
        {
            return;
        }

        // Particles simulate to show at all.
        m_pane.Viewport.SetSimulationEnabled(true);
        m_emitter = scene.CreateEntity("Emitter");

        // Given the effect by FollowEffect.
        ParticleEffectComponentManager? effects =
            scene.GetSystem<ParticleEffectComponentManager>();
        if (effects != null)
        {
            _ = effects.Add(m_emitter);
        }

        EntityHandle sun = scene.CreateEntity("Sun");
        Transform t = new Transform
        {
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.35f)
                * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -1.05f),
        };

        scene.SetLocalTransform(sun, t);
        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        if (lights != null)
        {
            lights.Add(sun).CastsShadows = false;
        }

        FramePreview();
        m_pane.Show();
    }

    // The preview follows the effect: started again when its modules or systems changed, what they
    // draw with bound again when that changed.
    private void FollowEffect()
    {
        ParticleEffect? effect = Effect;
        if (effect == null)
        {
            return;
        }

        // The effect itself (the asset read again is another), each system and each module by itself
        // and its type (a whole edit remakes them in place, where a new one may stand where an old
        // one stood).
        List<object?> shape = [];
        List<Guid> bindings = [];
        shape.Add(effect);
        for (int s = 0; s < effect.SystemCount; s++)
        {
            ParticleSystem system = effect.GetSystem(s)!;
            shape.Add(system);
            for (int i = 0; i < system.InitializerCount; i++)
            {
                ParticleInitializer? module = system.GetInitializer(i);
                shape.Add(module);
                shape.Add(module?.GetType());
            }

            // The initializers' end.
            shape.Add(null);
            for (int b = 0; b < system.BehaviorCount; b++)
            {
                ParticleBehavior? module = system.GetBehavior(b);
                shape.Add(module);
                shape.Add(module?.GetType());
            }

            // A system's end.
            shape.Add(null);
            bindings.Add(system.TextureRef.Id);
            bindings.Add(system.MeshRef.Id);
            foreach (Ref<Diligent.Materials.Material> material in system.MaterialRefs)
            {
                bindings.Add(material.Id);
            }

            // A system's end.
            bindings.Add(new Guid(system.MaterialRefs.Count, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
        }

        bool reshaped = !Same(shape, m_shape);
        bool rebound = reshaped || !Same(bindings, m_bindings);
        m_shape.Clear();
        m_shape.AddRange(shape);
        m_bindings.Clear();
        m_bindings.AddRange(bindings);

        ParticleEffectComponentManager? effects = PreviewEffects;
        bool component = HasPreviewComponent;
        if (reshaped)
        {
            m_restarts++;

            // A module put straight into a list (the grid's add) has its streams before it runs.
            for (int s = 0; s < effect.SystemCount; s++)
            {
                effect.GetSystem(s)!.DeclareModuleStreams();
            }

            if ((effects != null) && component)
            {
                // Over the authored effect itself (a value edited shows at once); a new instance,
                // its systems' modules being new. It keeps the transport's state.
                effects.SetEffect(m_emitter, effect);
                ParticleEffectInstance? instance = PreviewInstance;
                if (instance != null)
                {
                    instance.IsActive = IsPlaying;
                }
            }
        }

        if (rebound && component)
        {
            RebindPreviewResources();
        }
    }

    // The effect's references bound as the cook's factory binds them, for drawing alone: the
    // simulation keeps the authored effect.
    private void RebindPreviewResources()
    {
        ParticleEffectComponentManager? effects = PreviewEffects;
        ResourceManager? resources = Context.Resources;
        if (!HasPreviewComponent || (effects == null) || (Effect == null))
        {
            return;
        }

        if (resources == null)
        {
            effects.SetRenderResources(m_emitter, null);
            m_previewResource = null;
            return;
        }

        ParticleEffectResource bound = new ParticleEffectResource();
        _ = ParticleEffectSerialization.CloneEffect(Effect, bound.Effect, m_serializers);
        bound.ResolveReferences(resources);
        effects.SetRenderResources(m_emitter, bound);
        m_previewResource = bound;
    }

    // Unhooks the borrowed effect and resource ahead of the page's own teardown.
    private void DetachPreview()
    {
        ParticleEffectComponentManager? effects = PreviewEffects;
        if (!HasPreviewComponent || (effects == null))
        {
            return;
        }

        ref ParticleEffectComponent component = ref effects.Edit(m_emitter);
        component.AttachedResource = null;
        component.Instance = null;
        component.Effect = null;
    }

    private void FramePreview()
    {
        PreviewViewport? preview = m_pane?.Viewport;
        if (preview == null)
        {
            return;
        }

        preview.Camera.Position = new Float3(0.0f, 2.0f, 6.0f);
        preview.Camera.LookAt(new Float3(0.0f, 1.0f, 0.0f));
    }

    // Where the chosen system spawns: its first position initializer's shape.
    private void DrawEmissionShape()
    {
        PreviewViewport? preview = m_pane?.Viewport;
        ParticleSystem? system = SystemAt(m_system);
        if ((preview == null) || !preview.IsValid || (system == null))
        {
            return;
        }

        PositionInitializer? position = null;
        for (int i = 0; i < system.InitializerCount; i++)
        {
            if (system.GetInitializer(i) is PositionInitializer found)
            {
                position = found;
                break;
            }
        }

        if (position == null)
        {
            return;
        }

        EmissionShape shape = position.Shape;
        DebugDraw lines = preview.SceneDebugDraw;
        Color color = new Color(0.30f, 0.85f, 1.0f, 1.0f);
        Float3 at = system.Position;
        Float3 up = new Float3(0.0f, 1.0f, 0.0f);
        float radius = Max(shape.Radius, 0.01f);
        switch (shape.Type)
        {
            case EmissionShapeType.Sphere:
            case EmissionShapeType.Hemisphere:
                lines.DrawWireSphere(at, radius, color);
                break;
            case EmissionShapeType.Box:
                lines.DrawWireBoxCenter(at, shape.Extents, color);
                break;
            case EmissionShapeType.Cone:
                lines.DrawCone(at, up, Max(shape.Radius, 0.5f), Max(shape.Angle, 0.01f), color);
                break;
            case EmissionShapeType.Ring:
            case EmissionShapeType.Circle:
                lines.DrawCircleNormal(at, radius, up, color);
                break;
            case EmissionShapeType.Edge:
                lines.DrawLine(at - new Float3(radius, 0.0f, 0.0f),
                    at + new Float3(radius, 0.0f, 0.0f), color);
                break;
            default:
                lines.DrawCross(at, 0.15f, color);
                break;
        }
    }

    private void ShowTransport()
    {
        if (m_count == null)
        {
            return;
        }

        ParticleEffect? effect = Effect;
        int alive = 0;
        int most = 0;
        for (int s = 0; (effect != null) && (s < effect.SystemCount); s++)
        {
            alive += effect.GetSystem(s)!.AliveCount;
            most += effect.GetSystem(s)!.MaxParticles;
        }

        string state = m_stopped ? "stopped" : (m_paused ? "paused" : "playing");

        // Its width fixed by the sheet; paused says so by its colour, as the Play button does by its
        // icon (a running count beside a word grew and shrank, moving what follows it).
        string text = m_stopped
            ? "Stopped"
            : string.Create(CultureInfo.InvariantCulture, $"{alive} of {most}");
        if (m_count.Text != text)
        {
            m_count.Text = text;
        }

        foreach (string name in new[] { "stopped", "paused", "playing" })
        {
            if (name == state)
            {
                m_count.AddClass(name);
            }
            else
            {
                m_count.RemoveClass(name);
            }
        }
    }
}

/// One row's value edited on the particle page: its value before and after, written back by undo
/// and redo through the page, which follows (the tree, the facts, the preview).
public sealed class ParticleRowEditCommand : EditorCommand
{
    /// Borrowed: the page owns its command stack.
    private readonly ParticleEffectEditorPage m_page;

    private readonly int m_system;

    private readonly string m_path;

    private readonly Variant m_before;

    private readonly Variant m_after;

    public ParticleRowEditCommand(ParticleEffectEditorPage page, int system, string path,
        Variant before, Variant after)
    {
        m_page = page;
        m_system = system;
        m_path = path;
        m_before = before;
        m_after = after;
    }

    public override string TypeId => "edit_particle";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The page writes a system's field by reflection; the editor is not trimmed.")]
    public override bool Execute()
    {
        m_page.WriteRow(m_system, m_path, m_after);
        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The page writes a system's field by reflection; the editor is not trimmed.")]
    public override void Undo() => m_page.WriteRow(m_system, m_path, m_before);
}
