using Xunit;

namespace Diligent.GUI.Hosting.Tests;

/// The atlas's shelf packer: pictures in rows across a page, each row as tall as the first it
/// took; a picture on the shortest row it fits wasting no more than a third, else a new row under
/// the last; none when the page is full; emptied by a reset.
public class AtlasPackerTests
{
    [Fact]
    public void PicturesGoAcrossARowATallerOneOnANewRowUnderIt()
    {
        ShelfPacker packer = new ShelfPacker(64, 64);
        PackedPlace? a = packer.Place(18, 18);
        PackedPlace? b = packer.Place(18, 18);
        Assert.True(a.HasValue);
        Assert.True(b.HasValue);
        Assert.Equal(0u, a!.Value.X);
        Assert.Equal(0u, a.Value.Y);

        // Beside it.
        Assert.Equal(18u, b!.Value.X);
        Assert.Equal(0u, b.Value.Y);

        // Too tall for the first row.
        PackedPlace? tall = packer.Place(10, 34);
        Assert.True(tall.HasValue);
        Assert.Equal(18u, tall!.Value.Y);
        Assert.Equal(0u, tall.Value.X);

        // A small one goes on the row it wastes least of: the 18 high, not the 34.
        PackedPlace? small = packer.Place(10, 16);
        Assert.True(small.HasValue);
        Assert.Equal(0u, small!.Value.Y);
        Assert.Equal(36u, small.Value.X);

        // A short one would waste more than a third of either: a row of its own.
        PackedPlace? flat = packer.Place(10, 6);
        Assert.True(flat.HasValue);
        Assert.Equal(52u, flat!.Value.Y);
        Assert.Equal(
            (ulong)((18 * 18 * 2) + (10 * 34) + (10 * 16) + (10 * 6)), packer.AreaUsed);
    }

    [Fact]
    public void AFullPagePlacesNothingMoreAndAResetEmptiesIt()
    {
        ShelfPacker packer = new ShelfPacker(32, 32);
        for (int i = 0; i < 4; i++)
        {
            Assert.True(packer.Place(16, 16).HasValue);
        }

        Assert.False(packer.Place(16, 16).HasValue);

        // Wider than the page.
        Assert.False(packer.Place(40, 4).HasValue);
        packer.Reset();
        Assert.Equal(0ul, packer.AreaUsed);
        PackedPlace? again = packer.Place(16, 16);
        Assert.True(again.HasValue);
        Assert.Equal(0u, again!.Value.X);
        Assert.Equal(0u, again.Value.Y);
    }
}
