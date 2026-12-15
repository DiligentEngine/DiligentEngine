using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Graphics;
using Diligent.RHI;
using Diligent.GUI;
using Xunit;
using KeyCode = Diligent.GUI.KeyCode;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App.Tests;

/// Preferences over its own markup (Data/Editor/Preferences.xml): its controls as the user's store
/// has the look (what the store names wrongly, the defaults); each change of each input shown at
/// once; Save into the store, marked changed and persisted; Cancel, Escape, its close button, or
/// the dialog going while open, putting the look back as it was with the store unchanged; the
/// Shortcuts tab's edits staged, applied on Save (a chord another action holds refused, named),
/// forgotten on Cancel, Reset going back to the declaration's; the orthographic check, the
/// templates' folder (empty: the default shown), the code editor (a preset's commands shown, the
/// user's own kept), the MCP host's fields (a port out of range kept, said; the host told on
/// Save), the preview resolutions (added, removed) and the contributed categories' tabs (shared by
/// a category, their checks applied as they change).
public class PreferencesDialogTests
{
    [Fact]
    public void ItsControlsAreTheStoresLookEachChangeShowsAtOnceAndSaveKeepsItPersisted()
    {
        using Bed bed = new Bed();
        Assert.NotNull(bed.Window);
        Assert.False(bed.Dialog.IsOpen);
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(bed.Dialog.IsOpen);
        Assert.False(bed.Dialog.Open(bed.Root), "open already");

        Window window = bed.Window;
        Button dark = Part<Button>(window, "pref-dark");
        Button light = Part<Button>(window, "pref-light");
        Button compact = Part<Button>(window, "pref-density-compact");
        Button comfortable = Part<Button>(window, "pref-density-comfortable");
        CheckBox motion = Part<CheckBox>(window, "pref-motion");
        TextField accent = Part<TextField>(window, "pref-accent");
        Slider scale = Part<Slider>(window, "pref-scale");
        Label scaleShown = Part<Label>(window, "pref-scale-value");

        Button? azure = ButtonText(window, "Azure");
        Button? violet = ButtonText(window, "Violet");
        Button? teal = ButtonText(window, "Teal");
        Assert.NotNull(azure);
        Assert.NotNull(violet);
        Assert.NotNull(teal);
        Assert.NotNull(ButtonText(window, "Magenta"));

        // As the store has it.
        Assert.True(dark.Checked);
        Assert.False(light.Checked);
        Assert.True(compact.Checked);
        Assert.False(comfortable.Checked);
        Assert.True(violet.Checked);
        Assert.False(azure.Checked);
        Assert.Equal("#6d5bd8", accent.Text);
        Assert.False(motion.Checked);
        Assert.Equal(1.0, scale.Value);
        Assert.Equal("100%", scaleShown.Text);
        Assert.Empty(bed.Shown);

        // The scheme, either way.
        Assert.True(light.HandleActivate());
        Assert.Single(bed.Shown);
        Assert.False(bed.Last.Dark);
        Assert.False(dark.Checked, "one of the two");
        Assert.True(dark.HandleActivate());
        Assert.Equal(2, bed.Shown.Count);
        Assert.True(bed.Last.Dark);
        Assert.True(light.HandleActivate());
        Assert.Equal(3, bed.Shown.Count);
        Assert.False(bed.Last.Dark);

        // An accent's segment: its fill, in the field too.
        Assert.True(teal.HandleActivate());
        Assert.Equal(4, bed.Shown.Count);
        Assert.Equal("#0f8a7e", bed.Last.Accent);
        Assert.Equal("#0f8a7e", accent.Text);
        Assert.True(teal.Checked);
        Assert.False(violet.Checked);

        // Any #rrggbb typed: no segment is it.
        EventDispatcher d = bed.Dispatcher;
        d.FocusNode = accent;
        accent.SelectAll();
        _ = d.InjectText("#123abc");
        Assert.Equal("#123abc", accent.Text);
        Assert.Equal("#123abc", bed.Last.Accent);
        Assert.False(teal.Checked);
        Assert.False(violet.Checked);
        Assert.False(azure.Checked);

        // Not a colour (yet): nothing shown, the look keeps the last one.
        int shownBefore = bed.Shown.Count;
        accent.SelectAll();
        _ = d.InjectText("#12");
        Assert.Equal(shownBefore, bed.Shown.Count);
        Assert.Equal("#123abc", bed.Dialog.Look.Accent);
        Assert.True(teal.HandleActivate());
        Assert.Equal("#0f8a7e", bed.Last.Accent);
        Assert.Equal("#0f8a7e", accent.Text);

        // The density.
        Assert.True(comfortable.HandleActivate());
        Assert.Equal("comfortable", bed.Last.Density);
        Assert.False(compact.Checked);

        // Less motion.
        Assert.True(motion.HandleActivate());
        Assert.True(bed.Last.ReduceMotion);

        // The UI scale, by its keys: to its end, then a step back.
        d.FocusNode = scale;
        Assert.True(bed.Press(KeyCode.End));
        Assert.True(Near(bed.Last.UiScale, 2.0f));
        Assert.Equal("200%", scaleShown.Text);
        Assert.True(bed.Press(KeyCode.Left));
        Assert.True(Near(bed.Last.UiScale, 1.95f));
        Assert.Equal("195%", scaleShown.Text);

        // Each look shown is the whole look, not the one input.
        Assert.False(bed.Last.Dark);
        Assert.Equal("#0f8a7e", bed.Last.Accent);
        Assert.Equal("comfortable", bed.Last.Density);
        Assert.True(bed.Last.ReduceMotion);

        // Save: into the store, marked changed (the look's section, then the templates', the MCP
        // host's, the code editor's and the preview sizes'), persisted, closed; nothing put back.
        int changes = 0;
        void Heard(string name) => changes++;
        bed.Store.OnChanged += Heard;

        int shownAtSave = bed.Shown.Count;
        Assert.True(bed.Dialog.Save());
        Assert.False(bed.Dialog.IsOpen);
        Assert.Equal(1, bed.Persisted);
        Assert.Equal(5, changes);

        EditorUiSettings ui = bed.Ui;
        Assert.Equal("light", ui.Scheme);
        Assert.Equal("#0f8a7e", ui.Accent);
        Assert.Equal("comfortable", ui.Density);
        Assert.True(ui.ReduceMotion);
        Assert.True(Near(ui.UiScale, 1.95f));
        Assert.Equal(shownAtSave, bed.Shown.Count);

        // Opened again: as the store has it now. Its Save button saves as Save does; a store that
        // could not be written answers false, the look kept all the same.
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(light.Checked);
        Assert.True(comfortable.Checked);
        Assert.True(teal.Checked);
        Assert.True(motion.Checked);
        Assert.Equal("195%", scaleShown.Text);
        Assert.True(Part<Button>(window, "pref-save").HandleActivate());
        Assert.False(bed.Dialog.IsOpen);
        Assert.Equal(2, bed.Persisted);

        bed.PersistHolds = false;
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(dark.HandleActivate());
        Assert.False(bed.Dialog.Save());
        Assert.Equal(3, bed.Persisted);
        Assert.Equal("dark", bed.Ui.Scheme);
        Assert.True(bed.Last.Dark, "kept: not put back");
        bed.Store.OnChanged -= Heard;
    }

