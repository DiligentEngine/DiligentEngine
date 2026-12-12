using System.Globalization;
using System.Text;
using Diligent.Editor.Core;
using Diligent.GUI;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// The menu bar generated from the action registry: menus in first-appearance order or the
/// declared one, items by order band with separators and their chords, nested paths as submenus,
/// leading list-driven items, enabled and checked as the registry answers when a menu (or a
/// submenu) opens, a click executing through the registry, the bar built again on a registration
/// and on a rebind, and a bar that is disposed leaving nothing behind.
public class ActionMenusTests
{
    [Fact]
    public void TheBarIsGeneratedFromTheRegistry()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        int saves = 0;
        bool dirty = false;
        bool grid = false;
        bool running = false;

        EditorActionDeclaration save = Declare("file.save", "Save", "File/Save", 100);
        save.Enabled = _ => dirty;
        save.Execute = _ => saves++;
        save.Shortcut = EditorShortcut.Of("ctrl-s");
        Assert.True(actions.Register(save));
        Assert.True(actions.Register(Declare("file.exit", "Exit", "File/Exit", 300)));
        Assert.True(actions.Register(Declare("edit.undo", "Undo", "Edit/Undo", 100)));
        Assert.True(actions.Register(Declare("file.saveAs", "Save As...", "File/Save As...", 101)));

        EditorActionDeclaration stop = Declare("scene.sim.stop", "Stop", "Scene/Simulate/Stop",
            101);
        stop.Enabled = _ => running;
        Assert.True(actions.Register(stop));
        Assert.True(actions.Register(
            Declare("scene.sim.start", "Start", "Scene/Simulate/Start", 100)));

        EditorActionDeclaration toggle = Declare("scene.grid", "Grid", "Scene/Grid", 200);
        toggle.Checked = _ => grid;
        Assert.True(actions.Register(toggle));

        // Not in the bar.
        Assert.True(actions.Register(Declare("hidden.one", "No menu", string.Empty, 0)));

        MenusBed bed = new MenusBed();
        using ActionMenuBar menus = new ActionMenuBar(bed.Bar, actions);
        Assert.Equal(3, bed.Bar.MenuCount);
        Assert.Equal("File", bed.Title(0));
        Assert.Equal("Edit", bed.Title(1));
        Assert.Equal("Scene", bed.Title(2));

        // File: the 100 band (Save, Save As...), a separator, the 300 band (Exit).
        Assert.Equal("Save|Save As...|-|Exit", MenuRows.Labels(bed.Bar.MenuAt(0)!));
        Assert.Equal("Undo", MenuRows.Labels(bed.Bar.MenuAt(1)!));

        // Each item shows its effective chord; one with none shows none.
        Assert.Equal("Ctrl+S", MenuRows.ItemNamed(bed.Bar.MenuAt(0)!, "Save")!.Shortcut);
        Assert.Equal(string.Empty, MenuRows.ItemNamed(bed.Bar.MenuAt(0)!, "Exit")!.Shortcut);

        // Scene/Simulate/* nests: one submenu holding Start then Stop by order.
        Assert.Equal("Simulate>|-|Grid", MenuRows.Labels(bed.Bar.MenuAt(2)!));
        Menu? simulate = MenuRows.SubMenuNamed(bed.Bar.MenuAt(2)!, "Simulate");
        Assert.NotNull(simulate);
        Assert.Equal("Start|Stop", MenuRows.Labels(simulate));

        // Enabled and checked are the registry's answer as the menu opens, opened the way a click
        // on the bar opens it.
        MenuItem saveItem = MenuRows.ItemNamed(bed.Bar.MenuAt(0)!, "Save")!;
        Assert.False(saveItem.Enabled);

        // Every item runs through the registry, which refuses an action that is not enabled.
        Assert.True(saveItem.HandleActivate());
        Assert.Equal(0, saves);
        dirty = true;

        // Not yet: built before the change.
        Assert.False(saveItem.Enabled);
        Assert.True(bed.Bar.ButtonAt(0)!.HandleActivate());
        Assert.True(bed.Bar.MenuAt(0)!.IsOpen);
        Assert.True(saveItem.Enabled);
        bed.Bar.MenuAt(0)!.Close();

        MenuItem? gridItem = MenuRows.ItemNamed(bed.Bar.MenuAt(2)!, "Grid");
        Assert.NotNull(gridItem);
        Assert.True(gridItem.Checkable);
        Assert.False(gridItem.Checked);

        // Only an action with a checked state.
        Assert.False(MenuRows.ItemNamed(bed.Bar.MenuAt(0)!, "Exit")!.Checkable);
        grid = true;
        Assert.False(gridItem.Checked);
        Assert.True(bed.Bar.ButtonAt(2)!.HandleActivate());
        Assert.True(gridItem.Checked);

        // A submenu's items too, as it opens.
        MenuItem stopItem = MenuRows.ItemNamed(simulate, "Stop")!;
        Assert.False(stopItem.Enabled);
        running = true;
        Assert.False(stopItem.Enabled);
        Assert.True(MenuRows.SubItemNamed(bed.Bar.MenuAt(2)!, "Simulate")!.HandleActivate());
        Assert.True(simulate.IsOpen);
        Assert.True(stopItem.Enabled);
        bed.Bar.MenuAt(2)!.Close();

        // A click executes through the registry.
        Assert.True(saveItem.HandleActivate());
        Assert.Equal(1, saves);

