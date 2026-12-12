using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Input;
using Diligent.Input.Pipeline;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Input.Tests;

/// The input map page's registration, its edits as pure functions over the map (the capture
/// landing, a fresh binding, the listen filter), what its grid says of a set's rows, and the page
/// over its markup with no host: the tree, an action opened in place, each edit one undo step, the
/// capture, and a map the game could not read.
public class InputMapEditTests
{
    [Fact]
    public void RegisteringRoutesInputMapAssetToTheFactory()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        InputEditor.Register(context, none);

        IEditorPageFactory? found = context.Pages.FindFactory(typeof(InputMapAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(InputMapAsset), found.PrimaryType);
    }

    [Fact]
    public void LookupsAreGuardedAndFreshBindingsFollowTheKind()
    {
        InputMapAsset asset = new InputMapAsset();
        asset.SeedDefaultContent();

        InputMap map = asset.Map;
        Assert.NotNull(InputMapEdit.SetAt(map, 0));
        Assert.Null(InputMapEdit.SetAt(map, 1));
        Assert.Equal("Fire", InputMapEdit.ActionAt(map, 0, 3)!.Name);
        Assert.Null(InputMapEdit.ActionAt(map, 0, 4));
        Assert.False(InputMapEdit.HasBinding(map, 0, 0, 0));

        InputAction move = InputMapEdit.ActionAt(map, 0, 0)!;
        move.Bindings.Add(InputMapEdit.FreshBinding(move.Kind));
        Assert.True(InputMapEdit.HasBinding(map, 0, 0, 0));
        Assert.Equal(BindingSource.GamepadStick, move.Bindings[0].Source);
        Assert.Equal(BindingSource.Key, InputMapEdit.FreshBinding(ActionKind.Button).Source);
    }

    [Fact]
    public void CyclingTheSourceWalksTheValidListOnAFreshBinding()
    {
        List<BindingSource> valid = [];
        BindingNames.ValidSources(ActionKind.Button, valid);
        Assert.True(valid.Count >= 2);

        Binding binding = new Binding
        {
            Source = valid[0],
            Scale = 7.0f,
        };

        Binding next = InputMapEdit.CycleSource(ActionKind.Button, binding);
        Assert.Equal(valid[1], next.Source);

        // The source specifics reset.
        Assert.Equal(1.0f, next.Scale);

        // The last wraps to the first.
        Binding last = new Binding
        {
            Source = valid[^1],
        };

        Assert.Equal(valid[0], InputMapEdit.CycleSource(ActionKind.Button, last).Source);
    }

    [Fact]
    public void TheListenFilterFollowsTheActionKind()
    {
        CaptureFilter button = InputMapEdit.FilterFor(ActionKind.Button, false);
        Assert.True(button.Keys);
        Assert.True(button.MouseButtons);
        Assert.True(button.GamepadButtons);
        Assert.False(button.GamepadAxes);
        Assert.False(button.GamepadSticks);

        CaptureFilter axis = InputMapEdit.FilterFor(ActionKind.Axis1D, false);
        Assert.True(axis.Keys);
        Assert.True(axis.GamepadAxes);
        Assert.False(axis.GamepadSticks);

        CaptureFilter stick = InputMapEdit.FilterFor(ActionKind.Axis2D, false);
        Assert.False(stick.Keys);
        Assert.False(stick.MouseButtons);
        Assert.False(stick.GamepadButtons);
        Assert.True(stick.GamepadSticks);

        CaptureFilter direction = InputMapEdit.FilterFor(ActionKind.Axis2D, true);
        Assert.True(direction.Keys);
        Assert.False(direction.MouseButtons);
        Assert.False(direction.GamepadButtons);
    }

