using System;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;

namespace Diligent.Settings.Tests;

/// The typed settings store. Both backends are exercised, because the store's whole point is that
/// it is not tied to one, and the two disagree in exactly the place that matters: a text backend
/// describes its own structure, a binary one does not.
public unsafe class SettingsTests
{
    [Fact]
    public void AFreshSectionReadsItsDeclaredDefaults()
    {
        TestSections.RegisterAll();
        Settings settings = new Settings();

        Assert.Equal(0, settings.SectionCount);

        // Peeking does not create it.
        Assert.Null(settings.Find<GameSettings>());

        GameSettings section = settings.Section<GameSettings>();
        Assert.Equal("default", section.Profile);
        Assert.Equal("en", section.Locale);
        Assert.Equal(1, settings.SectionCount);
        Assert.NotNull(settings.Find<GameSettings>());

        // The same instance, not a copy.
        Assert.Same(section, settings.Find<GameSettings>());
    }

    /// Accessing twice returns the SAME object, since a caller holds the reference and writes
    /// through it.
    [Fact]
    public void AccessingASectionTwiceReturnsTheSameObject()
    {
        TestSections.RegisterAll();
        Settings settings = new Settings();

        GameSettings first = settings.Section<GameSettings>();
        first.Profile = "changed";
        GameSettings second = settings.Section<GameSettings>();

        Assert.Same(first, second);
        Assert.Equal("changed", second.Profile);

        // It was not created twice.
        Assert.Equal(1, settings.SectionCount);
    }

    [Fact]
    public void SectionsRoundTripThroughTheBinaryBackend() =>
        RoundTrip((stream, mode) => new BinarySerializerContext(stream, mode));

    [Fact]
    public void SectionsRoundTripThroughTheTextBackend() => RoundTrip(XmlSerializerFactory());

    /// Loading REPLACES a live section rather than merging into it, so a stale field from before
    /// the load cannot survive underneath the loaded values.
    [Fact]
    public void LoadingReplacesALiveSection()
    {
        TestSections.RegisterAll();
        SerializerFactory factory = (stream, mode) => new BinarySerializerContext(stream, mode);

        MemoryStream stored = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<GameSettings>().Profile = "stored";
            source.Section<GameSettings>().Locale = "fr";
            Assert.True(source.Save(stored, factory).IsOk);
        }

        Settings target = new Settings();
        target.Section<GameSettings>().Profile = "live";
        target.Section<GameSettings>().Locale = "de";

        Assert.Equal(0, stored.Seek(0, System.IO.SeekOrigin.Begin));
        Assert.True(target.Load(stored, factory).IsOk);

        // Replaced, not added alongside.
        Assert.Equal(1, target.SectionCount);
        Assert.Equal("stored", target.Find<GameSettings>()!.Profile);

        // No field survived from before the load.
        Assert.Equal("fr", target.Find<GameSettings>()!.Locale);
    }

    [Fact]
    public void MarkChangedNamesTheSectionThatChanged()
    {
        TestSections.RegisterAll();
        Settings settings = new Settings();
        string seen = string.Empty;
        int fired = 0;

        settings.OnChanged += name =>
        {
            seen = name;
            fired++;
        };

        settings.Section<GameSettings>().Profile = "x";

        // The store cannot see a write through the reference it handed out.
        Assert.Equal(0, fired);

        settings.MarkChanged<GameSettings>();
        Assert.Equal(1, fired);
        Assert.Equal("Diligent.Settings.Tests.GameSettings", seen);
    }

    /// A positional stream carries a format version, and one that does not match is refused rather
    /// than misparsed into plausible nonsense.
    [Fact]
    public void ABinaryStreamOfTheWrongVersionIsRefused()
    {
        TestSections.RegisterAll();
        SerializerFactory factory = (stream, mode) => new BinarySerializerContext(stream, mode);

        MemoryStream stream = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<SectionA>().A = 5;
            Assert.True(source.Save(stream, factory).IsOk);
        }

        // The version is the first thing written, so corrupting it is a one word edit.
        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        uint wrong = Settings.FormatVersion + 1;
        _ = stream.Write(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref wrong, 1)));

        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        Settings target = new Settings();

        // A stream from another format version.
        Assert.False(target.Load(stream, factory).IsOk);
    }

    /// A text backend describes its own structure, so it carries no version stamp and a file
    /// written before the stamp existed still loads.
    [Fact]
    public void TheTextBackendCarriesNoVersionStamp()
    {
        TestSections.RegisterAll();
        SerializerFactory factory = XmlSerializerFactory();

        MemoryStream stream = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<SectionA>().A = 9;
            Assert.True(source.Save(stream, factory).IsOk);
        }

        string text = Encoding.UTF8.GetString(stream.Bytes);
        Assert.DoesNotContain("formatVersion", text, StringComparison.Ordinal);
    }

    private static void RoundTrip(SerializerFactory factory)
    {
        TestSections.RegisterAll();
        MemoryStream stream = new MemoryStream();

        {
            Settings source = new Settings();
            source.Section<GameSettings>().Profile = "robert";
            source.Section<GameSettings>().Locale = "en-GB";
            source.Section<SectionA>().A = 17;
            Assert.True(source.Save(stream, factory).IsOk);
        }

        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        Settings target = new Settings();
        Assert.True(target.Load(stream, factory).IsOk);

        Assert.Equal(2, target.SectionCount);
        Assert.Equal(0, target.UnknownSectionCount);
        Assert.Equal("robert", target.Find<GameSettings>()!.Profile);
        Assert.Equal("en-GB", target.Find<GameSettings>()!.Locale);
        Assert.Equal(17, target.Find<SectionA>()!.A);
    }
}