    /// The UI scale's percentage follows a drag as it goes; the scale applies on release.
    [Fact]
    public void TheUIScalesPercentageFollowsADragTheScaleAppliesOnRelease()
    {
        using Bed bed = new Bed();
        Assert.True(bed.Dialog.Open(bed.Root));
        bed.Root.UpdateLayout();

        Slider scale = Part<Slider>(bed.Window, "pref-scale");
        Label shown = Part<Label>(bed.Window, "pref-scale-value");
        Assert.Equal("100%", shown.Text);

        // Mid-drag the slider reports input: the label shows where it is, nothing is applied.
        float y = scale.Size.Y * 0.5f;
        EventDispatcher d = bed.Dispatcher;
        _ = d.InjectMouseDown(
            scale.ConvertToWorldSpace(new Float2(scale.Size.X * 0.25f, y)), MouseButton.Left);
        _ = d.InjectMouseMove(
            scale.ConvertToWorldSpace(new Float2(scale.Size.X * 0.75f, y)));

        float dragged = (float)scale.Value;
        Assert.True(dragged > 1.0f, "dragged up from 100%");
        Assert.Equal(Percent(dragged), shown.Text);
        Assert.Empty(bed.Shown);

        // The release commits it, which applies it.
        _ = d.InjectMouseUp(scale.ConvertToWorldSpace(new Float2(scale.Size.X * 0.75f, y)),
            MouseButton.Left);
        Assert.Single(bed.Shown);
        Assert.True(Near(bed.Last.UiScale, dragged));
        Assert.Equal(Percent(dragged), shown.Text);
    }

    [Fact]
    public void TheFrameRateShowsAsTheStoreHasItAppliesAtOnceSaveKeepsItAndCancelPutsItBack()
    {
        using Bed bed = new Bed();
        bed.Store.Section<EditorUiSettings>().PresentMode = "mailbox";
        Assert.True(bed.Dialog.Open(bed.Root));

        Window window = bed.Window;
        Button vsync = Part<Button>(window, "pref-present-vsync");
        Button uncapped = Part<Button>(window, "pref-present-mailbox");
        Button tearing = Part<Button>(window, "pref-present-immediate");
        Assert.False(vsync.Checked);
        Assert.True(uncapped.Checked);
        Assert.False(tearing.Checked);

        Assert.True(tearing.HandleActivate());
        Assert.Single(bed.Shown);
        Assert.Equal(PresentMode.Immediate, bed.Last.PresentMode);
        Assert.False(uncapped.Checked);
        Assert.True(Part<Button>(window, "pref-cancel").HandleActivate());
        Assert.Equal(PresentMode.Mailbox, bed.Last.PresentMode);
        Assert.Equal("mailbox", bed.Ui.PresentMode);

        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(Part<Button>(bed.Window, "pref-present-vsync").HandleActivate());
        Assert.Equal(PresentMode.Fifo, bed.Last.PresentMode);
        Assert.True(bed.Dialog.Save());
        Assert.Equal("vsync", bed.Ui.PresentMode);
        Assert.Equal(PresentMode.Fifo, bed.Last.PresentMode);
    }