    [Fact]
    public void ACaptureLandsInTheBindingOrOneCompositeDirection()
    {
        InputMapAsset asset = new InputMapAsset();
        asset.SeedDefaultContent();

        InputMap map = asset.Map;
        InputAction jump = InputMapEdit.ActionAt(map, 0, 2)!;
        jump.Bindings.Add(InputMapEdit.FreshBinding(ActionKind.Button));

        Binding captured = new Binding
        {
            Source = BindingSource.MouseButton,
            Code = 3,
        };

        InputMapEdit.ApplyCapture(map, 0, 2, 0, -1, captured);
        Assert.Equal(BindingSource.MouseButton, jump.Bindings[0].Source);
        Assert.Equal(3u, jump.Bindings[0].Code);

        InputAction move = InputMapEdit.ActionAt(map, 0, 0)!;
        move.Bindings.Add(new Binding
        {
            Source = BindingSource.Composite2D,
        });

        Binding key = new Binding
        {
            Code = 42,
        };

        InputMapEdit.ApplyCapture(map, 0, 0, 0, 3, key);
        Assert.Equal(BindingSource.Composite2D, move.Bindings[0].Source);
        Assert.Equal(42u, move.Bindings[0].PosY);
        Assert.Equal(0u, move.Bindings[0].NegX);

        // Out of range slots are ignored.
        InputMapEdit.ApplyCapture(map, 0, 0, 5, -1, key);
        InputMapEdit.ApplyCapture(map, 9, 0, 0, -1, key);
        Assert.Single(move.Bindings);
    }

    [Fact]
    public void AnActionByItsNameAndALineABindingByItsSourceItsSettingsBySource()
    {
        ActionSet set = new ActionSet();
        InputAction move = new InputAction
        {
            Name = "Move",
            Kind = ActionKind.Axis2D,
        };

        Binding keys = new Binding
        {
            Source = BindingSource.Composite2D,
            NegX = 'A',
        };

        move.Bindings.Add(keys);
        set.Actions.Add(move);

        PropertyInfo action = new PropertyInfo();
        InputMapRows.Describe(set, "Actions.0", action);
        Assert.Equal("Move", action.DisplayName);
        Assert.StartsWith(InputMapEdit.KindTitle(ActionKind.Axis2D), action.Summary,
            StringComparison.Ordinal);

        PropertyInfo binding = new PropertyInfo();
        InputMapRows.Describe(set, "Actions.0.Bindings.0", binding);
        Assert.Equal(InputMapEdit.SourceTitle(BindingSource.Composite2D), binding.DisplayName);
        Assert.NotEqual(string.Empty, binding.Summary);

        // An Axis2D takes four keys.
        Assert.DoesNotContain("not taken", binding.Summary, StringComparison.Ordinal);

        // A binding whose source the action's kind does not take says so on its own row.
        InputAction jump = new InputAction
        {
            Name = "Jump",
            Kind = ActionKind.Button,
        };

        // Four keys on a button.
        jump.Bindings.Add(keys);
        set.Actions.Add(jump);

        PropertyInfo wrong = new PropertyInfo();
        InputMapRows.Describe(set, "Actions.1.Bindings.0", wrong);
        Assert.Contains("(not taken by a ", wrong.Summary, StringComparison.Ordinal);
        set.Actions.RemoveAt(set.Actions.Count - 1);

        // A four-key binding: its keys shown and captured, its single input and dead zone not.
        PropertyInfo left = new PropertyInfo();
        PropertyInfo code = new PropertyInfo();
        PropertyInfo deadZone = new PropertyInfo();
        InputMapRows.Describe(set, "Actions.0.Bindings.0.NegX", left);
        InputMapRows.Describe(set, "Actions.0.Bindings.0.Code", code);
        InputMapRows.Describe(set, "Actions.0.Bindings.0.DeadZone", deadZone);
        Assert.True(left.Visible);
        Assert.Equal("Left", left.DisplayName);
        Assert.Equal(InputMapRows.InputCodeHint, left.Hint);
        Assert.False(code.Visible);
        Assert.False(deadZone.Visible);

        // When it fires: closed, the choice and its time; its seconds only for a hold or a tap,
        // named by which.
        PropertyInfo fires = new PropertyInfo();
        PropertyInfo firesKind = new PropertyInfo();
        PropertyInfo seconds = new PropertyInfo();
        for (long v = 0; v < 4; v++)
        {
            firesKind.AddChoice("raw", v);
        }

        InputMapRows.Describe(set, "Actions.0.Interaction", fires);
        InputMapRows.Describe(set, "Actions.0.Interaction.Kind", firesKind);
        InputMapRows.Describe(set, "Actions.0.Interaction.Seconds", seconds);
        Assert.Equal("Interaction", fires.DisplayName);
        Assert.Equal("On press", fires.Summary);
        Assert.Equal("On press", firesKind.Choices[0].Name);
        Assert.Equal("Double tap", firesKind.Choices[3].Name);
        Assert.False(seconds.Visible);

        move.Interaction.Kind = InteractionKind.Hold;
        move.Interaction.Seconds = 0.5f;

        PropertyInfo held = new PropertyInfo();
        PropertyInfo heldSeconds = new PropertyInfo();
        InputMapRows.Describe(set, "Actions.0.Interaction", held);
        InputMapRows.Describe(set, "Actions.0.Interaction.Seconds", heldSeconds);
        Assert.Equal("Hold for 0.50s", held.Summary);
        Assert.True(heldSeconds.Visible);
        Assert.Equal("Hold For", heldSeconds.DisplayName);

        // Processing, named and bounded.
        PropertyInfo curve = new PropertyInfo();
        PropertyInfo snap = new PropertyInfo();
        InputMapRows.Describe(set, "Actions.0.Processors.ResponseExponent", curve);
        InputMapRows.Describe(set, "Actions.0.Processors.Snap", snap);
        Assert.Equal("Curve", curve.DisplayName);
        Assert.True(System.Math.Abs(curve.Min - 0.1) < 1e-9);
        Assert.True(System.Math.Abs(curve.Max - 5.0) < 1e-9);
        Assert.Equal("Snap on Reverse", snap.DisplayName);

        // The sources offered: only what the action's kind takes.
        PropertyInfo source = new PropertyInfo();
        for (long v = 0; v < 16; v++)
        {
            source.AddChoice("raw", v);
        }

        InputMapRows.Describe(set, "Actions.0.Bindings.0.Source", source);

        List<BindingSource> valid = [];
        BindingNames.ValidSources(ActionKind.Axis2D, valid);
        Assert.Equal(valid.Count, source.Choices.Count);
        foreach (PropertyChoice choice in source.Choices)
        {
            Assert.NotEqual("raw", choice.Name);
        }
    }

