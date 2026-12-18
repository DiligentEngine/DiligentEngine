using System.Collections.Generic;
using System.Text;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Run.Tests;

/// A run's saves: the global store and the slots in one folder. Slots apart from the global store,
/// opened, read, listed by the time saved inside each, copied, deleted; names folded; the two write
/// rules; unreadable files. Every time comes from a clock the test sets, so nothing sleeps.
public sealed class RunSavesTests
{
    private long m_now = 1000;

    [Fact]
    public void ASlotsValuesAreApartFromTheGlobalStoresAndBothAreWrittenWhereTheyBelong()
    {
        string folder = FreshFolder("apart");
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        m_now = 1000;
        saves.Open(folder);
        SaveStoreHandle global = saves.GlobalHandle;
        SaveStoreHandle slot = saves.OpenSlot("one");
        Assert.True(slot.IsSet);
        Assert.True(FileExists(File(folder, "slot-one.save.xml")), "made at once");
        Assert.True(saves.SlotTime("one") == 0, "never saved yet");
        SetInt(saves, global, "fairs", 2);
        SetInt(saves, slot, "errands", 3);
        Assert.Equal(-1, GetInt(saves, global, "errands"));
        Assert.Equal(-1, GetInt(saves, slot, "fairs"));
        Assert.True(saves.Flush());

        SaveFile global2 = new SaveFile();
        _ = global2.Open(File(folder, "global.save.xml"));
        Assert.Equal(2, global2.Values.GetInt("fairs", 0));
        Assert.False(global2.Values.Has("errands"));
        Assert.Equal(1000, global2.SavedAt);
        Assert.Equal(1000, saves.SlotTime("one"));
    }

    [Fact]
    public void ABindingChangeIsWrittenToTheGlobalStoreWithASlotOpen()
    {
        string folder = FreshFolder("bindings");
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        saves.Open(folder);
        _ = saves.OpenSlot("one");

        // The section the bindings write.
        Assert.NotNull(saves.Global.Bindings);

        // As a rebinding marks it.
        saves.Global.MarkChanged();
        Assert.True(saves.Flush());
        Assert.True(FileExists(File(folder, "global.save.xml")));
        Assert.True(saves.SlotTime("one") == 0,
            "the slot did not change, so it was not saved");
    }

    [Fact]
    public void OpeningAnotherSlotWritesTheFirstAndStalesItsHandlesNamesFoldBadNamesAreRefused()
    {
        string folder = FreshFolder("switch");
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        m_now = 2000;
        saves.Open(folder);
        SaveStoreHandle a = saves.OpenSlot("Slot1");
        SetInt(saves, a, "place", 4);
        SaveStoreHandle b = saves.OpenSlot("slot2");
        Assert.True(saves.Resolve(a) == null, "let go");
        Assert.Equal(-1, GetInt(saves, a, "place"));
        Assert.True(saves.SlotTime("slot1") == 2000, "written as the next opened");
        Assert.Equal(b, saves.OpenedSlot);

        // Slot1 and slot1 are one slot.
        SaveStoreHandle again = saves.OpenSlot("SLOT1");
        Assert.Equal(4, GetInt(saves, again, "place"));
        Assert.Equal("slot1", saves.OpenedSlotName);
        Assert.True(FileExists(File(folder, "slot-slot1.save.xml")));

        Assert.False(saves.OpenSlot(string.Empty).IsSet);
        Assert.False(saves.OpenSlot("no spaces").IsSet);
        Assert.False(saves.OpenSlot("a/b").IsSet);

        // Thirty-three.
        Assert.False(saves.OpenSlot("abcdefghijklmnopqrstuvwxyz0123456").IsSet);
        Assert.True(saves.OpenedSlotName == "slot1",
            "a refused open leaves the open slot");
    }

    [Fact]
    public void SlotsAreListedByTheTimeSavedInsideEachACopyKeepsItsTimeANeverSavedSlotIsLast()
    {
        string folder = FreshFolder("order");
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        saves.Open(folder);

        // Each slot saved at its own time (a slot is written when flushed, or when the next opens).
        m_now = 100;
        SetInt(saves, saves.OpenSlot("b"), "x", 1);
        Assert.True(saves.Flush());
        m_now = 300;
        SetInt(saves, saves.OpenSlot("a"), "x", 1);
        Assert.True(saves.Flush());
        m_now = 200;
        SetInt(saves, saves.OpenSlot("c"), "x", 1);

        // c written at 200.
        saves.CloseSlot();
        _ = saves.OpenSlot("fresh");

        // Never saved.
        saves.CloseSlot();

        List<string> order = [];
        saves.Slots(order);
        Assert.Equal(4, order.Count);
        Assert.Equal("a,c,b,fresh", string.Join(',', order));

        // A backup made later than everything is not the slot saved last.
        m_now = 900;
        Assert.True(saves.CopySlot("b", "backup"));
        Assert.Equal(100, saves.SlotTime("backup"));
        order.Clear();
        saves.Slots(order);
        Assert.Equal("a", order[0]);
        Assert.True((order[2] == "b") && (order[3] == "backup"),
            "equal times by name: b before backup");
    }