    [Fact]
    public void CancelEscapeItsCloseButtonOrGoingWhileOpenPutTheLookBackTheStoreUnchanged()
    {
        using Bed bed = new Bed();
        Window window = bed.Window;
        Button dark = Part<Button>(window, "pref-dark");
        Button light = Part<Button>(window, "pref-light");
        Button comfortable = Part<Button>(window, "pref-density-comfortable");
        CheckBox motion = Part<CheckBox>(window, "pref-motion");
        Slider scale = Part<Slider>(window, "pref-scale");

        // Cancel.
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(light.HandleActivate());
        Assert.False(bed.Last.Dark);
        Assert.True(Part<Button>(window, "pref-cancel").HandleActivate());
        Assert.False(bed.Dialog.IsOpen);
        Assert.Equal(2, bed.Shown.Count);
        Assert.True(bed.Last.Dark, "back");
        Assert.Equal("#6d5bd8", bed.Last.Accent);
        Assert.Equal("dark", bed.Ui.Scheme);

        // Escape.
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(dark.Checked, "as the store has it, not as it was left");
        Assert.True(comfortable.HandleActivate());
        Assert.Equal("comfortable", bed.Last.Density);
        bed.Dispatcher.FocusNode = dark;
        _ = bed.Press(KeyCode.Escape);
        Assert.False(bed.Dialog.IsOpen);
        Assert.Equal("compact", bed.Last.Density);
        Assert.Equal("compact", bed.Ui.Density);

        // Its close button (what a click on it runs).
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(motion.HandleActivate());
        Assert.True(bed.Last.ReduceMotion);
        window.RequestClose();
        Assert.False(bed.Dialog.IsOpen);
        Assert.False(bed.Last.ReduceMotion);
        Assert.False(bed.Ui.ReduceMotion);

        // Cancel from code, the scale changed.
        Assert.True(bed.Dialog.Open(bed.Root));
        bed.Dispatcher.FocusNode = scale;
        Assert.True(bed.Press(KeyCode.End));
        Assert.True(Near(bed.Last.UiScale, 2.0f));
        bed.Dialog.Cancel();
        Assert.False(bed.Dialog.IsOpen);
        Assert.True(Near(bed.Last.UiScale, 1.0f));
        Assert.True(Near(bed.Ui.UiScale, 1.0f));
        Assert.Equal(0, bed.Persisted);

        // The dialog going while open (the editor's shutdown): as Cancel. The Beef freed it here;
        // this port detaches it, which is the same path.
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(light.HandleActivate());

        int shown = bed.Shown.Count;
        bed.Dialog.Detach();
        Assert.Equal(shown + 1, bed.Shown.Count);
        Assert.True(bed.Last.Dark);
        Assert.Equal(0, bed.Persisted);
    }

    [Fact]
    public void WhatTheStoreNamesWronglyShowsAsTheDefaultAndNoMarkupNeverOpens()
    {
        using Bed bed = new Bed("red", "roomy");
        Assert.True(bed.Dialog.Open(bed.Root));

        Window window = bed.Window;
        Assert.True(ButtonText(window, "Azure")!.Checked);
        Assert.Equal("#2f6fdf", Part<TextField>(window, "pref-accent").Text);
        Assert.True(Part<Button>(window, "pref-density-compact").Checked);
        Assert.Equal("#2f6fdf", bed.Dialog.Look.Accent);
        Assert.Equal("compact", bed.Dialog.Look.Density);

        // Saved, the store has the look as shown.
        Assert.True(bed.Dialog.Save());
        Assert.Equal("#2f6fdf", bed.Ui.Accent);
        Assert.Equal("compact", bed.Ui.Density);

        // No markup: no window, nothing opens.
        EditorPreferencesDialog none = new EditorPreferencesDialog(
            new EditorPreferencesServices { User = bed.Store }, null);
        Assert.Null(none.Window);
        Assert.False(none.Open(bed.Root));
        Assert.False(none.IsOpen);
    }

    [Fact]
    public void ShortcutsListsEveryActionAnEditIsStagedAndAppliedOnSaveOneAnotherHoldsRefused()
    {
        using Bed bed = new Bed();
        Assert.True(bed.Dialog.Open(bed.Root));

        List<ShortcutCaptureButton> captures = ShowShortcutsTab(bed);
        Assert.Equal(2, captures.Count);
        Assert.Equal(EditorShortcut.Of("ctrl-s"), captures[0].Chord);
        Assert.Equal(EditorShortcut.Of("ctrl-o"), captures[1].Chord);

        // Each row names its action and where it is in the menus.
        Node? row = captures[0].Parent;
        Assert.NotNull(row);
        Assert.Equal(4, row.ChildCount);
        Assert.Equal("Save", ((Label)row.GetChildAt(0)!).Text);
        Assert.Equal("File/Save", ((Label)row.GetChildAt(1)!).Text);

        Button resetSave = (Button)row.GetChildAt(3)!;
        Assert.Equal("Reset", resetSave.Text);
        Assert.False(resetSave.Enabled, "no override yet");

        Assert.True(captures[0].HandleActivate());
        Assert.True(bed.Press(KeyCode.F2));
        Assert.Equal(EditorShortcut.Of("f2"), captures[0].Chord);
        Assert.True(resetSave.Enabled, "chosen: there is something to reset");
        Assert.True(captures[1].HandleActivate());

        // The one Save now holds.
        Assert.True(bed.Press(KeyCode.F2));
        Assert.Equal(EditorShortcut.Of("f2"), captures[1].Chord);
        Assert.Equal(EditorShortcut.Of("ctrl-s"), bed.Actions.Shortcut("file.save"));
        Assert.Equal(EditorShortcut.Of("ctrl-o"), bed.Actions.Shortcut("file.open"));
        Assert.Null(bed.Store.Find<EditorShortcutSettings>());

        Assert.True(bed.Dialog.Save());
        Assert.Equal(1, bed.Persisted);
        Assert.Equal(EditorShortcut.Of("f2"), bed.Actions.Shortcut("file.save"));
        Assert.Equal(EditorShortcut.Of("ctrl-o"), bed.Actions.Shortcut("file.open"));
        Assert.False(bed.Actions.HasOverride("file.open"));
        Assert.Single(bed.Warnings);
        Assert.StartsWith("Shortcut kept: ", bed.Warnings[0], StringComparison.Ordinal);
        Assert.Contains("'Save'", bed.Warnings[0], StringComparison.Ordinal);

        EditorShortcutSettings? section = bed.Store.Find<EditorShortcutSettings>();
        Assert.NotNull(section);
        Assert.Single(section.Overrides);
        Assert.Equal("f2", section.Find("file.save")!.Keys);

        // Opened again: as the registry has it now; Reset puts Save back to its declared chord,
        // shown at once, kept on Save.
        Assert.True(bed.Dialog.Open(bed.Root));
        captures = ShowShortcutsTab(bed);
        Assert.Equal(2, captures.Count);
        Assert.Equal(EditorShortcut.Of("f2"), captures[0].Chord);
        Assert.Equal(EditorShortcut.Of("ctrl-o"), captures[1].Chord);

        Button? reset = ButtonText(bed.Window, "Reset");
        Assert.NotNull(reset);
        Assert.True(reset.Enabled, "Save has an override");
        Assert.True(reset.HandleActivate());
        Assert.Equal(EditorShortcut.Of("ctrl-s"), captures[0].Chord);
        Assert.False(reset.Enabled);
        Assert.Equal(EditorShortcut.Of("f2"), bed.Actions.Shortcut("file.save"));
        Assert.True(bed.Dialog.Save());
        Assert.Equal(EditorShortcut.Of("ctrl-s"), bed.Actions.Shortcut("file.save"));
        Assert.False(bed.Actions.HasOverride("file.save"));
        Assert.Empty(bed.Store.Find<EditorShortcutSettings>()!.Overrides);
        Assert.Single(bed.Warnings);
    }

