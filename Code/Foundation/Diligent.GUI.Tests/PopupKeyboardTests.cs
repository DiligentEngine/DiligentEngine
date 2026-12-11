using System;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A 600 by 400 GUI driven by keys and the pad.
internal sealed class PopupKeyBed
{
    public PopupKeyBed() => Root = SceneFixtures.NewScene(600.0f, 400.0f);

    public SceneRoot Root { get; }

    public EventDispatcher D => Root.EventDispatcher;

    /// The text of the focused menu item, or empty.
    public string FocusedItem =>
        (D.FocusNode is MenuItem item) ? item.Text : string.Empty;

    public void Key(KeyCode k, uint mods = 0) => D.InjectKeyDown((uint)k, mods);

    /// A key that types: its key, then its text (what type-ahead reads).
    public void Type(KeyCode k, string text)
    {
        Key(k);
        _ = D.InjectText(text);
    }
}

/// The keyboard and the pad in composite widgets: a walk through a menu bar and a submenu, a combo
/// box closed and open, and a message box, by keys and by the pad.
///
/// ALL FOUR CASES OF THE BEEF SUITE.
public class PopupKeyboardTests
{
    /// A message box asking with `buttons`, open modal in `bed`'s GUI.
    private static MessageBox ShowBox(
        PopupKeyBed bed, MessageBox.Buttons buttons, Action<MessageBox.Result> onResult)
    {
        MessageBox dialog = new MessageBox();
        dialog.Configure("Leave", "Leave the ball?", buttons);
        dialog.SetOnResult(onResult);
        dialog.OpenModal(bed.Root);
        return dialog;
    }

    [Fact]
    public void AWalkThroughAMenuBarItsMenusAndASubmenu()
    {
        PopupKeyBed bed = new PopupKeyBed();
        MenuBar bar = new MenuBar();
        bed.Root.AddChild(bar);
        int opened = 0;
        int saved = 0;
        int deep = 0;
        Menu file = bar.AddMenu("File");
        _ = file.AddItem("Open", () => ++opened);

        // Skipped.
        file.AddItem("Save", () => ++saved).Enabled = false;
        Menu recent = file.AddSubMenu("Recent");
        _ = recent.AddItem("First", () => ++deep);
        _ = recent.AddItem("Second", () => { });
        Menu edit = bar.AddMenu("Edit");
        _ = edit.AddItem("Undo", () => { });
        _ = bed.Root.UpdateLayout();

        // Into the bar.
        bed.Key(KeyCode.F10);
        Assert.Same(bar.ButtonAt(0), bed.D.FocusNode);

        // Opens File, its first item lit.
        bed.Key(KeyCode.Down);
        Assert.True(file.IsOpen);
        Assert.Equal("Open", bed.FocusedItem);

        // Save is disabled: skipped.
        bed.Key(KeyCode.Down);
        Assert.Equal("Recent", bed.FocusedItem);

        // Into the submenu.
        bed.Key(KeyCode.Right);
        Assert.True(recent.IsOpen);
        Assert.Equal("First", bed.FocusedItem);

        // Out again, back on its item.
        bed.Key(KeyCode.Left);
        Assert.False(recent.IsOpen);
        Assert.Equal("Recent", bed.FocusedItem);

        // The next menu on the bar: Right on a submenu item goes in, so first move off it.
        bed.Key(KeyCode.Right);
        bed.Key(KeyCode.Left);

        // Open.
        bed.Key(KeyCode.Up);
        Assert.Equal("Open", bed.FocusedItem);

        // File's Open has no submenu: the next menu.
        bed.Key(KeyCode.Right);
        Assert.True(edit.IsOpen);
        Assert.False(file.IsOpen);
        Assert.Equal("Undo", bed.FocusedItem);
        bed.Key(KeyCode.Left);
        Assert.True(file.IsOpen);
        Assert.Equal("Open", bed.FocusedItem);

        // Runs it and closes the menu.
        bed.Key(KeyCode.Return);
        Assert.Equal(1, opened);
        Assert.False(file.IsOpen);

        // Escape closes, focus going back to the bar's button.
        bar.ButtonAt(0)!.RequestFocus();
        bed.Key(KeyCode.Down);
        Assert.True(file.IsOpen);
        bed.Key(KeyCode.Escape);
        Assert.False(file.IsOpen);
        Assert.Same(bar.ButtonAt(0), bed.D.FocusNode);
        Assert.Equal(0, saved);
        Assert.Equal(0, deep);
    }