    [Fact]
    public void CopyingOntoTheOpenSlotIsRefusedDeletingTheOpenSlotLetsItGoUnwritten()
    {
        string folder = FreshFolder("copy");
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        m_now = 500;
        saves.Open(folder);
        SetInt(saves, saves.OpenSlot("one"), "x", 1);
        saves.CloseSlot();
        SaveStoreHandle two = saves.OpenSlot("two");
        Assert.False(saves.CopySlot("one", "two"));
        Assert.Equal(-1, GetInt(saves, two, "x"));

        SetInt(saves, two, "y", 2);
        Assert.True(saves.DeleteSlot("two"));
        Assert.False(saves.OpenedSlot.IsSet);
        Assert.Null(saves.Resolve(two));
        Assert.False(saves.HasSlot("two"));

        // Nothing brings it back.
        _ = saves.Flush();
        Assert.False(FileExists(File(folder, "slot-two.save.xml")));
        Assert.False(saves.DeleteSlot("two"));
    }

    [Fact]
    public void ASlotReadIsASnapshotReadOnlyAndAReadOfAMissingSlotIsInvalid()
    {
        string folder = FreshFolder("read");
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        m_now = 700;
        saves.Open(folder);
        SaveStoreHandle open = saves.OpenSlot("one");
        SetInt(saves, open, "x", 1);
        Assert.True(saves.Flush());
        SaveStoreHandle read = saves.ReadSlot("one");
        Assert.True(read.IsSet);
        Assert.True(saves.IsReadOnly(read));
        Assert.False(saves.IsReadOnly(open));
        Assert.Equal(1, GetInt(saves, read, "x"));
        SetInt(saves, open, "x", 2);
        Assert.True(saves.Flush());
        Assert.True(GetInt(saves, read, "x") == 1, "it does not follow the later write");
        Assert.True(!saves.Flush(read), "nor is it written");

        SaveStoreHandle reread = saves.ReadSlot("one");
        Assert.Equal(2, GetInt(saves, reread, "x"));
        Assert.True(saves.Resolve(read) == null,
            "a read again replaces the earlier read");
        Assert.False(saves.ReadSlot("none").IsSet);
    }

    [Fact]
    public void AnUnreadableSlotIsSetAsideWhenOpenedAndLeftOutOfTheListAndLeftWhereItIsOtherwise()
    {
        string folder = FreshFolder("unreadable");
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        saves.Open(folder);
        string bad = File(folder, "slot-bad.save.xml");
        Assert.True(WriteFile(bad, Encoding.UTF8.GetBytes("not a save")).IsOk);
        SetInt(saves, saves.OpenSlot("good"), "x", 1);
        saves.CloseSlot();

        List<string> listed = [];
        saves.Slots(listed);
        Assert.Equal("good", Assert.Single(listed));
        Assert.False(saves.ReadSlot("bad").IsSet);
        Assert.True(FileExists(bad), "listing and reading leave it");

        SaveStoreHandle opened = saves.OpenSlot("bad");
        Assert.True(opened.IsSet, "an empty slot in its place");
        string aside = bad + ".unreadable";
        Assert.True(FileExists(aside));
        Assert.True(saves.HasSlot("bad"),
            "its empty file written at once, as a new slot's is");
        listed.Clear();
        saves.Slots(listed);
        Assert.Equal(2, listed.Count);
        _ = DeleteFile(aside);
    }

    [Fact]
    public void ASlotOpenedAtSavePointsIsWrittenOnlyByItsOwnFlush()
    {
        string folder = FreshFolder("savepoints");
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        m_now = 800;
        saves.Open(folder);
        SaveStoreHandle slot = saves.OpenSlot("one", SlotWrites.AtSavePoints);
        SetInt(saves, slot, "x", 1);
        Assert.True(saves.SlotTime("one") == 0, "made, never saved");
        Assert.True(saves.Flush(slot), "a save point");
        Assert.Equal(800, saves.SlotTime("one"));
        SetInt(saves, slot, "x", 2);
        Assert.True(saves.Flush(),
            "a general flush (the run stopping, the background) leaves it");

        // And so does closing it.
        saves.CloseSlot();

        SaveStoreHandle read = saves.ReadSlot("one");
        Assert.Equal(1, GetInt(saves, read, "x"));
    }