    [Fact]
    public void TheSetsAndTheirActionsATreeTheChosenSetsRowsInTheGrid()
    {
        using PageFixture f = new PageFixture();
        Assert.False(f.Page.LoadFailed);
        Assert.Equal("Gameplay\n  Move\n  Jump\nMenu\n  Back", f.Page.Tree());
        Assert.StartsWith("2 sets, 3 actions, ", f.Page.Fact("Holds"), StringComparison.Ordinal);
        Assert.Equal(0, f.Page.ChosenSet);
        Assert.Equal("Gameplay", f.Text("Name"));

        Assert.True(f.Info("Actions", "0", out string shown, out string summary));
        Assert.Equal("Move", shown);
        Assert.NotEqual(string.Empty, summary);

        // An action's rows: its interaction right after its kind.
        List<PropertyInfo> rows = [];
        f.Page.SetRows.GetProperties("Actions.0", rows);
        Assert.Equal(5, rows.Count);
        Assert.Equal("Kind", rows[1].Name);
        Assert.Equal("Interaction", rows[2].Name);
        Assert.Equal("Bindings", rows[3].Name);

        // An action chosen in the tree: its set shown, it and its list opened in place.
        f.Page.ChooseAction(1, 0);
        Assert.Equal(1, f.Page.ChosenSet);
        Assert.Equal("Menu", f.Text("Name"));

        // The grid's own rows, by its paths (the set's section's: "set/..."): open, the action's
        // bindings listed under it.
        PropertyGrid? grid = f.Page.Grid;
        Assert.NotNull(grid);
        Assert.True(grid.IsOpen("set/Actions"));
        Assert.True(grid.IsOpen("set/Actions.0"));
        Assert.True(grid.FindRow("set/Actions.0") >= 0);
        Assert.True(grid.FindRow("set/Actions.0.Bindings") >= 0);

        // The search keeps the actions whose name or input matches, and their sets.
        f.Page.Search("jump");
        Assert.Equal("Gameplay\n  Jump", f.Page.Tree());
        f.Page.Search(string.Empty);
        Assert.Equal("Gameplay\n  Move\n  Jump\nMenu\n  Back", f.Page.Tree());
    }

