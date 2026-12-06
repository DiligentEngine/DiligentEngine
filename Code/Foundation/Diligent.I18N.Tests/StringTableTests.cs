using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using SeekOrigin = System.IO.SeekOrigin;
using Xunit;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.I18N.Tests;

/// The string table: texts per locale, plural entries, keys and locales edited, rules and
/// directions, and the payload's round trip.
public class StringTableTests
{
    /// A missing cell is not an empty string.
    [Fact]
    public void PlainTextsPerLocale()
    {
        StringTable t = new StringTable();
        Sample(t);
        Assert.Equal("Play", t.Text("menu.play", "en"));
        Assert.True(t.Set("menu.quit", "en", ""));
        Assert.True(t.HasText("menu.quit", "en"), "an empty translation");
        Assert.False(t.HasText("menu.quit", "he"), "a missing one");
        Assert.Null(t.Text("menu.quit", "he"));
        Assert.True(t.Set("menu.play", "en-GB", "Play"), "a new locale, added");
        Assert.True(t.HasLocale("en_gb"));
        Assert.False(t.Set("menu.play", "not a locale", "x"));
    }

    /// A plural key holds its forms, and it is plural in every locale.
    [Fact]
    public void APluralKeyHoldsItsForms()
    {
        StringTable t = new StringTable();
        Sample(t);
        Assert.True(t.IsPlural("files.count"));
        Assert.Equal("{0} file", t.PluralForm("files.count", "en", PluralCategory.One));
        Assert.Equal("{0} files", t.Text("files.count", "en")); // its other form
        Assert.False(t.Set("files.count", "en", "plain"), "plural stays plural");
        Assert.False(t.SetPlural("menu.play", "en", PluralCategory.One, "x"),
            "plain stays plain");

        // What a locale's rule needs that an entry lacks.
        List<PluralCategory> heMissing = [];
        t.MissingForms("files.count", "he", t.GetPluralRule("he"), heMissing);
        Assert.Single(heMissing);
        Assert.Equal(PluralCategory.One, heMissing[0]);

        List<PluralCategory> enMissing = [];
        t.MissingForms("files.count", "en", t.GetPluralRule("en"), enMissing);
        Assert.Empty(enMissing);
    }

    /// Keys renamed, every form with them, and removed; locales removed.
    [Fact]
    public void KeysRenamedAndRemovedAndLocalesRemoved()
    {
        StringTable t = new StringTable();
        Sample(t);
        Assert.True(t.RenameKey("files.count", "files.total"));
        Assert.False(t.HasKey("files.count"));
        Assert.Equal("{0} file", t.PluralForm("files.total", "en", PluralCategory.One));
        Assert.False(t.RenameKey("menu.play", "files.total"), "taken");
        Assert.True(t.Remove("menu.play"));
        Assert.False(t.HasKey("menu.play"));
        Assert.True(t.RemoveLocale("he"));
        Assert.Equal(1, t.LocaleCount);
        Assert.Equal("{0} files", t.Text("files.total", "en"));
    }

    /// A locale's rule and direction: set, left unset, and refused when the rule does not parse.
    [Fact]
    public void ALocalesRuleAndDirection()
    {
        StringTable t = new StringTable();
        Sample(t);
        Assert.Equal(TextDirection.RightToLeft, t.GetDirection("he"));
        t.SetDirection("he", TextDirection.Unset);
        Assert.Equal(TextDirection.Unset, t.GetDirection("he"));

        PluralRuleError error = new PluralRuleError();
        Assert.False(t.SetPluralRule("en", "one: n ==", error));
        Assert.NotNull(t.GetPluralRule("en"));
        Assert.Equal("one: n = 1", t.GetPluralRule("en")!.Source); // the old rule stays
        t.ClearPluralRule("en");
        Assert.Null(t.GetPluralRule("en"));
        Assert.False(t.SetPluralRule("fr", "one: n = 1"), "not the table's locale");
    }