    [Fact]
    public void AShortcutsEditIsForgottenOnCancelAndACaptureTakesEscapeBeforeTheDialog()
    {
        using Bed bed = new Bed();
        Assert.True(bed.Dialog.Open(bed.Root));

        List<ShortcutCaptureButton> captures = ShowShortcutsTab(bed);
        Assert.Equal(2, captures.Count);

        // Escape while a capture waits is the capture's: it cancels, the dialog stays.
        Assert.True(captures[1].HandleActivate());
        Assert.True(captures[1].IsCapturing);
        _ = bed.Press(KeyCode.Escape);
        Assert.False(captures[1].IsCapturing);
        Assert.True(bed.Dialog.IsOpen);
        Assert.Equal(EditorShortcut.Of("ctrl-o"), captures[1].Chord);

        // Chosen, then Cancel: the registry and the store as they were.
        Assert.True(captures[1].HandleActivate());
        Assert.True(bed.Press(KeyCode.O, Events.KeyModCtrl | Events.KeyModShift));
        Assert.Equal(EditorShortcut.Of("ctrl-shift-o"), captures[1].Chord);
        bed.Dialog.Cancel();
        Assert.False(bed.Dialog.IsOpen);
        Assert.Equal(EditorShortcut.Of("ctrl-o"), bed.Actions.Shortcut("file.open"));
        Assert.Null(bed.Store.Find<EditorShortcutSettings>());
        Assert.Equal(0, bed.Persisted);

        // Opened again and saved: the cancelled edit is gone, not applied late.
        Assert.True(bed.Dialog.Open(bed.Root));
        captures = ShowShortcutsTab(bed);
        Assert.Equal(EditorShortcut.Of("ctrl-o"), captures[1].Chord);
        Assert.True(bed.Dialog.Save());
        Assert.Equal(EditorShortcut.Of("ctrl-o"), bed.Actions.Shortcut("file.open"));
        Assert.False(bed.Actions.HasOverride("file.open"));
        Assert.Empty(bed.Warnings);

        // Delete chooses none: kept on Save as "no shortcut", not as the default.
        Assert.True(bed.Dialog.Open(bed.Root));
        captures = ShowShortcutsTab(bed);
        Assert.True(captures[1].HandleActivate());
        Assert.True(bed.Press(KeyCode.Delete));
        Assert.True(bed.Dialog.Save());
        Assert.True(bed.Actions.HasOverride("file.open"));
        Assert.False(bed.Actions.Shortcut("file.open").IsSet);
        Assert.Equal(string.Empty,
            bed.Store.Find<EditorShortcutSettings>()!.Find("file.open")!.Keys);
    }

    [Fact]
    public void TheOtherTabsAxisViewsTemplatesTheMcpHostABadPortKeptPreviewSizes()
    {
        using Bed bed = new Bed();
        bed.Store.Section<EditorMcpSettings>().Port = 7500;
        Assert.True(bed.Dialog.Open(bed.Root));

        Window window = bed.Window;
        TabView tabs = Part<TabView>(window, "pref-tabs");

        // Appearance, Export, Code, Agent access, Game preview, Shortcuts, Navigation.
        Assert.Equal(7, tabs.PageCount);

        CheckBox ortho = Part<CheckBox>(window, "pref-auto-ortho");
        TextField root = Part<TextField>(window, "pref-templates-root");
        CheckBox enabled = Part<CheckBox>(window, "pref-mcp-enabled");
        TextField port = Part<TextField>(window, "pref-mcp-port");
        Assert.True(ortho.Checked);
        Assert.Equal("7500", port.Text);
        Assert.False(enabled.Checked);

        // Six preview sizes seeded; one removed, one added.
        Node previews = Part<Node>(window, "pref-previews");
        Assert.Equal(6, previews.ChildCount);

        Button? remove = ButtonText(previews.GetChildAt(0)!, "Remove");
        Assert.NotNull(remove);
        Assert.True(remove.HandleActivate());
        Assert.True(Part<Button>(window, "pref-preview-add").HandleActivate());
        Assert.Equal(7, previews.ChildCount);

        // The contributed check applies as it changes.
        CheckBox? snap = CheckTexted(window, "Snap agents to the mesh");
        Assert.NotNull(snap);
        Assert.True(snap.Checked);
        Assert.True(snap.HandleActivate());
        Assert.False(bed.Snapping);

        Assert.True(ortho.HandleActivate());
        root.Text = "/opt/templates";
        Assert.True(enabled.HandleActivate());

        // Below the range.
        port.Text = "80";
        Assert.True(bed.Dialog.Save());
        Assert.False(bed.Store.Find<EditorUiSettings>()!.AutoOrthographic);
        Assert.Equal("/opt/templates", bed.Store.Find<EditorExportSettings>()!.TemplatesRoot);

        EditorMcpSettings? mcp = bed.Store.Find<EditorMcpSettings>();
        Assert.NotNull(mcp);
        Assert.True(mcp.Enabled);
        Assert.Equal(7500u, mcp.Port);
        Assert.Single(bed.Warnings);
        Assert.Equal(1, bed.McpChanged);

        GamePreviewSettings? sizes = bed.Store.Find<GamePreviewSettings>();
        Assert.NotNull(sizes);
        Assert.Equal(6, sizes.Presets.Count);
        Assert.NotEqual("HD", sizes.Presets[0].Name);
        Assert.Equal("Custom", sizes.Presets[^1].Name);
    }