    /// The search filters as it is typed, as every other search does, not on Enter or the focus
    /// leaving.
    [Fact]
    public void TheSearchFiltersAsItIsTyped()
    {
        using PageFixture f = new PageFixture();
        SceneRoot root = new SceneRoot(new GUIContext())
        {
            Size = new Float2(1000.0f, 700.0f),
        };

        _ = root.AddChild(f.Page.Content);
        root.UpdateLayout();

        TextField? search = f.Page.Content.FindElement("input-search") as TextField;
        Assert.NotNull(search);
        root.EventDispatcher.FocusNode = search;
        _ = root.EventDispatcher.InjectText("jump");

        // Filtered at once, nothing committed.
        Assert.Equal("Gameplay\n  Jump", f.Page.Tree());
        root.RemoveChild(f.Page.Content);
    }

    [Fact]
    public void ARowsEditAnAddedSetAndARemovedActionEachOneUndoStep()
    {
        using PageFixture f = new PageFixture();
        f.Edit("Actions.1.Name", new Variant("Leap"));
        Assert.Equal("Leap", f.Map.Sets[0].Actions[1].Name);
        Assert.Equal("Gameplay\n  Move\n  Leap\nMenu\n  Back", f.Page.Tree());
        Assert.True(f.Page.IsDirty);
        f.Page.Commands.Undo();
        Assert.Equal("Jump", f.Map.Sets[0].Actions[1].Name);

        f.Page.AddSet();
        Assert.Equal(3, f.Map.Sets.Count);
        Assert.Equal("Set 1", f.Map.Sets[2].Name);
        Assert.Equal(2, f.Page.ChosenSet);
        f.Page.Commands.Undo();
        Assert.Equal(2, f.Map.Sets.Count);

        // The set shown gone: the last one.
        Assert.Equal(1, f.Page.ChosenSet);

        f.Page.ChooseAction(0, 0);
        Assert.True(f.Page.RemoveChosen());
        Assert.Single(f.Map.Sets[0].Actions);
        Assert.Equal("Gameplay\n  Jump\nMenu\n  Back", f.Page.Tree());
        f.Page.Commands.Undo();
        Assert.Equal(2, f.Map.Sets[0].Actions.Count);
    }

    [Fact]
    public void ASetFoldedInTheTreeStaysFoldedWhenAnotherIsChosen()
    {
        using PageFixture f = new PageFixture();
        TreeView? tree = f.Page.Content.FindElement("input-tree") as TreeView;
        Assert.NotNull(tree);

        // Gameplay.
        Assert.True(tree.IsIdExpanded(0));
        tree.SetIdExpanded(0, false);
        f.Page.ChooseSet(1);
        Assert.False(tree.IsIdExpanded(0));

        // An edit rebuilds the tree.
        f.Edit("Name", new Variant("Menus"));
        Assert.False(tree.IsIdExpanded(0));
    }

    [Fact]
    public void ASetAddedAndUndoneAfterARowsEditKeepsThatEdit()
    {
        // The whole edit's before is the map as it is, not as the base page's own last step left
        // it.
        using PageFixture f = new PageFixture();
        f.Edit("Actions.1.Name", new Variant("Leap"));
        f.Page.AddSet();
        Assert.Equal(3, f.Map.Sets.Count);
        f.Page.Commands.Undo();
        Assert.Equal(2, f.Map.Sets.Count);
        Assert.Equal("Leap", f.Map.Sets[0].Actions[1].Name);
    }

