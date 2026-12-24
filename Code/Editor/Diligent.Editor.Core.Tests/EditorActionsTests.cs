using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;

// Effect (what changes), Menu (action items).
using Diligent.GUI;
using Xunit;

using static Diligent.Xml.Serialization.XmlFormat;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Core.Tests;

/// The action registry on a real EditorContext: declarations bound through the subject page and the
/// interface it publishes, the pulled enabled and checked states, Execute as the one funnel with its
/// refusals, the shortcut table (defaults, overrides, collisions, reset) and the change notice an
/// Effect follows; the refusals of a bad or duplicate registration; a menu's items from the
/// declarations; a chord as the surfaces spell it; an override kept by the editor before chords were
/// text.
public sealed class EditorActionsTests
{
    private static EditorShortcut CtrlS => EditorShortcut.Of("ctrl-s");

    private static EditorShortcut F5 => EditorShortcut.Of("f5");

    /// A plugin's action leaves the registry as its plugin unloads: the others keep their places and
    /// their lookups, and a shortcut the user bound to it holds again when it comes back.
    [Fact]
    public void AnUnregisteredActionIsGoneTheRestStillFoundItsUserShortcutKept()
    {
        EditorContext context = new EditorContext();
        EditorActionRegistry actions = context.Actions;
        Assert.True(actions.Register(Declare("a.one", "Label")));
        Assert.True(actions.Register(Declare("b.two", "Label")));
        Assert.True(actions.Register(Declare("c.three", "Label")));
        Assert.True(actions.Rebind("b.two", EditorShortcut.Of("ctrl-k")).IsOk);
        Assert.True(actions.Unregister("b.two"));

        // Gone already.
        Assert.False(actions.Unregister("b.two"));
        Assert.Equal(2, actions.Count);
        Assert.Null(actions.Find("b.two"));
        Assert.Equal("c.three", actions.Find("c.three")!.Id);
        Assert.Equal("a.one", actions.Actions[0].Id);
        Assert.Equal("c.three", actions.Actions[1].Id);
        Assert.True(actions.Register(Declare("b.two", "Back")));
        Assert.Equal(EditorShortcut.Of("ctrl-k"), actions.Shortcut("b.two"));
    }