    [Fact]
    public void AComboBoxStepsItsSelectionClosedTypesAheadAndOpensOnItsCurrentItem()
    {
        PopupKeyBed bed = new PopupKeyBed();
        ComboBox combo = new ComboBox
        {
            Size = new Float2(140.0f, 26.0f),
            ItemsText = "Apple|Banana|Blueberry|Cherry",
            SelectedIndex = 0,
        };

        bed.Root.AddChild(combo);
        combo.RequestFocus();

        bed.Key(KeyCode.Down);
        Assert.Equal(1, combo.SelectedIndex);

        // The next starting with b.
        bed.Type(KeyCode.B, "b");
        Assert.Equal("Blueberry", combo.SelectedText);

        // Round to the first b.
        bed.Type(KeyCode.B, "b");
        Assert.Equal("Banana", combo.SelectedText);
        bed.Type(KeyCode.C, "c");
        Assert.Equal(3, combo.SelectedIndex);

        // At the end: given back, the selection stays.
        bed.Key(KeyCode.Down);
        Assert.Equal(3, combo.SelectedIndex);
        combo.RequestFocus();

        // Opens, the list focused on the current item.
        bed.Key(KeyCode.Return);
        Assert.True(combo.IsOpen);
        ListBox? list = combo.Dropdown;
        Assert.NotNull(list);
        Assert.Same(list, bed.D.FocusNode);
        Assert.Equal(3, list.SelectedIndex);
        bed.Key(KeyCode.Up);

        // Moving in the list picks nothing yet.
        Assert.Equal(3, combo.SelectedIndex);
        bed.Key(KeyCode.Return);
        Assert.False(combo.IsOpen);
        Assert.Equal("Blueberry", combo.SelectedText);

        // Focus back.
        Assert.True(combo.IsFocused);

        bed.Key(KeyCode.Down, Events.KeyModAlt);
        Assert.True(combo.IsOpen);
        bed.Key(KeyCode.Escape);
        Assert.False(combo.IsOpen);
        Assert.Equal("Blueberry", combo.SelectedText);
        Assert.True(combo.IsFocused);
    }

    [Fact]
    public void ThePadOpensAComboBoxWithSouthAndBacksOutWithEast()
    {
        PopupKeyBed bed = new PopupKeyBed();
        ComboBox combo = new ComboBox
        {
            Size = new Float2(140.0f, 26.0f),
            ItemsText = "One|Two",
            SelectedIndex = 0,
        };

        bed.Root.AddChild(combo);
        combo.RequestFocus();
        bed.D.InjectPadButton(PadButton.South);
        Assert.True(combo.IsOpen);
        bed.D.PressDirection(NavDirection.Down);
        bed.D.ReleaseDirection(NavDirection.Down);
        bed.D.InjectPadButton(PadButton.South);
        Assert.Equal("Two", combo.SelectedText);
        Assert.False(combo.IsOpen);
        bed.D.InjectPadButton(PadButton.South);
        Assert.True(combo.IsOpen);
        bed.D.InjectPadButton(PadButton.East);
        Assert.False(combo.IsOpen);
        Assert.True(combo.IsFocused);
    }

    [Fact]
    public void AMessageBoxOpensOnItsDefaultButtonEscapeAndThePadsEastCancel()
    {
        PopupKeyBed bed = new PopupKeyBed();
        Button behind = new Button
        {
            Size = new Float2(40.0f, 20.0f),
        };

        bed.Root.AddChild(behind);
        behind.RequestFocus();
        MessageBox.Result got = MessageBox.Result.Ok;
        int results = 0;
        MessageBox dialog = ShowBox(bed, MessageBox.Buttons.YesNo, result =>
        {
            got = result;
            ++results;
        });

        // Yes, the default.
        Assert.Same(dialog.ButtonAt(1), bed.D.FocusNode);
        bed.Key(KeyCode.Return);
        Assert.Equal(1, results);
        Assert.Equal(MessageBox.Result.Yes, got);

        // Focus back.
        Assert.True(behind.IsFocused);

        dialog = ShowBox(bed, MessageBox.Buttons.OkCancel, result =>
        {
            got = result;
            ++results;
        });

        bed.Key(KeyCode.Escape);
        Assert.Equal(2, results);
        Assert.Equal(MessageBox.Result.Cancel, got);

        dialog = ShowBox(bed, MessageBox.Buttons.YesNo, result =>
        {
            got = result;
            ++results;
        });

        bed.D.InjectPadButton(PadButton.East);
        Assert.Equal(3, results);
        Assert.Equal(MessageBox.Result.No, got);
        Assert.False(dialog.IsOpen);
    }
}
