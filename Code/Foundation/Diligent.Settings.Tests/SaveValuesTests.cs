using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;

namespace Diligent.Settings.Tests;

/// A game's keyed saved values: typed by key, kept in key order, and a section like any other.
public class SaveValuesTests
{
    [Fact]
    public void SaveValuesAnswerWhatWasSetAFallbackOtherwiseAndReportChanges()
    {
        SaveValues values = new SaveValues();
        Assert.True(values.SetInt("best.level2", 4210));

        // The same value is no change.
        Assert.False(values.SetInt("best.level2", 4210));
        Assert.True(values.SetInt("best.level2", 4000));
        Assert.True(values.SetFloat("time.level2", 41.5f));
        Assert.True(values.SetBool("unlocked.level3", true));
        Assert.True(values.SetText("name", "Hopper"));

        // A new key is a change even at the default.
        Assert.True(values.SetBool("zero", false));

        Assert.Equal(4000, values.GetInt("best.level2", 0));
        Assert.Equal(41.5f, values.GetFloat("time.level2", 0.0f));
        Assert.True(values.GetBool("unlocked.level3", false));
        Assert.Equal("Hopper", values.GetText("name", string.Empty));

        // Absent, or read as another kind: the fallback. An int still reads as a float.
        Assert.Equal(-1, values.GetInt("missing", -1));
        Assert.Equal(-1, values.GetInt("time.level2", -1));
        Assert.Equal("none", values.GetText("best.level2", "none"));
        Assert.Equal(4000.0f, values.GetFloat("best.level2", 0.0f));

        // A key written as another kind takes the new kind.
        Assert.True(values.SetText("best.level2", "gold"));
        Assert.Equal("gold", values.GetText("best.level2", string.Empty));
        Assert.Equal(-1, values.GetInt("best.level2", -1));

        // Kept in key order, whatever order they were set in.
        Assert.Equal(5, values.Count);
        for (int i = 1; i < values.Count; i++)
        {
            Assert.True(string.CompareOrdinal(values[i - 1].Key, values[i].Key) < 0);
        }

        Assert.True(values.Remove("name"));
        Assert.False(values.Remove("name"));
        Assert.False(values.Has("name"));
        Assert.True(values.Clear());
        Assert.False(values.Clear());
        Assert.Equal(0, values.Count);
    }

    /// Every setter, a removal and a clear tell the owner the key they change, and only when they
    /// change it: a clear names each key it removes.
    [Fact]
    public void AChangeIsReportedToTheOwnerByItsKeyAndNothingElseIs()
    {
        SaveValues values = new SaveValues();
        List<string> told = [];
        values.SetOnChanged(told.Add);
        _ = values.SetInt("a", 1);
        _ = values.SetInt("a", 1);
        _ = values.SetFloat("b", 2.0f);
        _ = values.SetBool("c", true);
        _ = values.SetText("d", "e");
        _ = values.SetFloats("f", [1.0f, 2.0f]);
        _ = values.SetFloats("f", [1.0f, 2.0f]);
        Assert.Equal(["a", "b", "c", "d", "f"], told);
        _ = values.Remove("a");
        _ = values.Remove("a");
        Assert.Equal(6, told.Count);
        Assert.Equal("a", told[5]);
        Assert.True(values.Clear());
        Assert.False(values.Clear());
        Assert.Equal(["a", "b", "c", "d", "f", "a", "b", "c", "d", "f"], told);
        values.SetOnChanged(null);
        _ = values.SetInt("g", 3);
        Assert.Equal(10, told.Count);
    }

    /// A key made what another store holds: its value copied, of any kind, or removed when the other
    /// has none; and nothing when it is already the same.
    [Fact]
    public void AKeyTakesAnotherStoresValueOrItsAbsence()
    {
        SaveValues from = new SaveValues();
        _ = from.SetInt("i", 4);
        _ = from.SetText("t", "x");
        _ = from.SetFloats("l", [1.0f, 2.5f]);

        SaveValues to = new SaveValues();
        _ = to.SetBool("i", true);
        _ = to.SetInt("gone", 7);
        List<string> told = [];
        to.SetOnChanged(told.Add);

        Assert.True(to.SetFrom(from, "i"));
        Assert.Equal(4, to.GetInt("i", 0));
        Assert.True(to.SetFrom(from, "t"));
        Assert.Equal("x", to.GetText("t", string.Empty));
        Assert.True(to.SetFrom(from, "l"));
        List<float> list = [];
        Assert.True(to.GetFloats("l", list));
        Assert.Equal([1.0f, 2.5f], list);
        Assert.True(to.SetFrom(from, "gone"));
        Assert.False(to.Has("gone"));
        Assert.False(to.SetFrom(from, "i"), "already the same");
        Assert.False(to.SetFrom(to, "i"), "a store is already itself");
        Assert.Equal(["i", "t", "l", "gone"], told);
    }

    [Fact]
    public void SaveValuesRoundTripAsASectionThroughTheBinaryBackend() =>
        RoundTrip((stream, mode) => new BinarySerializerContext(stream, mode));

    [Fact]
    public void SaveValuesRoundTripAsASectionThroughTheTextBackendKindsWrittenByName()
    {
        SerializerFactory factory = XmlSerializerFactory();
        RoundTrip(factory);

        Settings store = new Settings();
        _ = store.Section<SaveValues>().SetFloat("best.time", 1.5f);
        MemoryStream stream = new MemoryStream();
        Assert.True(store.Save(stream, factory).IsOk);
        string text = Encoding.UTF8.GetString(stream.Bytes);
        Assert.Contains(">float<", text, StringComparison.Ordinal);
        Assert.Contains("best.time", text, StringComparison.Ordinal);

        _ = store.Section<SaveValues>().SetFloats("ghost", [2.0f]);
        MemoryStream again = new MemoryStream();
        Assert.True(store.Save(again, factory).IsOk);
        Assert.Contains(">floats<", Encoding.UTF8.GetString(again.Bytes),
            StringComparison.Ordinal);
    }