    /// Off in the store, the check shows off; turned on, Save keeps it on. Cancel keeps nothing.
    [Fact]
    public void TheAxisViewsCheckShowsTheStoresAndSaveStoresItEitherWay()
    {
        using Bed bed = new Bed();
        bed.Store.Section<EditorUiSettings>().AutoOrthographic = false;
        Assert.True(bed.Dialog.Open(bed.Root));

        CheckBox ortho = Part<CheckBox>(bed.Window, "pref-auto-ortho");
        Assert.False(ortho.Checked);
        Assert.True(ortho.HandleActivate());
        bed.Dialog.Cancel();
        Assert.False(bed.Ui.AutoOrthographic, "cancelled: not stored");

        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.False(ortho.Checked, "as the store has it, not as it was left");
        Assert.True(ortho.HandleActivate());
        Assert.True(bed.Dialog.Save());
        Assert.True(bed.Ui.AutoOrthographic);
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(ortho.Checked);
    }

    /// The templates' folder: what the store has; empty, the default shown in its place, and an
    /// emptied field stored empty (the default then taken, not written down).
    [Fact]
    public void AnEmptyTemplatesFieldShowsTheDefaultAndIsStoredEmpty()
    {
        using Bed bed = new Bed();
        string defaultRoot = Project.ExportTemplates.DefaultRoot();
        Assert.NotEqual(string.Empty, defaultRoot);
        Assert.True(bed.Dialog.Open(bed.Root));

        TextField root = Part<TextField>(bed.Window, "pref-templates-root");
        Assert.Equal(string.Empty, root.Text);
        Assert.Equal(defaultRoot, root.Placeholder);
        bed.Dialog.Cancel();

        bed.Store.Section<EditorExportSettings>().TemplatesRoot = "/srv/templates";
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.Equal("/srv/templates", root.Text);
        Assert.Equal(defaultRoot, root.Placeholder);
        root.Text = string.Empty;
        Assert.True(bed.Dialog.Save());
        Assert.Equal(string.Empty, bed.Store.Find<EditorExportSettings>()!.TemplatesRoot);
    }

    /// Browse beside the templates' folder: the system's folder dialog fills the field, starting
    /// at the folder it names, else the default its placeholder shows.
    [Fact]
    public void BrowseFillsTheTemplatesFolderStartingAtTheFolderItNames()
    {
        using Bed bed = new Bed();
        Assert.True(bed.Dialog.Open(bed.Root));

        TextField root = Part<TextField>(bed.Window, "pref-templates-root");
        Button browse = Part<Button>(bed.Window, "pref-templates-root-browse");

        Assert.True(browse.HandleActivate());
        Assert.Equal(root.Placeholder, bed.FolderFrom);
        Assert.Equal("/picked/folder", root.Text);

        root.Text = "/srv/templates";
        Assert.True(browse.HandleActivate());
        Assert.Equal("/srv/templates", bed.FolderFrom);
        Assert.Equal("/picked/folder", root.Text);
        Assert.True(bed.Dialog.Save());
        Assert.Equal("/picked/folder", bed.Store.Find<EditorExportSettings>()!.TemplatesRoot);
    }

    /// The Android SDK and JDK an export runs: empty, the environment's; Browse fills a field from
    /// the system's folder dialog, which starts at the folder it names (an empty field's
    /// placeholder names a variable, not a folder); Save keeps them trimmed and says the export
    /// section changed.
    [Fact]
    public void TheAndroidSdkAndJdkFieldsAreBrowsedForAndSaved()
    {
        using Bed bed = new Bed();
        Assert.True(bed.Dialog.Open(bed.Root));

        TextField sdk = Part<TextField>(bed.Window, "pref-android-sdk");
        TextField jdk = Part<TextField>(bed.Window, "pref-java-home");
        Assert.Equal(string.Empty, sdk.Text);
        Assert.Equal("$ANDROID_HOME", sdk.Placeholder);

        jdk.Text = "/usr/lib/jvm";
        Assert.True(Part<Button>(bed.Window, "pref-java-home-browse").HandleActivate());
        Assert.Equal("/usr/lib/jvm", bed.FolderFrom);
        Assert.Equal("/picked/folder", jdk.Text);
        Assert.True(Part<Button>(bed.Window, "pref-android-sdk-browse").HandleActivate());
        Assert.Equal(string.Empty, bed.FolderFrom);

        sdk.Text = " /opt/android-sdk ";
        jdk.Text = "/opt/jdk-17";
        Assert.True(bed.Dialog.Save());
        Assert.Equal("/opt/android-sdk", bed.Store.Find<EditorExportSettings>()!.AndroidSdk);
        Assert.Equal("/opt/jdk-17", bed.Store.Find<EditorExportSettings>()!.JavaHome);
        Assert.Equal(1, bed.ExportChanged);
    }

