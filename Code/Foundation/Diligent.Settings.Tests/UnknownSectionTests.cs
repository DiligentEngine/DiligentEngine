using System.Globalization;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;

namespace Diligent.Settings.Tests;

/// Unknown section passthrough: a build that does not know a section must PRESERVE it rather than
/// drop it.
///
/// Without this, running an older build once silently deletes every setting it did not recognise,
/// and the user finds out later. Both backends are covered, because preserving a section means
/// capturing raw bytes and the two do that very differently.
public class UnknownSectionTests
{
    [Fact]
    public void PassthroughRoundTripsThroughTheBinaryBackend() =>
        RunPassthrough((stream, mode) => new BinarySerializerContext(stream, mode));

    [Fact]
    public void PassthroughRoundTripsThroughTheTextBackend() =>
        RunPassthrough(XmlSerializerFactory());

    [Fact]
    public void ALateTypesSectionIsReadWhenFirstAskedForThroughTheBinaryBackend() =>
        RunLateType((stream, mode) => new BinarySerializerContext(stream, mode));

    [Fact]
    public void ALateTypesSectionIsReadWhenFirstAskedForThroughTheTextBackend() =>
        RunLateType(XmlSerializerFactory());

    /// Section, not only Find, reads the kept section: it does not hand out defaults over the
    /// file's values.
    [Fact]
    public void SectionReadsAKeptSectionRatherThanMakingDefaults()
    {
        SerializerFactory factory = XmlSerializerFactory();
        MemoryStream stored = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<SectionX>().X = 9;
            Assert.True(source.Save(stored, factory).IsOk);
        }

        SerializableRegistry registry = RegistryFor(false);
        Settings store = new Settings();
        Assert.Equal(0, stored.Seek(0, System.IO.SeekOrigin.Begin));
        Assert.True(store.Load(stored, factory, registry).IsOk);
        registry.Register(SectionX.StableTypeId, () => new SectionX());
        Assert.Equal(9, store.Section<SectionX>().X);
        Assert.Equal(0, store.UnknownSectionCount);