    /// Snowline's ghost is a recorded run, a few thousand numbers: a list is a value of its own
    /// kind, set and read whole.
    [Fact]
    public void AListOfNumbersIsASaveValueOfItsOwnKind()
    {
        SaveValues values = new SaveValues();
        float[] run = [0.0f, 1.0f, 2.5f];
        Assert.True(values.SetFloats("ghost", run));

        // The same list is no change.
        Assert.False(values.SetFloats("ghost", run));

        float[] other = [0.0f, 1.0f, 2.75f];

        // One number differs, then a shorter list.
        Assert.True(values.SetFloats("ghost", other));
        Assert.True(values.SetFloats("ghost", other.AsSpan(0, 2)));

        List<float> read = [];
        Assert.True(values.GetFloats("ghost", read));
        Assert.Equal(2, read.Count);
        Assert.Equal(1.0f, read[1]);

        // Absent, or another kind: false and an empty list; and the list is not a number to
        // GetFloat.
        read.Add(9.0f);
        Assert.False(values.GetFloats("missing", read));
        Assert.Empty(read);
        _ = values.SetInt("best", 3);
        Assert.False(values.GetFloats("best", read));
        Assert.Empty(read);
        Assert.Equal(-1.0f, values.GetFloat("ghost", -1.0f));

        // An empty list is a value too.
        Assert.True(values.SetFloats("empty", default));
        Assert.True(values.Has("empty"));
        Assert.True(values.GetFloats("empty", read));
        Assert.Empty(read);
    }

    /// A newer build's kind failed the whole section, so its save reset an older build's: the
    /// entry is skipped and the rest reads (exact in XML, a save file's format).
    [Fact]
    public void ASaveValueOfAKindThisBuildDoesNotKnowIsSkippedTheRestRead()
    {
        SerializableRegistry registry = OwnRegistry();
        SerializerFactory factory = XmlSerializerFactory();
        Settings store = new Settings();
        _ = store.Section<SaveValues>().SetInt("a.before", 1);
        _ = store.Section<SaveValues>().SetText("m.marker", "zzzz");
        _ = store.Section<SaveValues>().SetInt("z.after", 3);
        MemoryStream written = new MemoryStream();
        Assert.True(store.Save(written, factory).IsOk);
        string text = Encoding.UTF8.GetString(written.Bytes);

        // A newer build's kind in place of the text one, with a value this build cannot read as
        // text.
        Assert.Contains(">text<", text, StringComparison.Ordinal);
        text = text.Replace(">text<", ">sound<", StringComparison.Ordinal);

        MemoryStream edited = new MemoryStream();
        _ = edited.Write(Encoding.UTF8.GetBytes(text));
        Assert.Equal(0, edited.Seek(0, System.IO.SeekOrigin.Begin));
        Settings read = new Settings();
        Assert.True(read.Load(edited, factory, registry).IsOk);
        SaveValues? values = read.Find<SaveValues>();
        Assert.NotNull(values);
        Assert.Equal(2, values.Count);
        Assert.Equal(1, values.GetInt("a.before", 0));
        Assert.Equal(3, values.GetInt("z.after", 0));
        Assert.False(values.Has("m.marker"));
    }

    /// A registry of this project's own rather than the global one.
    ///
    /// Registration is a STARTUP act: the engine registers its types and then loads, and
    /// SerializableRegistry is a plain dictionary that assumes no write races a read. xunit runs
    /// test classes in parallel, so two cases calling `SaveValues.Register()` on the global
    /// registry write it while a third reads it, and the read intermittently misses a type that
    /// is there. The Beef's runner was sequential and never saw this. UnknownSectionTests already
    /// takes its own registry for the same reason, so the cases here do too.
    private static SerializableRegistry OwnRegistry()
    {
        SerializableRegistry registry = new SerializableRegistry();
        SaveValues.Register(registry);
        return registry;
    }

    private static void RoundTrip(SerializerFactory factory)
    {
        SerializableRegistry registry = OwnRegistry();
        MemoryStream stream = new MemoryStream();
        {
            Settings store = new Settings();
            SaveValues values = store.Section<SaveValues>();
            _ = values.SetInt("coins", 37);
            _ = values.SetFloat("best.time", 62.25f);
            _ = values.SetBool("won", true);
            _ = values.SetText("last.level", "Level 3");
            _ = values.SetFloats("ghost", [1.5f, -2.25f, 0.0f, 1e6f]);
            Assert.True(store.Save(stream, factory).IsOk);
        }

        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        Settings loaded = new Settings();
        Assert.True(loaded.Load(stream, factory, registry).IsOk);
        SaveValues? read = loaded.Find<SaveValues>();
        Assert.NotNull(read);
        Assert.Equal(5, read.Count);
        Assert.Equal(37, read.GetInt("coins", 0));
        Assert.Equal(62.25f, read.GetFloat("best.time", 0.0f));
        Assert.True(read.GetBool("won", false));
        Assert.Equal("Level 3", read.GetText("last.level", string.Empty));

        List<float> ghost = [];
        Assert.True(read.GetFloats("ghost", ghost));
        Assert.Equal(4, ghost.Count);
        Assert.Equal(1.5f, ghost[0]);
        Assert.Equal(-2.25f, ghost[1]);
        Assert.Equal(0.0f, ghost[2]);
        Assert.Equal(1e6f, ghost[3]);
    }
}