    /// The MCP host's fields: what the store has (the default port with no section); a port in
    /// range and the token stored, the host told; a port out of range, or not a number, kept as it
    /// was and said; Cancel tells the host nothing.
    [Fact]
    public void TheMcpFieldsAreStoredAPortOutOfRangeIsKeptAndSaidAndTheHostIsToldOnSave()
    {
        using Bed bed = new Bed();
        Assert.True(bed.Dialog.Open(bed.Root));

        Window window = bed.Window;
        CheckBox enabled = Part<CheckBox>(window, "pref-mcp-enabled");
        TextField port = Part<TextField>(window, "pref-mcp-port");
        TextField token = Part<TextField>(window, "pref-mcp-token");
        Assert.False(enabled.Checked);
        Assert.Equal(EditorMcpSettings.DefaultPort.ToString(CultureInfo.InvariantCulture),
            port.Text);
        Assert.Equal(string.Empty, token.Text);
        Assert.Equal("made on first enable", token.Placeholder);

        // Cancel: nothing stored, the host not told.
        Assert.True(enabled.HandleActivate());
        bed.Dialog.Cancel();
        Assert.Equal(0, bed.McpChanged);
        Assert.Null(bed.Store.Find<EditorMcpSettings>());

        // In range: stored, nothing said, the host told.
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.False(enabled.Checked);
        Assert.True(enabled.HandleActivate());
        port.Text = "7600";
        token.Text = "sekrit";
        Assert.True(bed.Dialog.Save());

        EditorMcpSettings? mcp = bed.Store.Find<EditorMcpSettings>();
        Assert.NotNull(mcp);
        Assert.True(mcp.Enabled);
        Assert.Equal(7600u, mcp.Port);
        Assert.Equal("sekrit", mcp.Token);
        Assert.Empty(bed.Warnings);
        Assert.Equal(1, bed.McpChanged);

        // Shown as stored; above the range: kept, said; turned off, stored, the host told.
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(enabled.Checked);
        Assert.Equal("7600", port.Text);
        Assert.Equal("sekrit", token.Text);
        Assert.True(enabled.HandleActivate());
        port.Text = "70000";
        Assert.True(bed.Dialog.Save());
        Assert.False(mcp.Enabled);
        Assert.Equal(7600u, mcp.Port);
        Assert.Single(bed.Warnings);
        Assert.Contains("MCP port", bed.Warnings[0], StringComparison.Ordinal);
        Assert.Contains("kept", bed.Warnings[0], StringComparison.Ordinal);
        Assert.Equal(2, bed.McpChanged);

        // Not a number: kept, said. An emptied token is stored empty (made again on the next
        // enable).
        Assert.True(bed.Dialog.Open(bed.Root));
        port.Text = "port";
        token.Text = string.Empty;
        Assert.True(bed.Dialog.Save());
        Assert.Equal(7600u, mcp.Port);
        Assert.Equal(string.Empty, mcp.Token);
        Assert.Equal(2, bed.Warnings.Count);
        Assert.Equal(3, bed.McpChanged);
    }

    /// The preview resolutions: a row per stored size; a removed row hidden and left out on Save,
    /// an added one (Custom, 1920 by 1080) and an edited size kept, a nameless row left out;
    /// Cancel keeps none of it; opened again, the rows as stored, made again rather than added to.
    [Fact]
    public void APreviewSizeIsAddedRemovedAndEditedOnSaveAndForgottenOnCancel()
    {
        using Bed bed = new Bed();
        GamePreviewSettings stored = bed.Store.Section<GamePreviewSettings>();

        // The user's own list, not the seeded one.
        stored.Seeded = true;
        stored.Presets.Add(new GamePreviewResolution("Deck", 1280, 800));
        stored.Presets.Add(new GamePreviewResolution("Phone", 1080, 2400));
        Assert.True(bed.Dialog.Open(bed.Root));

        Window window = bed.Window;
        Node previews = Part<Node>(window, "pref-previews");
        Button add = Part<Button>(window, "pref-preview-add");
        Assert.Equal(2, previews.ChildCount);

        // A row: its name, width, "x", height and Remove.
        Node deck = previews.GetChildAt(0)!;
        Assert.Equal(5, deck.ChildCount);
        Assert.Equal("Deck", ((TextField)deck.GetChildAt(0)!).Text);
        Assert.Equal(1280.0, ((NumberField)deck.GetChildAt(1)!).Value);
        Assert.Equal(800.0, ((NumberField)deck.GetChildAt(3)!).Value);

        // Cancel: nothing kept.
        Assert.True(add.HandleActivate());
        Assert.True(ButtonText(previews.GetChildAt(0)!, "Remove")!.HandleActivate());
        bed.Dialog.Cancel();
        Assert.Equal(2, stored.Presets.Count);
        Assert.Equal("Deck", stored.Presets[0].Name);

        // Opened again: two rows, made again.
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.Equal(2, previews.ChildCount);
        Assert.True(previews.GetChildAt(0)!.Displayed);

        // Deck removed, Phone's width edited, one added, one added and its name emptied.
        Assert.True(ButtonText(previews.GetChildAt(0)!, "Remove")!.HandleActivate());
        Assert.False(previews.GetChildAt(0)!.Displayed, "hidden");
        ((NumberField)previews.GetChildAt(1)!.GetChildAt(1)!).Value = 1440.0;
        Assert.True(add.HandleActivate());
        Assert.True(add.HandleActivate());
        Assert.Equal(4, previews.ChildCount);
        ((TextField)previews.GetChildAt(3)!.GetChildAt(0)!).Text = string.Empty;
        Assert.True(bed.Dialog.Save());
        Assert.Equal(2, stored.Presets.Count);
        Assert.Equal("Phone", stored.Presets[0].Name);
        Assert.Equal(1440u, stored.Presets[0].Width);
        Assert.Equal(2400u, stored.Presets[0].Height);
        Assert.Equal("Custom", stored.Presets[1].Name);
        Assert.Equal(1920u, stored.Presets[1].Width);
        Assert.Equal(1080u, stored.Presets[1].Height);

        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.Equal(2, previews.ChildCount);
        Assert.Equal("Phone", ((TextField)previews.GetChildAt(0)!.GetChildAt(0)!).Text);
    }