        // Leading items come first, then a separator, then the actions; a registration builds the
        // bar again and a new menu takes its place at the end.
        int leading = 0;
        menus.AddLeadingItems("File", file =>
        {
            _ = file.AddItem("New Scene", () => leading++);
            _ = file.AddItem("New Material", () => { });
        });

        Assert.Equal("New Scene|New Material|-|Save|Save As...|-|Exit",
            MenuRows.Labels(bed.Bar.MenuAt(0)!));
        Assert.True(MenuRows.ItemNamed(bed.Bar.MenuAt(0)!, "New Scene")!.HandleActivate());
        Assert.Equal(1, leading);

        Assert.True(actions.Register(Declare("help.about", "About", "Help/About", 100)));
        Assert.Equal(4, bed.Bar.MenuCount);
        Assert.Equal("Help", bed.Title(3));
        Assert.Equal("About", MenuRows.Labels(bed.Bar.MenuAt(3)!));

        // A menu with only leading items and no actions shows them without a trailing separator.
        menus.AddLeadingItems("Recent",
            recent => _ = recent.AddItem("yesterday.scene", () => { }));
        Assert.Equal(5, bed.Bar.MenuCount);
        Assert.Equal("yesterday.scene", MenuRows.Labels(bed.Bar.MenuAt(4)!));

        // A declared order: the named menus in their places, the rest at "*", in the order they
        // first appear; a domain's menu registered after Help still lands before it.
        menus.SetMenuOrder(["File", "Edit", "*", "Help", "Nowhere"]);

        // "Nowhere" has nothing in it: no menu.
        Assert.Equal(5, bed.Bar.MenuCount);
        Assert.Equal("File", bed.Title(0));
        Assert.Equal("Edit", bed.Title(1));
        Assert.Equal("Scene", bed.Title(2));
        Assert.Equal("Recent", bed.Title(3));
        Assert.Equal("Help", bed.Title(4));

        // Late.
        Assert.True(actions.Register(Declare("tools.bake", "Bake", "Tools/Bake", 100)));
        Assert.Equal(6, bed.Bar.MenuCount);

        // With the action menus, before the leading-only Recent.
        Assert.Equal("Tools", bed.Title(3));
        Assert.Equal("Recent", bed.Title(4));
        Assert.Equal("Help", bed.Title(5));

        // Items unchanged.
        Assert.Equal("New Scene|New Material|-|Save|Save As...|-|Exit",
            MenuRows.Labels(bed.Bar.MenuAt(0)!));

        // A rebind builds the bar again: the item shows the new chord.
        Assert.True(actions.Rebind("file.save", EditorShortcut.Of("f2")).IsOk);
        MenuItem rebound = MenuRows.ItemNamed(bed.Bar.MenuAt(0)!, "Save")!;
        Assert.NotEqual(string.Empty, rebound.Shortcut);
        Assert.Equal(EditorShortcut.Of("f2").ToString(), rebound.Shortcut);
    }

    [Fact]
    public void AGeneratedBarThatIsDisposedLeavesItEmptyAndTheRegistryNoLongerReachesIt()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        Assert.True(actions.Register(Declare("file.save", "Save", "File/Save", 100)));

        MenusBed bed = new MenusBed();
        using (ActionMenuBar menus = new ActionMenuBar(bed.Bar, actions))
        {
            Assert.NotNull(menus);
            Assert.Equal(1, bed.Bar.MenuCount);
        }

        Assert.Equal(0, bed.Bar.MenuCount);

        // A registration after it is gone reaches nobody.
        Assert.True(actions.Register(Declare("file.exit", "Exit", "File/Exit", 300)));
        Assert.Equal(0, bed.Bar.MenuCount);
    }

    /// Items sharing an order keep their registration order: enough of them that the sort takes
    /// its unstable path (past the insertion sort's 16), so only the tiebreak keeps them.
    [Fact]
    public void ItemsOfOneOrderKeepTheirRegistrationOrder()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        StringBuilder expected = new StringBuilder();
        for (int i = 0; i < 24; i++)
        {
            // Registered out of name order, so neither the name nor the id sorts them back.
            string label = string.Create(CultureInfo.InvariantCulture, $"Item{(i * 7) % 24}");
            Assert.True(actions.Register(Declare(
                string.Create(CultureInfo.InvariantCulture, $"tools.item{i}"),
                label,
                string.Create(CultureInfo.InvariantCulture, $"Tools/{label}"),
                100)));
            if (i > 0)
            {
                _ = expected.Append('|');
            }

            _ = expected.Append(label);
        }

        MenusBed bed = new MenusBed();
        using ActionMenuBar menus = new ActionMenuBar(bed.Bar, actions);
        Assert.NotNull(menus);
        Assert.Equal(1, bed.Bar.MenuCount);
        Assert.Equal(expected.ToString(), MenuRows.Labels(bed.Bar.MenuAt(0)!));
    }

    private static EditorActionDeclaration Declare(string id, string label, string menuPath,
        int order) =>
        new EditorActionDeclaration(id, label, string.Empty, menuPath, order)
        {
            Execute = _ => { },
        };

    /// A GUI scene holding a menu bar, so its menus open as a click on the bar opens them.
    private sealed class MenusBed
    {
        internal MenusBed()
        {
            Root = GuiFixtures.NewScene(800.0f, 600.0f);
            Root.AddChild(Bar);
        }

        internal SceneRoot Root { get; }

        internal MenuBar Bar { get; } = new MenuBar();

        internal string Title(int index) => Bar.ButtonAt(index)!.Text;
    }
}