    [Fact]
    public void DeclarationsBindThroughTheSubjectPageAndExecuteIsTheFunnel()
    {
        EditorContext context = new EditorContext();
        EditorActionRegistry actions = context.Actions;
        int changes = 0;

        // A surface following the actions.
        using Effect watch = new Effect(() =>
        {
            actions.TrackChanges();
            changes++;
        });
        Assert.Equal(1u, watch.RunCount);

        // Its first run reads them; the changes are what follow.
        changes = 0;

        // Editor-wide, always enabled.
        int exits = 0;
        EditorActionDeclaration exit =
            new EditorActionDeclaration("file.exit", "Exit", string.Empty, "File/Exit");
        exit.Execute = page => exits++;
        Assert.True(actions.Register(exit));

        // Over the subject page: enabled while it is dirty, executes its Save.
        EditorActionDeclaration save = new EditorActionDeclaration("page.save", "Save");
        save.Shortcut = CtrlS;
        save.Enabled = page => (page != null) && page.IsDirty;
        save.Execute = page => _ = page!.Save();
        Assert.True(actions.Register(save));

        // Over the interface the subject publishes: a Toggle whose checked state is the run.
        EditorActionDeclaration simulate = new EditorActionDeclaration("sim.run", "Simulate");
        simulate.Kind = EditorActionKind.Toggle;
        simulate.Shortcut = F5;
        simulate.Enabled = page => page is ISimulating;
        simulate.Checked = page => (page is ISimulating sim) && sim.Running;
        simulate.Execute = page =>
        {
            ISimulating running = (ISimulating)page!;
            if (running.Running)
            {
                running.Stop();
            }
            else
            {
                running.Start();
            }
        };
        Assert.True(actions.Register(simulate));
        Assert.Equal(3, changes);
        Assert.Equal(3, actions.Count);

        // Registration order.
        Assert.Equal("file.exit", actions.Actions[0].Id);
        Assert.Equal("sim.run", actions.Actions[2].Id);
        Assert.Equal("Save", actions.Find("page.save")!.Label);
        Assert.Null(actions.Find("nobody.home"));

        // No page: the editor-wide action runs, the page-bound ones are disabled and refused.
        Assert.True(actions.IsEnabled("file.exit"));
        Assert.False(actions.IsEnabled("page.save"));
        Assert.False(actions.IsEnabled("sim.run"));
        Assert.False(actions.IsEnabled("nobody.home"));
        Assert.True(actions.Execute("file.exit").IsOk);
        Assert.Equal(1, exits);
        Assert.Equal(ErrorCode.NotSupported, actions.Execute("page.save").Error);
        Assert.Equal(ErrorCode.NotFound, actions.Execute("nobody.home").Error);

        // A plain page, dirty: save is enabled and saves IT; simulate stays disabled.
        PlainPage plain = (PlainPage)context.AdoptPage(new PlainPage())!;

        // Clean.
        Assert.False(actions.IsEnabled("page.save"));
        plain.MarkDirty();
        Assert.True(actions.IsEnabled("page.save"));
        Assert.False(actions.IsEnabled("sim.run"));
        Assert.True(actions.Execute("page.save").IsOk);
        Assert.Equal(1, plain.Saves);

        // Clean again, pulled.
        Assert.False(actions.IsEnabled("page.save"));
        Assert.Equal(ErrorCode.NotSupported, actions.Execute("sim.run").Error);

        // A sim page active: the toggle is enabled, its checked state follows the run.
        SimPage sim = (SimPage)context.AdoptPage(new SimPage())!;
        Assert.Equal(sim, context.ActivePage);
        Assert.True(actions.IsEnabled("sim.run"));
        Assert.False(actions.IsChecked("sim.run"));
        Assert.True(actions.Execute("sim.run").IsOk);
        Assert.True(sim.IsRunning);
        Assert.True(actions.IsChecked("sim.run"));
        Assert.True(actions.Execute("sim.run").IsOk);
        Assert.False(sim.IsRunning);

        // A Command is never checked.
        Assert.False(actions.IsChecked("file.exit"));

        // Back on the plain page the toggle is out of reach through the active subject; a surface
        // that names the sim page still reaches it (a page's own toolbar in a split layout), and a
        // named subject answers about ITSELF.
        context.SetActivePage(plain);
        Assert.False(actions.IsEnabled("sim.run"));
        Assert.True(actions.IsEnabled("sim.run", sim));
        Assert.True(actions.Execute("sim.run", sim).IsOk);
        Assert.True(sim.IsRunning);
        Assert.True(actions.IsChecked("sim.run", sim));

        // The active subject is the plain page.
        Assert.False(actions.IsChecked("sim.run"));

        // Clean.
        Assert.Equal(ErrorCode.NotSupported, actions.Execute("page.save", plain).Error);
        plain.MarkDirty();
        context.SetActivePage(sim);

        // The active sim page is clean; the named plain page is dirty.
        Assert.False(actions.IsEnabled("page.save"));
        Assert.True(actions.IsEnabled("page.save", plain));
        Assert.True(actions.Execute("page.save", plain).IsOk);
        Assert.Equal(2, plain.Saves);

        // A bare registry has no subject: page-bound actions see null.
        EditorActionRegistry bare = new EditorActionRegistry();
        EditorActionDeclaration needsPage = Declare("needs.page", "Needs a page");
        needsPage.Enabled = page => page != null;
        Assert.True(bare.Register(needsPage));
        Assert.Null(bare.Subject);
        Assert.False(bare.IsEnabled("needs.page"));
        Assert.True(bare.IsEnabled("needs.page", plain));
    }