        // And a save after it writes the section once.
        MemoryStream resaved = new MemoryStream();
        Assert.True(store.Save(resaved, factory).IsOk);
        Settings again = new Settings();
        Assert.Equal(0, resaved.Seek(0, System.IO.SeekOrigin.Begin));
        Assert.True(again.Load(resaved, factory, registry).IsOk);
        Assert.Equal(1, again.SectionCount);
        Assert.Equal(0, again.UnknownSectionCount);
        Assert.Equal(9, again.Find<SectionX>()!.X);
    }

    /// Loading and saving repeatedly must not accumulate copies of a preserved section. The
    /// unknown list is rebuilt from each load rather than appended to, so a store that round trips
    /// ten times still carries exactly one X.
    [Fact]
    public void RepeatedRoundTripsDoNotDuplicateAPreservedSection()
    {
        SerializerFactory factory = (stream, mode) => new BinarySerializerContext(stream, mode);

        MemoryStream stream = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<SectionA>().A = 1;
            source.Section<SectionX>().X = 7;
            Assert.True(source.Save(stream, factory).IsOk);
        }

        SerializableRegistry withoutX = RegistryFor(false);

        MemoryStream current = stream;
        for (int pass = 0; pass < 4; pass++)
        {
            Settings store = new Settings();
            Assert.Equal(0, current.Seek(0, System.IO.SeekOrigin.Begin));
            Assert.True(store.Load(current, factory, withoutX).IsOk,
                string.Create(CultureInfo.InvariantCulture, $"pass {pass}"));
            Assert.True(store.UnknownSectionCount == 1, string.Create(
                CultureInfo.InvariantCulture,
                $"pass {pass} carried {store.UnknownSectionCount}"));
            Assert.Equal(1, store.SectionCount);

            MemoryStream next = new MemoryStream();
            Assert.True(store.Save(next, factory).IsOk);
            current = next;
        }

        // And after all that, X is still one section holding its original value.
        SerializableRegistry withX = RegistryFor(true);
        Settings final = new Settings();
        Assert.Equal(0, current.Seek(0, System.IO.SeekOrigin.Begin));
        Assert.True(final.Load(current, factory, withX).IsOk);
        Assert.Equal(2, final.SectionCount);
        Assert.Equal(7, final.Find<SectionX>()!.X);
    }

    /// A store that loads a file it fully understands stops carrying the previous load's
    /// leftovers, rather than re-emitting a section that is no longer in the file.
    [Fact]
    public void ACleanLoadClearsPreviouslyPreservedSections()
    {
        SerializerFactory factory = (stream, mode) => new BinarySerializerContext(stream, mode);

        MemoryStream withUnknown = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<SectionA>().A = 1;
            source.Section<SectionX>().X = 2;
            Assert.True(source.Save(withUnknown, factory).IsOk);
        }

        MemoryStream knownOnly = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<SectionA>().A = 3;
            Assert.True(source.Save(knownOnly, factory).IsOk);
        }

        SerializableRegistry withoutX = RegistryFor(false);
        Settings store = new Settings();

        Assert.Equal(0, withUnknown.Seek(0, System.IO.SeekOrigin.Begin));
        Assert.True(store.Load(withUnknown, factory, withoutX).IsOk);
        Assert.Equal(1, store.UnknownSectionCount);

        Assert.Equal(0, knownOnly.Seek(0, System.IO.SeekOrigin.Begin));
        Assert.True(store.Load(knownOnly, factory, withoutX).IsOk);

        // The second file had no unknown section to carry.
        Assert.Equal(0, store.UnknownSectionCount);
        Assert.Equal(3, store.Find<SectionA>()!.A);
    }

    /// A registry holding only the sections a given build is supposed to know about.
    ///
    /// Its OWN registry rather than the global one cleared and refilled: the point of the
    /// injection is that a load can be run against an exact table without disturbing what the rest
    /// of the process registered, and clearing a global disturbs it by definition.
    private static SerializableRegistry RegistryFor(bool includeX)
    {
        SerializableRegistry registry = new SerializableRegistry();
        registry.Register(SectionA.StableTypeId, () => new SectionA());
        registry.Register(SectionB.StableTypeId, () => new SectionB());
        if (includeX)
        {
            registry.Register(SectionX.StableTypeId, () => new SectionX());
        }

        return registry;
    }

    /// Author A, X and B; load with a build that has never heard of X; re-save; then load with a
    /// build that has. X's data has to come out the far side intact.
    private static void RunPassthrough(SerializerFactory factory)
    {
        MemoryStream stored = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<SectionA>().A = 10;
            source.Section<SectionX>().X = 42;
            source.Section<SectionX>().Tag = "keepme";
            source.Section<SectionB>().B = 20;
            Assert.True(source.Save(stored, factory).IsOk);
        }

        MemoryStream resaved = new MemoryStream();
        {
            // This build has never heard of X.
            SerializableRegistry withoutX = RegistryFor(false);

            Settings middle = new Settings();
            Assert.Equal(0, stored.Seek(0, System.IO.SeekOrigin.Begin));
            Assert.True(middle.Load(stored, factory, withoutX).IsOk,
                "an unknown section must not abort the load");

            Assert.Equal(2, middle.SectionCount);
            Assert.Equal(1, middle.UnknownSectionCount);
            Assert.Equal(10, middle.Find<SectionA>()!.A);

            // The regression this exists for: everything AFTER the unknown section used to be
            // lost, because the reader had no way to skip past it.
            Assert.True(middle.Find<SectionB>()!.B == 20,
                "B survived, on the far side of the unknown X");

            Assert.True(middle.Save(resaved, factory).IsOk);
        }

        {
            // And now it has.
            SerializableRegistry withX = RegistryFor(true);

            Settings target = new Settings();
            Assert.Equal(0, resaved.Seek(0, System.IO.SeekOrigin.Begin));
            Assert.True(target.Load(resaved, factory, withX).IsOk);

            Assert.Equal(0, target.UnknownSectionCount);
            Assert.Equal(3, target.SectionCount);

            // The preserved data came back.
            Assert.Equal(42, target.Find<SectionX>()!.X);
            Assert.Equal("keepme", target.Find<SectionX>()!.Tag);
            Assert.Equal(10, target.Find<SectionA>()!.A);
            Assert.Equal(20, target.Find<SectionB>()!.B);
        }
    }

    /// A section whose type registers after the file was read (a plugin's preferences, its type
    /// arriving as the project opens): kept by the load, then read the first time it is asked for,
    /// and the same section from then on.
    private static void RunLateType(SerializerFactory factory)
    {
        MemoryStream stored = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<SectionA>().A = 7;
            source.Section<SectionX>().X = 5;
            source.Section<SectionX>().Tag = "late";
            Assert.True(source.Save(stored, factory).IsOk);
        }

        // X is not registered yet.
        SerializableRegistry registry = RegistryFor(false);
        Settings store = new Settings();
        Assert.Equal(0, stored.Seek(0, System.IO.SeekOrigin.Begin));
        Assert.True(store.Load(stored, factory, registry).IsOk);
        Assert.Equal(1, store.UnknownSectionCount);

        // Not registered: still kept.
        Assert.Null(store.Find<SectionX>());
        Assert.Equal(1, store.UnknownSectionCount);

        // The plugin loads.
        registry.Register(SectionX.StableTypeId, () => new SectionX());
        SectionX? found = store.Find<SectionX>();
        Assert.NotNull(found);
        Assert.Equal(5, found.X);
        Assert.Equal("late", found.Tag);

        // Read, so no longer kept.
        Assert.Equal(0, store.UnknownSectionCount);
        Assert.Equal(2, store.SectionCount);

        // The same section from then on.
        Assert.Same(found, store.Section<SectionX>());
        Assert.Equal(7, store.Find<SectionA>()!.A);
    }
}