    /// Texts, plural entries, rules and directions survive the payload's round trip.
    [Fact]
    public void TheTableSurvivesThePayloadsRoundTrip()
    {
        StringTable written = new StringTable();
        Sample(written);
        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Write);
            written.Serialize(ar);
            Assert.True(ar.IsPayloadOk);
        }

        Assert.Equal(0L, stream.Seek(0, SeekOrigin.Begin));
        StringTable read = new StringTable();
        {
            BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Read);
            read.Serialize(ar);
            Assert.True(ar.IsPayloadOk);
        }

        Assert.Equal(2, read.LocaleCount);
        Assert.Equal("שחק", read.Text("menu.play", "he"));
        Assert.True(read.IsPlural("files.count"));
        Assert.Equal("{0} file", read.PluralForm("files.count", "en", PluralCategory.One));
        Assert.NotNull(read.GetPluralRule("en"));
        Assert.Equal(PluralCategory.One, read.GetPluralRule("en")!.CategoryOf(1));
        Assert.Equal(TextDirection.RightToLeft, read.GetDirection("he"));
        Assert.True(read.HasKey("menu.play"), "the index rebuilt");
    }

    /// An entry short of its locales' cells fails the read and leaves the table safe to ask: the
    /// read used to keep the short entry, and a caller that did not check asked a locale past its
    /// cells (found by the GUI lab's string table fuzzer).
    [Fact]
    public void AnEntryShortOfItsLocalesCellsFailsTheReadAndStaysSafe()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Write);
            WriteShortEntry(ar);
            Assert.True(ar.IsPayloadOk);
        }

        Assert.Equal(0L, stream.Seek(0, SeekOrigin.Begin));
        StringTable read = new StringTable();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        read.Serialize(reader);
        Assert.False(reader.IsPayloadOk);
        Assert.Equal("Play", read.Text("menu.play", "en"));
        Assert.Null(read.Text("menu.play", "fr")); // missing, not past the end
    }

    internal static void Sample(StringTable t)
    {
        Assert.True(t.AddLocale("en"));
        Assert.True(t.AddLocale("he"));
        Assert.True(t.SetPluralRule("en", "one: n = 1"));
        Assert.True(t.SetPluralRule("he", "one: n = 1"));
        t.SetDirection("en", TextDirection.LeftToRight);
        t.SetDirection("he", TextDirection.RightToLeft);
        Assert.True(t.Set("menu.play", "en", "Play"));
        Assert.True(t.Set("menu.play", "he", "שחק"));
        Assert.True(t.SetPlural("files.count", "en", PluralCategory.One, "{0} file"));
        Assert.True(t.SetPlural("files.count", "en", PluralCategory.Other, "{0} files"));
        Assert.True(t.SetPlural("files.count", "he", PluralCategory.Other, "{0} קבצים"));
    }

    /// A payload shaped as a table's, but whose one entry has a cell for one of its two locales:
    /// what a damaged file, or a fuzzer, hands the reader.
    private static void WriteShortEntry(ISerializer ar)
    {
        VersionedPayload.Begin(ar, StringTable.TypeId, StringTable.DataVersion);
        uint locales = 2;
        ar.Key("locales");
        ar.BeginArray(ref locales);
        foreach (string id in (ReadOnlySpan<string>)["en", "fr"])
        {
            string localeId = id;
            bool hasRule = false;
            string rule = string.Empty;
            string direction = "unset";
            ar.BeginObject();
            Serialize(ar, "id", ref localeId);
            SerializeValue(ar, "hasRule", ref hasRule);
            Serialize(ar, "rule", ref rule);
            Serialize(ar, "direction", ref direction);
            ar.EndObject();
        }

        ar.EndArray();

        uint entries = 1;
        ar.Key("entries");
        ar.BeginArray(ref entries);
        string key = "menu.play";
        bool plural = false;
        ar.BeginObject();
        Serialize(ar, "key", ref key);
        SerializeValue(ar, "plural", ref plural);

        uint cells = 1;
        ar.Key("cells");
        ar.BeginArray(ref cells);
        bool present = true;
        string text = "Play";
        byte forms = 0;
        ar.BeginObject();
        SerializeValue(ar, "present", ref present);
        Serialize(ar, "text", ref text);
        SerializeValue(ar, "forms", ref forms);
        for (int f = 0; f < PluralCategories.Count; f++)
        {
            string form = string.Empty;
            ar.Key(((PluralCategory)f).Name());
            ar.Text(ref form);
        }

        ar.EndObject();
        ar.EndArray();
        ar.EndObject();
        ar.EndArray();
        VersionedPayload.End(ar);
    }
}
