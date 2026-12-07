using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Xunit;

namespace Diligent.Heightfield.Resource.Tests;

/// The heightfield as a cooked, referenceable resource.
public class HeightfieldResourceTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) =>
        System.Math.Abs(a - b) <= epsilon;

    /// The whole path: capture a grid's metadata, cook it with its samples beside it, and
    /// bind it back through the manager.
    [Fact]
    public void ACookedGridRoundTripsThroughTheManager()
    {
        using HeightfieldFixture fixture =
            new HeightfieldFixture("scratch_heightfield_resource");

        Heightfield ramp = HeightfieldFixture.MakeRampX();
        Guid id = fixture.Author("ramp", ramp);

        using ResourceManager manager = new ResourceManager(fixture.Database);
        HeightfieldResources.AddFactories(manager, fixture.Heightfields);

        Proxy<Heightfield> bound = manager.Bind<Heightfield>(id);
        Assert.NotNull(bound.Get);

        Heightfield field = bound.Get;
        Assert.Equal(65, field.Size);
        Assert.True(Near(field.WorldSize.X, 64.0f));
        Assert.True(Near(field.MinY, 0.0f));
        Assert.True(Near(field.MaxY, 10.0f));

        // The samples, and therefore the sampled height, survived the cook.
        Assert.Equal(0, field.GetSample(0, 0));
        Assert.Equal(65535, field.GetSample(64, 0));
        Assert.True(Near(field.GetHeightAt(0.0f, 0.0f), 5.0f, 0.05f));
    }

    /// A product is built FRESH per bind, so its identity is its own: two binds of one asset
    /// must not hand a GPU cache the same key for two grids.
    [Fact]
    public void EachBoundGridHasItsOwnIdentity()
    {
        using HeightfieldFixture fixture =
            new HeightfieldFixture("scratch_heightfield_identity");

        Heightfield ramp = HeightfieldFixture.MakeRampX();

        Guid first = fixture.Author("first", ramp);
        Guid second = fixture.Author("second", ramp);

        using ResourceManager manager = new ResourceManager(fixture.Database);
        HeightfieldResources.AddFactories(manager, fixture.Heightfields);

        Proxy<Heightfield> a = manager.Bind<Heightfield>(first);
        Proxy<Heightfield> b = manager.Bind<Heightfield>(second);
        Assert.NotNull(a.Get);
        Assert.NotNull(b.Get);
        Assert.NotEqual(a.Get.Uid, b.Get.Uid);
    }

    /// Capturing and building without a database at all, which is the direct half of the
    /// same contract.
    [Fact]
    public void CaptureAndBuildReproduceTheGrid()
    {
        Heightfield ramp = HeightfieldFixture.MakeRampX();

        HeightfieldSource source = new HeightfieldSource();
        HeightfieldSource.FromHeightfield(ramp, source);
        Assert.Equal(65, source.Size);
        Assert.True(Near(source.WorldSize.X, 64.0f));

        Span<byte> blob = HeightfieldSource.HeightBlob(ramp);
        Assert.Equal(65 * 65 * sizeof(ushort), blob.Length);
        Span<byte> holes = HeightfieldSource.HoleBlob(ramp);
        Assert.Equal(65 * 65, holes.Length);

        Heightfield built = source.Build(blob, holes);

        Assert.Equal(65, built.Size);
        Assert.True(Near(built.MaxY, 10.0f));

        for (int z = 0; z < 65; z++)
        {
            for (int x = 0; x < 65; x++)
            {
                Assert.Equal(ramp.GetSample(x, z), built.GetSample(x, z));
            }
        }
    }

    /// An ILLEGAL SIZE builds an empty grid rather than a malformed one.
    [Fact]
    public void AnIllegalSizeBuildsAnEmptyGrid()
    {
        HeightfieldSource source = new HeightfieldSource
        {
            Size = 64,
            WorldSize = new Float2(64.0f, 64.0f),
            MaxY = 10.0f,
        };

        byte[] bytes = new byte[64 * 64 * sizeof(ushort)];
        byte[] plane = new byte[64 * 64];

        Assert.True(source.Build(bytes, plane).IsEmpty);
    }

    /// So does a blob whose length does not match the size it claims: half a grid looks like
    /// terrain and is not.
    [Fact]
    public void AMismatchedBlobBuildsAnEmptyGrid()
    {
        HeightfieldSource source = new HeightfieldSource
        {
            Size = 65,
            WorldSize = new Float2(64.0f, 64.0f),
            MaxY = 10.0f,
        };

        byte[] plane = new byte[65 * 65];

        byte[] tooShort = new byte[10];
        Assert.True(source.Build(tooShort, plane).IsEmpty);
        Assert.True(source.Build([], plane).IsEmpty, "and so does no blob at all");

        // And a hole plane that does not match is the same refusal: one layout, both streams.
        byte[] heights = new byte[65 * 65 * sizeof(ushort)];
        byte[] shortPlane = new byte[4];
        Assert.True(source.Build(heights, shortPlane).IsEmpty);
    }

    /// A cook with NO sample stream fails the same way, which is what a truncated asset
    /// looks like from the factory's side.
    [Fact]
    public void ACookWithoutItsSamplesBindsAnEmptyGrid()
    {
        using HeightfieldFixture fixture =
            new HeightfieldFixture("scratch_heightfield_nosamples");

        HeightfieldSource source = new HeightfieldSource
        {
            Size = 65,
            WorldSize = new Float2(64.0f, 64.0f),
            MaxY = 10.0f,
        };

        Instance? instance = fixture.Database.RootGroup.CreateInstance("headerOnly",
            HeightfieldFixture.TypeName);
        Assert.NotNull(instance);
        _ = instance.WriteObject(source);

        using ResourceManager manager = new ResourceManager(fixture.Database);
        HeightfieldResources.AddFactories(manager, fixture.Heightfields);

        Proxy<Heightfield> bound = manager.Bind<Heightfield>(instance.Id);
        Assert.NotNull(bound.Get);
        Assert.True(bound.Get.IsEmpty);
    }

    /// The metadata itself round trips through the serializer, which is what the cook stores.
    [Fact]
    public void TheMetadataRoundTripsThroughTheDatabase()
    {
        using HeightfieldFixture fixture =
            new HeightfieldFixture("scratch_heightfield_metadata");

        Heightfield field = new Heightfield(129, new Float2(256.0f, 128.0f), -12.5f, 37.5f);
        Guid id = fixture.Author("meta", field);

        Instance? instance = fixture.Database.GetInstance(id);
        Assert.NotNull(instance);

        ISerializable? stored = instance.ReadObject();
        Assert.NotNull(stored);

        HeightfieldSource? source = stored as HeightfieldSource;
        Assert.NotNull(source);
        Assert.Equal(129, source.Size);
        Assert.True(Near(source.WorldSize.X, 256.0f) && Near(source.WorldSize.Y, 128.0f));
        Assert.True(Near(source.MinY, -12.5f));
        Assert.True(Near(source.MaxY, 37.5f));
    }

    /// The cooked record carries an EXPLICIT data version.
    ///
    /// Without one the payload has no envelope at all, and the one layout refusal the
    /// loader relies on cannot fire: a record written under a different shape would be read
    /// as though it were this one.
    [Fact]
    public void TheCookedRecordIsVersioned() =>
        Assert.Equal(2u, HeightfieldSource.DataVersion);
}