    [Fact]
    public void TheShortcutTableDefaultsOverridesCollisionsAndReset()
    {
        EditorContext context = new EditorContext();
        EditorActionRegistry actions = context.Actions;
        EditorActionDeclaration save = Declare("page.save", "Save");
        save.Shortcut = CtrlS;
        Assert.True(actions.Register(save));
        EditorActionDeclaration run = Declare("sim.run", "Simulate");
        run.Shortcut = F5;
        run.AlternateShortcut = EditorShortcut.Of("f6");
        Assert.True(actions.Register(run));

        // No chord.
        Assert.True(actions.Register(Declare("view.reset", "Reset Layout")));
        int changes = 0;

        // A surface following the actions.
        using Effect watch = new Effect(() =>
        {
            actions.TrackChanges();
            changes++;
        });
        Assert.Equal(1u, watch.RunCount);

        // Its first run reads them; the changes are what follow.
        changes = 0;

        Assert.Equal(CtrlS, actions.Shortcut("page.save"));
        Assert.False(actions.Shortcut("view.reset").IsSet);
        Assert.False(actions.Shortcut("nobody.home").IsSet);
        Assert.Equal(actions.Find("page.save"), actions.HolderOf(CtrlS));

        // The unset chord is nobody's.
        Assert.Null(actions.HolderOf(new EditorShortcut()));

        // An alternate is taken.
        Assert.Equal(actions.Find("sim.run"), actions.HolderOf(EditorShortcut.Of("f6")));
        Assert.Equal(EditorShortcut.Of("f6"), actions.AlternateShortcut("sim.run"));
        Assert.False(actions.HasOverride("page.save"));

        // A free chord binds; the declaration's default no longer applies.
        EditorShortcut ctrlShiftS = EditorShortcut.Of("ctrl-shift-s");
        Assert.True(actions.Rebind("page.save", ctrlShiftS).IsOk);
        Assert.Equal(1, changes);
        Assert.Equal(ctrlShiftS, actions.Shortcut("page.save"));
        Assert.True(actions.HasOverride("page.save"));
        Assert.Null(actions.HolderOf(CtrlS));
        Assert.Equal(actions.Find("page.save"), actions.HolderOf(ctrlShiftS));

        // Another action's chord is refused, naming the holder; nothing changes.
        Assert.Equal(ErrorCode.AlreadyExists,
            actions.Rebind("view.reset", F5, out EditorActionDeclaration? holder).Error);
        Assert.NotNull(holder);
        Assert.Equal("sim.run", holder.Id);
        Assert.Equal(1, changes);
        Assert.False(actions.Shortcut("view.reset").IsSet);

        // An alternate cannot be taken.
        Assert.Equal(ErrorCode.AlreadyExists,
            actions.Rebind("view.reset", EditorShortcut.Of("f6")).Error);

        // An action may keep its own chord through Rebind (the settings page re-applies).
        Assert.True(actions.Rebind("sim.run", F5).IsOk);
        Assert.Equal(F5, actions.Shortcut("sim.run"));

        // The chord an override freed is available to another action.
        Assert.True(actions.Rebind("view.reset", CtrlS).IsOk);
        Assert.Equal(actions.Find("view.reset"), actions.HolderOf(CtrlS));

        // Clearing is an override that is unset: "no shortcut", on purpose, distinct from the
        // default.
        Assert.True(actions.Rebind("sim.run", new EditorShortcut()).IsOk);
        Assert.False(actions.Shortcut("sim.run").IsSet);
        Assert.True(actions.HasOverride("sim.run"));
        Assert.Null(actions.HolderOf(F5));

        // Resetting forgets the override: the default is back.
        actions.ResetShortcut("sim.run");
        Assert.Equal(F5, actions.Shortcut("sim.run"));
        Assert.False(actions.HasOverride("sim.run"));
        int before = changes;
        actions.ResetShortcut("sim.run");

        // Nothing to forget: no change.
        Assert.Equal(before, changes);
        Assert.Equal(ErrorCode.NotFound, actions.Rebind("nobody.home", F5).Error);
    }

    [Fact]
    public void ABadOrDuplicateRegistrationIsRefusedAndTheFirstStands()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        Assert.False(actions.Register(Declare(string.Empty, "Nameless")));
        Assert.False(actions.Register(Declare("x.y", string.Empty)));

        // Execute unset.
        Assert.False(actions.Register(new EditorActionDeclaration("x.y", "No body")));
        Assert.Equal(0, actions.Count);