    [Fact]
    public void ABindingsInputListenedForAndLandedAsOneUndoStepAFourKeyOneByItsKey()
    {
        using PageFixture f = new PageFixture();
        InputCaptureServices capture = f.Page.CaptureServices;

        // The editor asks by the grid's paths. What the input's button says: Jump's key, and a
        // four-key binding's keys one at a time.
        System.Text.StringBuilder jumpKey = new System.Text.StringBuilder();
        BindingNames.DescribeBinding(f.Map.Sets[0].Actions[1].Bindings[0], jumpKey);
        Assert.Equal(jumpKey.ToString(), Described(capture, "set/Actions.1.Bindings.0.Code"));
        Assert.NotEqual(string.Empty, jumpKey.ToString());

        SetBinding(f.Map, 0, 0, 0, b =>
        {
            b.PosY = 'W';
            return b;
        });

        System.Text.StringBuilder keyName = new System.Text.StringBuilder();
        BindingNames.KeyName('W', keyName);
        Assert.Equal(keyName.ToString(), Described(capture, "set/Actions.0.Bindings.0.PosY"));
        Assert.Equal("Not set", Described(capture, "set/Actions.0.Bindings.0.NegX"));

        SetBinding(f.Map, 0, 0, 0, b =>
        {
            b.PosY = 0;
            return b;
        });

        // Jump's key.
        capture.Toggle!("set/Actions.1.Bindings.0.Code");
        Assert.True(f.Page.IsListening);
        Assert.True(capture.Listening!("set/Actions.1.Bindings.0.Code"));
        Assert.False(capture.Listening("set/Actions.0.Bindings.0.Code"));

        Binding captured = new Binding
        {
            Source = BindingSource.MouseButton,
            Code = 3,
        };

        f.Page.LandCapture(captured);
        Assert.False(f.Page.IsListening);
        Assert.Equal(BindingSource.MouseButton, f.Map.Sets[0].Actions[1].Bindings[0].Source);
        Assert.Equal(3u, f.Map.Sets[0].Actions[1].Bindings[0].Code);

        // Move's four keys: Up only.
        capture.Toggle("set/Actions.0.Bindings.0.PosY");
        f.Page.LandCapture(new Binding
        {
            Code = 42,
        });

        Assert.Equal(42u, f.Map.Sets[0].Actions[0].Bindings[0].PosY);
        Assert.Equal(BindingSource.Composite2D, f.Map.Sets[0].Actions[0].Bindings[0].Source);

        // Toggled twice: stops; a path naming no binding: never listens.
        capture.Toggle("set/Actions.1.Bindings.0.Code");
        capture.Toggle("set/Actions.1.Bindings.0.Code");
        Assert.False(f.Page.IsListening);
        capture.Toggle("set/Actions.9.Bindings.0.Code");
        Assert.False(f.Page.IsListening);

        f.Page.Commands.Undo();
        f.Page.Commands.Undo();
        Assert.Equal(BindingSource.Key, f.Map.Sets[0].Actions[1].Bindings[0].Source);
        Assert.Equal(0u, f.Map.Sets[0].Actions[0].Bindings[0].PosY);
    }

    [Fact]
    public void ABindingsGamepadIsAChoiceAnyOrAPadByItsNumber()
    {
        ActionSet set = new ActionSet();
        InputAction fire = new InputAction
        {
            Name = "Fire",
        };

        fire.Bindings.Add(new Binding
        {
            Source = BindingSource.GamepadButton,
        });

        set.Actions.Add(fire);

        PropertyInfo device = new PropertyInfo();
        InputMapRows.Describe(set, "Actions.0.Bindings.0.Device", device);
        Assert.True(device.Visible);
        Assert.Equal(PropertyKind.Enum, device.Kind);
        Assert.Equal(5, device.Choices.Count);
        Assert.Equal("Any", device.Choices[0].Name);
        Assert.Equal(-1, device.Choices[0].Value);
        Assert.Equal("1", device.Choices[1].Name);
        Assert.Equal(0, device.Choices[1].Value);

        // Chosen through the grid's rows: the binding's device its index.
        using PageFixture f = new PageFixture();

        // Menu's Back.
        f.Page.ChooseAction(1, 0);
        SetBinding(f.Map, 1, 0, 0, b =>
        {
            b.Source = BindingSource.GamepadButton;
            return b;
        });

        f.Edit("Actions.0.Bindings.0.Device", new Variant(2L));
        Assert.Equal(2, f.Map.Sets[1].Actions[0].Bindings[0].Device);
        f.Edit("Actions.0.Bindings.0.Device", new Variant(-1L));
        Assert.Equal(-1, f.Map.Sets[1].Actions[0].Bindings[0].Device);
    }

    [Fact]
    public void AMapTheGameCannotReadSaysSoAndSaveRefusesIt()
    {
        using PageFixture f = new PageFixture();
        Assert.Equal(string.Empty, f.Page.Notice("invalid"));

        // A stick on a button.
        f.Page.ChooseAction(0, 1);
        f.Edit("Actions.1.Kind", new Variant((long)ActionKind.Axis2D));
        Assert.NotEqual(string.Empty, f.Page.Notice("invalid"));
        Assert.True(f.Page.Save().IsError);
        f.Page.Commands.Undo();
        Assert.Equal(string.Empty, f.Page.Notice("invalid"));
    }