    /// A tab per contributed category, after the editor's own, contributions naming one category
    /// sharing it; each check shows its field's value at each open and writes it as it changes,
    /// before Save and kept on Cancel, as before.
    [Fact]
    public void ContributionsNamingOneCategoryShareItsTabAndTheirChecksApplyAsTheyChange()
    {
        using Bed bed = new Bed("#6d5bd8", "compact", true);
        Assert.True(bed.Dialog.Open(bed.Root));

        TabView tabs = Part<TabView>(bed.Window, "pref-tabs");
        Assert.Equal(8, tabs.PageCount);
        Assert.Equal(0, PageTitled(tabs, "Appearance"));
        Assert.Equal(1, PageTitled(tabs, "Export"));
        Assert.Equal(2, PageTitled(tabs, "Code"));
        Assert.Equal(3, PageTitled(tabs, "Agent access"));
        Assert.Equal(4, PageTitled(tabs, "Game preview"));
        Assert.Equal(5, PageTitled(tabs, "Shortcuts"));
        Assert.Equal(6, PageTitled(tabs, "Navigation"));
        Assert.Equal(7, PageTitled(tabs, "Audio"));

        // Both Navigation fields on its tab, in their order; Audio's on its own.
        List<CheckBox> navigation = [];
        Checks(tabs.GetPage(6)!, navigation);
        Assert.Equal(2, navigation.Count);
        Assert.Equal("Snap agents to the mesh", navigation[0].Text);
        Assert.Equal("Show the bake bounds", navigation[1].Text);

        List<CheckBox> audio = [];
        Checks(tabs.GetPage(7)!, audio);
        Assert.Single(audio);
        Assert.Equal("Mute in the background", audio[0].Text);

        // As the fields have them.
        Assert.True(navigation[0].Checked);
        Assert.False(navigation[1].Checked);
        Assert.False(audio[0].Checked);

        // Applied as it changes, and kept on Cancel.
        Assert.True(navigation[1].HandleActivate());
        Assert.True(bed.BakeBounds);
        Assert.True(audio[0].HandleActivate());
        Assert.True(bed.Muted);
        Assert.True(bed.Snapping, "the others untouched");
        bed.Dialog.Cancel();
        Assert.True(bed.BakeBounds);
        Assert.True(bed.Muted);

        // Changed elsewhere: opened again, shown as the field has it; the tabs made once.
        bed.Muted = false;
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.Equal(8, tabs.PageCount);
        Assert.False(audio[0].Checked);
        Assert.True(navigation[1].Checked);
    }

    [Fact]
    public void CodeShowsAPresetsCommandsToReadKeepsCommandsOwnAndSaveStoresTheChoice()
    {
        using Bed bed = new Bed();
        EditorCodeEditorSettings stored = bed.Store.Section<EditorCodeEditorSettings>();
        stored.FileCommand = "zed {file}:{line}";
        Assert.True(bed.Dialog.Open(bed.Root));

        Window window = bed.Window;
        Node editors = Part<Node>(window, "pref-code-editors");
        TextField file = Part<TextField>(window, "pref-code-file");
        TextField folder = Part<TextField>(window, "pref-code-folder");

        Button? builtIn = ButtonText(editors, "Built-in");
        Button? vscode = ButtonText(editors, "VS Code");
        Button? command = ButtonText(editors, "Command");
        Assert.NotNull(builtIn);
        Assert.NotNull(vscode);
        Assert.NotNull(command);

        // The default.
        Assert.True(builtIn.Checked);
        Assert.False(file.Enabled);

        // A preset's commands show, not to be edited.
        Assert.True(vscode.HandleActivate());
        Assert.True(vscode.Checked);
        Assert.False(builtIn.Checked);
        Assert.StartsWith("code ", file.Text, StringComparison.Ordinal);
        Assert.Equal("code {folder}", folder.Text);
        Assert.False(file.Enabled);

        // Command shows the user's own; what is typed survives a look at a preset.
        Assert.True(command.HandleActivate());
        Assert.True(file.Enabled);
        Assert.Equal("zed {file}:{line}", file.Text);
        file.Text = " subl {file}:{line}:{column} ";
        Assert.True(vscode.HandleActivate());
        Assert.True(command.HandleActivate());
        Assert.Equal(" subl {file}:{line}:{column} ", file.Text);
        Assert.True(bed.Dialog.Save());
        Assert.Equal("command", stored.Editor);
        Assert.Equal("subl {file}:{line}:{column}", stored.FileCommand);
        Assert.Equal(string.Empty, stored.FolderCommand);

        // Choosing a preset keeps the user's command for later.
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(command.Checked);
        Assert.True(vscode.HandleActivate());
        Assert.True(bed.Dialog.Save());
        Assert.Equal("vscode", stored.Editor);
        Assert.Equal("subl {file}:{line}:{column}", stored.FileCommand);
    }

    [Fact]
    public void ReloadOnSaveIsOnByDefaultAndSaveStoresIt()
    {
        using Bed bed = new Bed();
        Assert.True(EditorCodeEditorSettings.ReloadsOnSave(null));
        Assert.True(EditorCodeEditorSettings.ReloadsOnSave(bed.Store));
        Assert.True(bed.Dialog.Open(bed.Root));
        CheckBox reload = Part<CheckBox>(bed.Window, "pref-code-reload");
        Assert.True(reload.Checked);

        reload.Checked = false;
        Assert.True(bed.Dialog.Save());
        Assert.False(EditorCodeEditorSettings.ReloadsOnSave(bed.Store));

        // Shown as stored when opened again.
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.False(reload.Checked);
    }

    private static T Part<T>(Node node, string id)
        where T : Node
    {
        T? found = node.FindElement(id) as T;
        Assert.True(found != null, $"{id} is in the markup");
        return found;
    }

    /// The button showing `text` under `node` (an accent's segment, made by code, has no id).
    private static Button? ButtonText(Node node, string text)
    {
        if ((node is Button button) && (button.Text == text))
        {
            return button;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Button? found = ButtonText(node.GetChildAt(i)!, text);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-4f;

    private static string Percent(float scale) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)((scale * 100.0f) + 0.5f)}%");

    /// The chord capture buttons under `node`, in the tree's order (a row per action).
    private static void Captures(Node node, List<ShortcutCaptureButton> outCaptures)
    {
        if (node is ShortcutCaptureButton capture)
        {
            outCaptures.Add(capture);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Captures(node.GetChildAt(i)!, outCaptures);
        }
    }