        int first = 0;
        int second = 0;
        EditorActionDeclaration a = new EditorActionDeclaration("x.y", "First");
        a.Execute = page => first++;
        EditorActionDeclaration b = new EditorActionDeclaration("x.y", "Second");
        b.Execute = page => second++;
        Assert.True(actions.Register(a));
        Assert.False(actions.Register(b));
        Assert.Equal(1, actions.Count);
        Assert.Equal("First", actions.Find("x.y")!.Label);
        Assert.True(actions.Execute("x.y").IsOk);
        Assert.Equal(1, first);
        Assert.Equal(0, second);
    }

    [Fact]
    public void AMenusItemsComeFromTheDeclarationsOverASubjectWithTheirChords()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        int runs = 0;
        EditorActionDeclaration run = new EditorActionDeclaration("sim.run", "Simulate");
        run.Shortcut = F5;
        run.Enabled = page => page != null;
        run.Execute = page => runs++;
        Assert.True(actions.Register(run));
        Assert.True(actions.Register(Declare("file.exit", "Exit")));

        SimPage page = new SimPage();
        Menu menu = new Menu();
        Assert.Equal(2,
            actions.AppendActionItems(menu, page, "sim.run", "nobody.home", "file.exit"));
        List<MenuItem> items = [];
        ItemsOf(menu, items);
        Assert.Equal(2, items.Count);
        Assert.Equal("Simulate", items[0].Text);

        // Its chord, as the menu shows it.
        Assert.Equal("F5", items[0].Shortcut);
        Assert.True(items[0].Enabled);
        Assert.Equal("Exit", items[1].Text);

        // No chord, no shortcut column.
        Assert.Equal(string.Empty, items[1].Shortcut);
        _ = items[0].HandleActivate();
        Assert.Equal(1, runs);

        // Over no subject the page-bound item is disabled; its click is refused by the registry.
        Menu bare = new Menu();
        Assert.Equal(1, actions.AppendActionItems(bare, null, "sim.run"));
        List<MenuItem> bareItems = [];
        ItemsOf(bare, bareItems);
        Assert.Single(bareItems);
        Assert.False(bareItems[0].Enabled);
        _ = bareItems[0].HandleActivate();
        Assert.Equal(1, runs);
    }

    [Fact]
    public void AChordIsSpelledAsAShortcutColumnShowsIt()
    {
        Assert.Equal(string.Empty, new EditorShortcut().ToString());
        Assert.Equal("Ctrl+S", CtrlS.ToString());
        Assert.Equal("F5", F5.ToString());
        Assert.Equal("Ctrl+Shift+Z", EditorShortcut.Of("ctrl-shift-z").ToString());
        Assert.Equal("Alt+PgUp", EditorShortcut.Of("alt-pageup").ToString());
        Assert.Equal("Del", EditorShortcut.Of("delete").ToString());

        // As a binding writes it, which Of reads back; a name the keymap does not know is unset.
        Assert.Equal("ctrl-shift-z", EditorShortcut.Of("ctrl-shift-z").Keys());
        Assert.Equal(string.Empty, new EditorShortcut().Keys());
        Assert.False(EditorShortcut.Of("ctrl-nokey").IsSet);

        // A binding may name its modifiers in any order.
        Assert.Equal(EditorShortcut.Of("ctrl-shift-s"), EditorShortcut.Of("shift-ctrl-s"));
    }

    [Fact]
    public void ShortcutOverridesPersistThroughTheSectionWithUnknownIdsKeptAndCollisionsSkipped()
    {
        EditorSerializables.RegisterAll();
        EditorContext context = new EditorContext();
        EditorActionRegistry actions = context.Actions;
        EditorActionDeclaration save = Declare("page.save", "Save");
        save.Shortcut = CtrlS;
        Assert.True(actions.Register(save));
        EditorActionDeclaration run = Declare("sim.run", "Simulate");
        run.Shortcut = F5;
        Assert.True(actions.Register(run));
        Assert.True(actions.Register(Declare("view.reset", "Reset Layout")));
        EditorShortcut ctrlShiftS = EditorShortcut.Of("ctrl-shift-s");
        Assert.True(actions.Rebind("page.save", ctrlShiftS).IsOk);

        // Cleared on purpose.
        Assert.True(actions.Rebind("sim.run", new EditorShortcut()).IsOk);

        // Capture: only the overridden ones; an entry for an id this build never registered stays.
        SettingsStore store = new SettingsStore();
        EditorShortcutSettings section = store.Section<EditorShortcutSettings>();

        // A domain not loaded here.
        section.Overrides.Add(new ShortcutOverrideEntry { Id = "terrain.sculpt", Keys = "t" });
        Assert.Equal(3, section.Capture(actions));
        Assert.Equal(ctrlShiftS, section.Find("page.save")!.Chord);
        Assert.False(section.Find("sim.run")!.Chord.IsSet);
        Assert.Null(section.Find("view.reset"));
        Assert.NotNull(section.Find("terrain.sculpt"));

        // A reset override leaves the section on the next capture.
        actions.ResetShortcut("sim.run");
        Assert.Equal(2, section.Capture(actions));
        Assert.Null(section.Find("sim.run"));

        // Through the store and back.
        MemoryStream buffer = new MemoryStream();
        SerializerFactory factory = XmlSerializerFactory();
        Assert.True(store.Save(buffer, factory).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);
        EditorShortcutSettings? back = loaded.Find<EditorShortcutSettings>();
        Assert.NotNull(back);
        Assert.Equal(2, back.Overrides.Count);
        Assert.Equal(ctrlShiftS, back.Find("page.save")!.Chord);
        Assert.Equal(EditorShortcut.Of("t"), back.Find("terrain.sculpt")!.Chord);

        // Kept as a binding writes it.
        Assert.Equal("ctrl-shift-s", back.Find("page.save")!.Keys);

        // Apply to a fresh registry: the known override binds, the unknown id is skipped, and a
        // chord another action holds is refused and skipped (the holder keeps it).
        EditorContext other = new EditorContext();
        EditorActionRegistry fresh = other.Actions;
        EditorActionDeclaration freshSave = Declare("page.save", "Save");
        freshSave.Shortcut = CtrlS;
        Assert.True(fresh.Register(freshSave));
        EditorActionDeclaration taken = Declare("edit.other", "Other");
        taken.Shortcut = ctrlShiftS;
        Assert.True(fresh.Register(taken));
        Assert.Equal(0, back.ApplyTo(fresh));
        Assert.Equal(CtrlS, fresh.Shortcut("page.save"));
        Assert.False(fresh.HasOverride("page.save"));

        // Free the chord: the override applies on the next apply; the unknown id still counts
        // nothing.
        Assert.True(fresh.Rebind("edit.other", new EditorShortcut()).IsOk);
        Assert.Equal(1, back.ApplyTo(fresh));
        Assert.Equal(ctrlShiftS, fresh.Shortcut("page.save"));
        Assert.Null(fresh.Find("terrain.sculpt"));
    }

    [Fact]
    public void StagedShortcutEditsApplyTogetherWithSwapsResetsAndNamedCollisions()
    {
        EditorContext context = new EditorContext();
        EditorActionRegistry actions = context.Actions;
        EditorShortcut ctrlZ = EditorShortcut.Of("ctrl-z");
        EditorShortcut ctrlY = EditorShortcut.Of("ctrl-y");
        (string Id, EditorShortcut Chord)[] declared =
        [
            ("page.save", CtrlS),
            ("edit.undo", ctrlZ),
            ("edit.redo", ctrlY),
            ("sim.run", F5),
            ("view.reset", new EditorShortcut()),
        ];
        foreach ((string id, EditorShortcut chord) in declared)
        {
            EditorActionDeclaration d = Declare(id, id);
            d.Shortcut = chord;
            Assert.True(actions.Register(d));
        }

        EditorShortcutSettings section = new EditorShortcutSettings();

        ShortcutEdits edits = new ShortcutEdits();
        Assert.True(edits.IsEmpty);

        // A chord for a bare action; a swap of undo and redo; a reset of one with an override.
        Assert.True(actions.Rebind("sim.run", EditorShortcut.Of("f7")).IsOk);
        edits.Set("view.reset", EditorShortcut.Of("f6"));
        edits.Set("edit.undo", ctrlY);
        edits.Set("edit.redo", ctrlZ);
        edits.Reset("sim.run");

        // Re-staged: still one entry.
        edits.Set("view.reset", EditorShortcut.Of("f6"));
        Assert.Equal(4, edits.Count);
        Assert.True(edits.Pending("sim.run")!.Reset);
        edits.Set("page.save", CtrlS);
        edits.Discard("page.save");

        // sim.run's DEFAULT comes back through the reset, so F5 collides with it.
        edits.Set("page.save", F5);
        Assert.Equal(5, edits.Count);

        List<string> collisions = [];
        int applied = edits.Apply(actions, section, collisions);
        Assert.True(edits.IsEmpty);
        Assert.Equal(EditorShortcut.Of("f6"), actions.Shortcut("view.reset"));
        Assert.Equal(ctrlY, actions.Shortcut("edit.undo"));
        Assert.Equal(ctrlZ, actions.Shortcut("edit.redo"));
        Assert.Equal(F5, actions.Shortcut("sim.run"));
        Assert.False(actions.HasOverride("sim.run"));

        // The collision: page.save wanted F5, sim.run's default holds it; page.save is back to its
        // own.
        Assert.Equal(CtrlS, actions.Shortcut("page.save"));
        Assert.False(actions.HasOverride("page.save"));
        Assert.Single(collisions);
        Assert.StartsWith("F5: 'sim.run' holds it", collisions[0], StringComparison.Ordinal);
        Assert.Equal(4, applied);

        // The section holds the overrides that stand: three.
        Assert.Equal(3, section.Overrides.Count);
        Assert.Equal(ctrlY, section.Find("edit.undo")!.Chord);
        Assert.Null(section.Find("page.save"));
        Assert.Null(section.Find("sim.run"));

        // An id nobody registered is dropped quietly.
        edits.Set("nobody.home", F5);
        Assert.Equal(0, edits.Apply(actions, section, collisions));
        Assert.Single(collisions);
    }

    [Fact]
    public void AnOverrideKeptAsAKeyCodeBeforeChordsWereTextReadsAsItsKeys()
    {
        // The old UI module's codes were SDL's scancodes (the USB HID usages) with SDL's modifier
        // bits: T is 23, F5 62, Delete 76, Z 29, Page Up 75; LeftCtrl 0x0040, LeftShift 0x0001,
        // RightShift 0x0002, LeftAlt 0x0100.
        Assert.Equal("ctrl-t", ShortcutOverrideEntry.LegacyChordKeys(23, 0x0040));
        Assert.Equal("f5", ShortcutOverrideEntry.LegacyChordKeys(62, 0));
        Assert.Equal("shift-delete", ShortcutOverrideEntry.LegacyChordKeys(76, 0x0001));
        Assert.Equal("ctrl-shift-z", ShortcutOverrideEntry.LegacyChordKeys(29, 0x0042));

        // In the order a binding writes them.
        Assert.Equal("shift-alt-pageup", ShortcutOverrideEntry.LegacyChordKeys(75, 0x0101));

        // SDL runs the digits 1 to 9, then 0.
        Assert.Equal("0", ShortcutOverrideEntry.LegacyChordKeys(39, 0));
        Assert.Equal("f13", ShortcutOverrideEntry.LegacyChordKeys(104, 0));
        Assert.Equal("numpad5", ShortcutOverrideEntry.LegacyChordKeys(93, 0));
        Assert.Equal(string.Empty, ShortcutOverrideEntry.LegacyChordKeys(0, 0));

        // A modifier key alone is no chord.
        Assert.Equal(string.Empty, ShortcutOverrideEntry.LegacyChordKeys(224, 0x0040));
        Assert.Equal(EditorShortcut.Of("ctrl-shift-z"),
            EditorShortcut.Of(ShortcutOverrideEntry.LegacyChordKeys(29, 0x0042)));

        // A settings file the editor saved then: the store reads it, each override as its keys, "no
        // shortcut" (key 0) still none; saved again, it is text.
        EditorSerializables.RegisterAll();
        SerializerFactory factory = XmlSerializerFactory();
        MemoryStream buffer = new MemoryStream();
        {
            LegacyShortcutSection legacy = new LegacyShortcutSection();

            // Ctrl+Shift+S.
            legacy.Overrides.Add(new LegacyOverrideEntry("page.save", 22, 0x0041));

            // Cleared on purpose.
            legacy.Overrides.Add(new LegacyOverrideEntry("sim.run", 0, 0));

            // T.
            legacy.Overrides.Add(new LegacyOverrideEntry("terrain.sculpt", 23, 0));
            SerializerContext? writing = factory(buffer, SerializeMode.Write);
            Assert.NotNull(writing);
            Serializer archive = writing.Serializer!;

            // A self describing file has no format version to write.
            Assert.True(archive.IsSelfDescribing);
            uint count = 1;
            archive.Key("sections");
            archive.BeginArray(ref count);
            archive.BeginObject();
            archive.Key("typeName");
            string typeName = typeof(EditorShortcutSettings).FullName!;
            archive.Text(ref typeName);
            archive.BeginFramedRegion();
            archive.Key("payload");
            archive.BeginObject();
            legacy.Serialize(archive);
            archive.EndObject();
            archive.EndFramedRegion();
            archive.EndObject();
            archive.EndArray();
            Assert.True(archive.IsOk);
            writing.Flush(buffer);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);
        EditorShortcutSettings? section = loaded.Find<EditorShortcutSettings>();
        Assert.NotNull(section);
        Assert.Equal(3, section.Overrides.Count);
        Assert.Equal("ctrl-shift-s", section.Find("page.save")!.Keys);
        Assert.Equal(EditorShortcut.Of("ctrl-shift-s"), section.Find("page.save")!.Chord);
        Assert.Equal(string.Empty, section.Find("sim.run")!.Keys);
        Assert.False(section.Find("sim.run")!.Chord.IsSet);
        Assert.Equal("t", section.Find("terrain.sculpt")!.Keys);

        // It applies as any override does.
        EditorContext context = new EditorContext();
        EditorActionDeclaration save = Declare("page.save", "Save");
        save.Shortcut = CtrlS;
        Assert.True(context.Actions.Register(save));
        Assert.Equal(1, section.ApplyTo(context.Actions));
        Assert.Equal(EditorShortcut.Of("ctrl-shift-s"), context.Actions.Shortcut("page.save"));

        // Saved again it is version 2, the chord as text, and reads back the same.
        MemoryStream again = new MemoryStream();
        Assert.True(loaded.Save(again, factory).IsOk);
        string text = Encoding.UTF8.GetString(again.Bytes);
        Assert.Contains("ctrl-shift-s", text, StringComparison.Ordinal);
        _ = again.Seek(0, System.IO.SeekOrigin.Begin);
        SettingsStore reloaded = new SettingsStore();
        Assert.True(reloaded.Load(again, factory).IsOk);
        EditorShortcutSettings? back = reloaded.Find<EditorShortcutSettings>();
        Assert.NotNull(back);
        Assert.Equal(3, back.Overrides.Count);
        Assert.Equal("ctrl-shift-s", back.Find("page.save")!.Keys);
        Assert.Equal(EditorShortcut.Of("t"), back.Find("terrain.sculpt")!.Chord);
    }

    private static EditorActionDeclaration Declare(string id, string label)
    {
        EditorActionDeclaration d = new EditorActionDeclaration(id, label);
        d.Execute = page => { };
        return d;
    }

    /// A menu's items, in order (the rows AppendActionItems added).
    private static void ItemsOf(Node node, List<MenuItem> outItems)
    {
        if (node is MenuItem item)
        {
            outItems.Add(item);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                ItemsOf(child, outItems);
            }
        }
    }

    /// A page kind an action can address: it publishes ISimulating (start and stop a run).
    private interface ISimulating
    {
        bool Running { get; }

        void Start();

        void Stop();
    }

    private sealed class SimPage : EditorPage, ISimulating
    {
        public int Saves { get; private set; }

        public bool IsRunning { get; private set; }

        public override string Title => "sim";

        public bool Running => IsRunning;

        public override Result Save()
        {
            Saves++;
            ClearDirty();
            return Result.Ok;
        }

        public void Start() => IsRunning = true;

        public void Stop() => IsRunning = false;
    }

    private sealed class PlainPage : EditorPage
    {
        public int Saves { get; private set; }

        public override string Title => "plain";

        public override Result Save()
        {
            Saves++;
            ClearDirty();
            return Result.Ok;
        }
    }

    /// An override as the editor kept it before chords were text: ShortcutOverrideEntry's version 1
    /// layout (the old UI module's key code and modifier bits) under its identity.
    internal sealed class LegacyOverrideEntry : ISerializable
    {
        public LegacyOverrideEntry()
        {
        }

        public LegacyOverrideEntry(string id, uint key, uint modifiers)
        {
            Id = id;
            Key = key;
            Modifiers = modifiers;
        }

        public string Id = string.Empty;

        public uint Key;

        public uint Modifiers;

        public void Serialize(ISerializer ar)
        {
            VersionedPayload.Begin(ar, ShortcutOverrideEntry.TypeId, 1);
            ar.BeginObject();
            Serializing.Serialize(ar, "id", ref Id);
            Serializing.SerializeValue(ar, "key", ref Key);
            Serializing.SerializeValue(ar, "modifiers", ref Modifiers);
            ar.EndObject();
            VersionedPayload.End(ar);
        }
    }

    /// The shortcut section holding those, as its generated body writes it.
    internal sealed class LegacyShortcutSection : ISerializable
    {
        public List<LegacyOverrideEntry> Overrides { get; } = [];

        public void Serialize(ISerializer ar)
        {
            VersionedPayload.Begin(ar, EditorShortcutSettings.StableTypeId,
                EditorShortcutSettings.DataVersion);
            ar.BeginObject();
            ar.Key("overrides");
            Serializing.SerializeObjectList(ar, Overrides);
            ar.EndObject();
            VersionedPayload.End(ar);
        }
    }
}
