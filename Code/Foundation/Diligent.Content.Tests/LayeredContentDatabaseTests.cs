using System;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Content.Tests;

/// A primary database over a fallback: the primary answers first, and the fallback only for the
/// stored types its predicate lets through.
[Collection("Content")]
public class LayeredContentDatabaseTests
{
    private const string AssetType = "Diligent.Content.Tests.TestAsset";
    private const string WordsType = "Diligent.Content.Tests.WordsRecord";

    [Fact]
    public void ThePrimaryWinsByIdAndByPath()
    {
        TestSerializables.RegisterAll();
        using ContentFixture primaryFixture =
            new ContentFixture("scratch_layered_wins_primary", false);
        using ContentFixture fallbackFixture =
            new ContentFixture("scratch_layered_wins_fallback", false);

        ContentDatabase primary = primaryFixture.Open();
        ContentDatabase fallback = fallbackFixture.Open();

        Guid id = Guid.NewGuid();
        Instance mine = Store(primary, id, "crate", 1);
        _ = Store(fallback, id, "crate", 2);

        LayeredContentDatabase view = new LayeredContentDatabase(primary, fallback);
        view.SetFallthrough(typeName => typeName == AssetType);

        // The primary's record, though the fallback's type falls through.
        Assert.Same(mine, view.GetInstance(id));
        Assert.Same(mine, view.GetInstanceByPath("crate"));
        Assert.Equal(1, WidthOf(view.ReadObject(id)));

        // And its data streams are the primary's.
        Assert.Equal(1, StreamByte(view.GetInstance(id)!));
        Assert.Same(primary.RootGroup, view.RootGroup);
    }

    [Fact]
    public void ADeclaredTypeFallsThroughByIdAndByPath()
    {
        TestSerializables.RegisterAll();
        using ContentFixture primaryFixture =
            new ContentFixture("scratch_layered_falls_primary", false);
        using ContentFixture fallbackFixture =
            new ContentFixture("scratch_layered_falls_fallback", false);

        ContentDatabase primary = primaryFixture.Open();
        ContentDatabase fallback = fallbackFixture.Open();

        Group group = fallback.RootGroup.CreateGroup("props");
        Guid id = Guid.NewGuid();
        Instance below = group.CreateInstanceWithId(id, "barrel", AssetType)!;

        TestAsset asset = new TestAsset { Width = 7 };
        Assert.True(below.WriteObject(asset).IsOk);
        Assert.True(below.WriteData("s", [7]).IsOk);

        LayeredContentDatabase view = new LayeredContentDatabase(primary, fallback);
        Assert.Null(view.GetInstance(id)); // no predicate: nothing falls through

        view.SetFallthrough(typeName => typeName == AssetType);
        Assert.Same(below, view.GetInstance(id));
        Assert.Same(below, view.GetInstanceByPath("props/barrel"));

        // ReadObject reads the fallback's record, and ReadData its stream.
        Assert.Equal(7, WidthOf(view.ReadObject(id)));
        Assert.Equal(7, StreamByte(view.GetInstance(id)!));

        Assert.Null(view.GetInstance(Guid.NewGuid())); // an id neither holds
        Assert.Null(view.GetInstanceByPath("props/missing"));
        Assert.Null(view.ReadObject(Guid.NewGuid()));
    }

    [Fact]
    public void AnUndeclaredTypeDoesNotFallThrough()
    {
        TestSerializables.RegisterAll();
        using ContentFixture primaryFixture =
            new ContentFixture("scratch_layered_held_primary", false);
        using ContentFixture fallbackFixture =
            new ContentFixture("scratch_layered_held_fallback", false);

        ContentDatabase primary = primaryFixture.Open();
        ContentDatabase fallback = fallbackFixture.Open();

        Instance below = fallback.RootGroup.CreateInstance("notes", WordsType)!;
        WordsRecord words = new WordsRecord();
        words.Words.Add("kept below");
        Assert.True(below.WriteObject(words).IsOk);
        Assert.True(below.WriteData("s", [3]).IsOk);

        // The primary's own records of that type still answer: only the fallback is filtered.
        Instance above = primary.RootGroup.CreateInstance("list", WordsType)!;
        Assert.True(above.WriteObject(words).IsOk);

        LayeredContentDatabase view = new LayeredContentDatabase(primary, fallback);
        view.SetFallthrough(typeName => typeName == AssetType);

        Assert.Null(view.GetInstance(below.Id));
        Assert.Null(view.GetInstanceByPath("notes"));
        Assert.Null(view.ReadObject(below.Id)); // ReadObject finds nothing to read
        Assert.Same(above, view.GetInstance(above.Id));
        Assert.Same(above, view.GetInstanceByPath("list"));
    }

    private static Instance Store(ContentDatabase database, Guid id, string name, int width)
    {
        Instance instance = database.RootGroup.CreateInstanceWithId(id, name, AssetType)!;

        TestAsset asset = new TestAsset { Width = width };
        Assert.True(instance.WriteObject(asset).IsOk);
        Assert.True(instance.WriteData("s", [(byte)width]).IsOk);

        return instance;
    }

    private static int WidthOf(ISerializable? instance)
    {
        Assert.NotNull(instance);
        TestAsset? asset = instance as TestAsset;
        Assert.NotNull(asset);
        return asset.Width;
    }

    private static byte StreamByte(Instance instance)
    {
        IStream? stream = instance.ReadData("s");
        Assert.NotNull(stream);

        try
        {
            Span<byte> read = stackalloc byte[1];
            Assert.Equal(1, stream.Read(read));
            return read[0];
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