    /// The index of the page titled `title`, or -1.
    private static int PageTitled(TabView tabs, string title)
    {
        for (int i = 0; i < tabs.PageCount; i++)
        {
            if ((tabs.GetPage(i) is TabPage page) && (page.Title == title))
            {
                return i;
            }
        }

        return -1;
    }

    /// The check boxes under `node`, in the tree's order.
    private static void Checks(Node node, List<CheckBox> outBoxes)
    {
        if (node is CheckBox checkBox)
        {
            outBoxes.Add(checkBox);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Checks(node.GetChildAt(i)!, outBoxes);
        }
    }

    /// The one check box showing `text` under `node`; null when none does, or more than one.
    private static CheckBox? CheckTexted(Node node, string text)
    {
        List<CheckBox> boxes = [];
        Checks(node, boxes);

        CheckBox? found = null;
        foreach (CheckBox checkBox in boxes)
        {
            if (checkBox.Text == text)
            {
                if (found != null)
                {
                    return null;
                }

                found = checkBox;
            }
        }

        return found;
    }

    /// The Shortcuts tab shown, its capture buttons in the tree's order.
    private static List<ShortcutCaptureButton> ShowShortcutsTab(Bed bed)
    {
        TabView tabs = Part<TabView>(bed.Window, "pref-tabs");
        int shortcuts = PageTitled(tabs, "Shortcuts");
        Assert.True(shortcuts >= 0);
        tabs.SelectedIndex = shortcuts;
        bed.Root.UpdateLayout();

        List<ShortcutCaptureButton> captures = [];
        Captures(bed.Window, captures);
        return captures;
    }

    /// A GUI scene for the dialog to open over, the user's store (violet), two actions (Save on
    /// Ctrl+S, Open on Ctrl+O), a contributed Navigation category (one check, Snapping), the looks
    /// it showed, the warnings it said, the persists it asked for and the times it told the MCP
    /// host.
    private sealed class Bed : IDisposable
    {
        /// `moreCategories`: Audio, then a second Navigation contribution, after the first.
        internal Bed(string accent = "#6d5bd8", string density = "compact",
            bool moreCategories = false)
        {
            Root = GuiFixtures.NewScene(1000.0f, 700.0f);
            Store.Section<EditorUiSettings>().Accent = accent;
            Store.Section<EditorUiSettings>().Density = density;
            Declare("file.save", "Save", "ctrl-s");
            Declare("file.open", "Open", "ctrl-o");

            Contribute("Navigation", "Snap agents to the mesh", () => Snapping,
                on => Snapping = on);
            if (moreCategories)
            {
                Contribute("Audio", "Mute in the background", () => Muted, on => Muted = on);
                Contribute("Navigation", "Show the bake bounds", () => BakeBounds,
                    on => BakeBounds = on);
            }

            Dialog = new EditorPreferencesDialog(
                new EditorPreferencesServices
                {
                    User = Store,
                    Actions = Actions,
                    Warn = Warnings.Add,
                    Contributions = Contributions,
                    McpChanged = () => McpChanged++,
                    ExportChanged = () => ExportChanged++,
                    PickFolder = (from, chosen) =>
                    {
                        FolderFrom = from;
                        chosen("/picked/folder");
                    },
                    ShowLook = look =>
                    {
                        EditorLook copy = new EditorLook();
                        copy.Set(look);
                        Shown.Add(copy);
                    },
                    Persist = () =>
                    {
                        Persisted++;
                        return PersistHolds;
                    },
                },
                MarkupFixtures.LoadMarkup(EditorPreferencesDialog.MarkupPath));
        }

        internal SceneRoot Root { get; }

        internal SettingsStore Store { get; } = new SettingsStore();

        internal EditorActionRegistry Actions { get; } = new EditorActionRegistry();

        /// Outlives the dialog (the context's would).
        internal List<EditorSettingsContribution> Contributions { get; } = [];

        /// A contributed setting, Navigation's "Snap agents to the mesh".
        internal bool Snapping { get; set; } = true;

        /// Two more fields: Audio's "Mute in the background" and Navigation's "Show the bake
        /// bounds".
        internal bool Muted { get; set; }

        internal bool BakeBounds { get; set; }

        internal int McpChanged { get; private set; }

        internal int ExportChanged { get; private set; }

        /// Where the folder dialog was asked to start; empty until it is asked.
        internal string FolderFrom { get; private set; } = string.Empty;

        internal List<string> Warnings { get; } = [];

        internal List<EditorLook> Shown { get; } = [];

        internal int Persisted { get; private set; }

        /// What a persist answers.
        internal bool PersistHolds { get; set; } = true;

        internal EditorPreferencesDialog Dialog { get; }

        internal EventDispatcher Dispatcher => Root.EventDispatcher;

        internal Window Window => Dialog.Window!;

        internal EditorLook Last => Shown[^1];

        internal EditorUiSettings Ui => Store.Find<EditorUiSettings>()!;

        internal bool Press(KeyCode key, uint modifiers = 0) =>
            Root.EventDispatcher.InjectKeyDown((uint)key, modifiers);

        public void Dispose() => Dialog.Detach();

        private void Contribute(string category, string label, Func<bool> get,
            System.Action<bool> set)
        {
            EditorSettingsContribution contribution =
                new EditorSettingsContribution(category);
            contribution.Bools.Add(new EditorSettingsBoolField(label, string.Empty, get, set));
            Contributions.Add(contribution);
        }

        private void Declare(string id, string label, string keys)
        {
            EditorActionDeclaration d = new EditorActionDeclaration(id, label, string.Empty,
                "File/" + label)
            {
                Shortcut = EditorShortcut.Of(keys),
                Execute = page => { },
            };

            Assert.True(Actions.Register(d));
        }
    }
}
