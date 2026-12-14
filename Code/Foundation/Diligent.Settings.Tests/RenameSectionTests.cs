using System;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;

namespace Diligent.Settings.Tests;

/// A section type that moved namespace: its identity is its full name, so what was saved under
/// the old one has to be told where it lives now, or it loads as unknown.
public class RenameSectionTests
{
    [Fact]
    public void ASectionSavedUnderAFormerNameLoadsAsItsNewType()
    {
        SerializerFactory factory = XmlSerializerFactory();

        // Saved by a build where the type still lived in Before.
        MemoryStream stored = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<Before.Recents>().Count = 4;
            Assert.True(source.Save(stored, factory).IsOk);
        }

        string former = typeof(Before.Recents).FullName!;
        string current = typeof(After.Recents).FullName!;
        SerializableRegistry registry = new SerializableRegistry();
        registry.Register(After.Recents.StableTypeId, () => new After.Recents());
        SerializableRenames.Register(former, current);

        // Loaded by a build where it lives in After: not unknown, and the data came across.
        Settings loaded = new Settings();
        Assert.Equal(0, stored.Seek(0, System.IO.SeekOrigin.Begin));
        Assert.True(loaded.Load(stored, factory, registry).IsOk);
        Assert.Equal(0, loaded.UnknownSectionCount);
        Assert.Equal(4, loaded.Find<After.Recents>()!.Count);

        // And it saves under the new name only.
        MemoryStream resaved = new MemoryStream();
        Assert.True(loaded.Save(resaved, factory).IsOk);
        string text = Encoding.UTF8.GetString(resaved.Bytes);
        Assert.Contains(current, text, StringComparison.Ordinal);
        Assert.DoesNotContain(former, text, StringComparison.Ordinal);
    }

    [Fact]
    public void ASectionKeptUnderAFormerNameIsAdoptedWhenItsTypeAndRenameRegisterLate()
    {
        SerializerFactory factory = XmlSerializerFactory();

        MemoryStream stored = new MemoryStream();
        {
            Settings source = new Settings();
            source.Section<BeforeLate.Prefs>().Count = 7;
            Assert.True(source.Save(stored, factory).IsOk);
        }

        // Read before the library that now holds the type registers it: the section is kept.
        SerializableRegistry registry = new SerializableRegistry();
        Settings loaded = new Settings();
        Assert.Equal(0, stored.Seek(0, System.IO.SeekOrigin.Begin));
        Assert.True(loaded.Load(stored, factory, registry).IsOk);
        Assert.Equal(1, loaded.UnknownSectionCount);
        Assert.Null(loaded.Find<AfterLate.Prefs>());

        // The library registers its type and the rename: the kept section is read as it.
        registry.Register(AfterLate.Prefs.StableTypeId, () => new AfterLate.Prefs());
        SerializableRenames.Register(typeof(BeforeLate.Prefs).FullName!,
            typeof(AfterLate.Prefs).FullName!);
        AfterLate.Prefs? adopted = loaded.Find<AfterLate.Prefs>();
        Assert.NotNull(adopted);
        Assert.Equal(7, adopted.Count);
        Assert.Equal(0, loaded.UnknownSectionCount);
    }
}