    // A touch stick's radius is normalised, as the runtime reads it (the touch's offset from its
    // anchor, a fraction of the screen, over the radius) and as the touch regions are: its row is
    // bounded and said the same way, not in pixels (a typed 100 saturated every touch).
    [Fact]
    public void ATouchSticksRadiusIsAFractionOfTheScreenAsItsAreaIs()
    {
        ActionSet set = new ActionSet();
        InputAction look = new InputAction
        {
            Name = "Look",
            Kind = ActionKind.Axis2D,
        };

        Binding stick = new Binding
        {
            Source = BindingSource.TouchStick,
        };

        look.Bindings.Add(stick);
        set.Actions.Add(look);

        PropertyInfo radius = new PropertyInfo();
        InputMapRows.Describe(set, "Actions.0.Bindings.0.StickRadius", radius);

        PropertyInfo area = new PropertyInfo();
        InputMapRows.Describe(set, "Actions.0.Bindings.0.RegionX", area);
        Assert.True(radius.Visible);
        Assert.True(radius.HasRange);
        Assert.Equal(area.Min, radius.Min);
        Assert.Equal(area.Max, radius.Max);
        Assert.Equal(area.Step, radius.Step);
        Assert.Contains("fraction of the screen", radius.Description,
            StringComparison.OrdinalIgnoreCase);

        // The default sits in the range.
        Assert.True(stick.StickRadius <= radius.Max);
    }

    /// What the capture editor's button would say for `path`.
    private static string Described(InputCaptureServices capture, string path)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        capture.Describe!(path, text);
        return text.ToString();
    }

    /// A binding read, changed and written back: a C# List hands out a copy of its struct, where
    /// the Beef's indexer gave a reference.
    private static void SetBinding(InputMap map, int set, int action, int binding,
        Func<Binding, Binding> change)
    {
        List<Binding> bindings = map.Sets[set].Actions[action].Bindings;
        bindings[binding] = change(bindings[binding]);
    }

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A scratch project holding one input map: Gameplay (Move: four keys and a stick; Jump: a key)
    /// and Menu (Back: a key), open in the page.
    private sealed class PageFixture : IDisposable
    {
        private const string Dir = "scratch_input_map_page";

        internal PageFixture()
        {
            // The instance's type, written and read back.
            InputPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Instance? instance = Project.SourceDb.RootGroup.CreateInstance("Controls",
                typeof(InputMapAsset).FullName!);
            Assert.NotNull(instance);

            InputMapAsset asset = new InputMapAsset();
            ActionSet gameplay = new ActionSet
            {
                Name = "Gameplay",
            };

            InputAction move = new InputAction
            {
                Name = "Move",
                Kind = ActionKind.Axis2D,
            };

            move.Bindings.Add(new Binding
            {
                Source = BindingSource.Composite2D,
            });

            move.Bindings.Add(InputMapEdit.FreshBinding(ActionKind.Axis2D));
            gameplay.Actions.Add(move);

            InputAction jump = new InputAction
            {
                Name = "Jump",
            };

            jump.Bindings.Add(InputMapEdit.FreshBinding(ActionKind.Button));
            gameplay.Actions.Add(jump);
            asset.Map.Sets.Add(gameplay);

            ActionSet menu = new ActionSet
            {
                Name = "Menu",
            };

            InputAction back = new InputAction
            {
                Name = "Back",
            };

            back.Bindings.Add(InputMapEdit.FreshBinding(ActionKind.Button));
            menu.Actions.Add(back);
            asset.Map.Sets.Add(menu);
            Assert.True(instance.WriteObject(asset).IsOk);

            Page = new InputMapEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal InputMapEditorPage Page { get; }

        internal InputMap Map => ((InputMapAsset)Page.AssetObject!).Map;

        /// What the set's rows list under `parent`: the row named `name`'s display name and
        /// summary; false when there is none.
        internal bool Info(string parent, string name, out string outShown, out string outSummary)
        {
            outShown = string.Empty;
            outSummary = string.Empty;

            List<PropertyInfo> rows = [];
            Page.SetRows.GetProperties(parent, rows);
            foreach (PropertyInfo info in rows)
            {
                if (info.Name != name)
                {
                    continue;
                }

                outShown = info.ShownName;
                outSummary = info.Summary;
                return true;
            }

            return false;
        }

        internal void Edit(string path, Variant value)
        {
            Page.SetRows.BeginEdit(path);
            Page.SetRows.CommitEdit(path, new PropertyWrite(value));
        }

        internal string Text(string path) => Page.SetRows.GetValue(path, 0).AsString;

        public void Dispose()
        {
            Page.OnClose();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