    [Fact]
    public void TheFilesNamesAreSpelledInOnePlaceASlotsFolded()
    {
        Assert.Equal(Core.IO.Path.Join("Game.saves", "global.save.xml"),
            RunSaves.GlobalFile("Game.saves"));
        Assert.Equal(Core.IO.Path.Join("Game.saves", "slot-slot1.save.xml"),
            RunSaves.SlotFile("Game.saves", "Slot1"));
    }

    [Fact]
    public void ASlotsTimeReadOnceForAMenuStaysRightThroughThisRunsWrites()
    {
        string folder = FreshFolder("times");
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        saves.Open(folder);
        m_now = 100;
        SetInt(saves, saves.OpenSlot("a"), "x", 1);
        saves.CloseSlot();
        Assert.Equal(100, saves.SlotTime("a"));
        List<string> names = [];
        saves.Slots(names);
        Assert.Single(names);
        m_now = 200;

        // Written again through the open slot.
        SetInt(saves, saves.OpenSlot("a"), "x", 2);
        Assert.True(saves.Flush());
        Assert.Equal(200, saves.SlotTime("a"));
        saves.CloseSlot();
        Assert.Equal(200, saves.SlotTime("a"));
        Assert.True(saves.CopySlot("a", "b"));
        Assert.True(saves.SlotTime("b") == 200, "the copy keeps the source's");
        Assert.True(saves.DeleteSlot("a"));
        Assert.Equal(0, saves.SlotTime("a"));
        names.Clear();
        saves.Slots(names);
        Assert.Single(names);
    }

    /// A game that writes straight to the global store's values, with nothing else changed in the
    /// run, still has them written: the values mark their file themselves.
    [Fact]
    public void ValuesWrittenStraightToTheGlobalStoreAreWritten()
    {
        string folder = FreshFolder("straight");
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        saves.Open(folder);
        Assert.True(saves.Global.Values.SetInt("best", 4210));
        Assert.True(saves.Global.HasChanges);
        Assert.True(saves.Flush());

        SaveFile reread = new SaveFile();
        _ = reread.Open(File(folder, "global.save.xml"));
        Assert.Equal(4210, reread.Values.GetInt("best", 0));

        // So is a removal, and a value set to what it already was is no change to write.
        saves.Open(folder);
        Assert.False(saves.Global.Values.SetInt("best", 4210));
        Assert.False(saves.Global.HasChanges);
        Assert.True(saves.Global.Values.Remove("best"));
        Assert.True(saves.Flush());
        SaveFile after = new SaveFile();
        _ = after.Open(File(folder, "global.save.xml"));
        Assert.False(after.Values.Has("best"));
    }

    [Fact]
    public void WithNoFolderTheGlobalStoreLastsTheRunAndThereAreNoSlots()
    {
        RunSaves saves = new RunSaves();
        saves.Open(string.Empty);
        SetInt(saves, saves.GlobalHandle, "coins", 5);
        Assert.Equal(5, GetInt(saves, saves.GlobalHandle, "coins"));
        Assert.False(saves.OpenSlot("one").IsSet);
        List<string> none = [];
        saves.Slots(none);
        Assert.Empty(none);
        Assert.True(saves.Flush(), "nothing to write, and that is fine");

        // The facade's own flush guarded on there being a folder, which reads as this here
        // (decision 35).
        Assert.False(saves.HasSaves);
    }

    private static string FreshFolder(string name)
    {
        string folder = Core.IO.Path.Join("scratch_saves", name);
        _ = RemoveDirectoryRecursive(folder);
        _ = CreateDirectory("scratch_saves");
        _ = CreateDirectory(folder);
        return folder;
    }

    private static string File(string folder, string name) => Core.IO.Path.Join(folder, name);

    /// Sets a value in a store through its handle and marks it changed, as a store does.
    private static void SetInt(RunSaves saves, SaveStoreHandle handle, string key, int value)
    {
        SaveFile? file = saves.Resolve(handle);
        Assert.NotNull(file);
        _ = file.Values.SetInt(key, value);
    }

    private static int GetInt(RunSaves saves, SaveStoreHandle handle, string key)
    {
        SaveFile? file = saves.Resolve(handle);
        return (file != null) ? file.Values.GetInt(key, -1) : -1;
    }
}
