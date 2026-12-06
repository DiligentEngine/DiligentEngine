using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Heightfield.Tests;

/// The per sample cut plane and the one rule every consumer reads it by: a triangle with a cut
/// vertex is gone.
public class HeightfieldHoleTests
{
    [Fact]
    public void AFreshGridIsSolidAndTheCountTracksEveryCut()
    {
        Heightfield field = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        Assert.False(field.HasHoles);
        Assert.Equal(0u, field.HoleCount);

        // A byte per sample, laid out like the heights.
        Assert.Equal(65 * 65, field.Holes.Length);

        field.SetHole(10, 10, true);
        Assert.True(field.IsHole(10, 10));
        Assert.Equal(1u, field.HoleCount);
        Assert.True(field.HasHoles);

        // Setting it again is not a second cut: the count is what every consumer's early out
        // reads, so it cannot drift.
        field.SetHole(10, 10, true);
        Assert.Equal(1u, field.HoleCount);

        field.SetHole(10, 10, false);
        Assert.Equal(0u, field.HoleCount);
        Assert.False(field.HasHoles);
        field.SetHole(10, 10, false);
        Assert.Equal(0u, field.HoleCount);
    }

    [Fact]
    public void ACellIsGoneWhenAnyCornerIsCutAndABlockWhenAnySampleIs()
    {
        Heightfield field = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);

        // Nothing cut, so nothing to test.
        Assert.False(field.CellHasHole(4, 4));

        // One corner of the cell at four, four.
        field.SetHole(5, 5, true);
        Assert.True(field.CellHasHole(4, 4));
        Assert.True(field.CellHasHole(5, 5));
        Assert.True(field.CellHasHole(4, 5));
        Assert.True(field.CellHasHole(5, 4));

        // Two cells away is untouched.
        Assert.False(field.CellHasHole(3, 3));

        // A block asks its whole INTERIOR, not just its corners: a coarse quad covering a cut
        // sample goes, because a hole never shrinks with distance.
        Assert.True(field.BlockHasHole(0, 0, 8, 8));
        Assert.False(field.BlockHasHole(0, 0, 4, 4));
        Assert.True(field.BlockHasHole(5, 5, 5, 5));
    }

    [Fact]
    public void SettingTheWholePlaneTakesTheCookedBlobAndRefusesAnyOtherSize()
    {
        Heightfield field = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);

        byte[] plane = new byte[65 * 65];
        plane[0] = 1;
        plane[(65 * 65) - 1] = 200;
        Assert.True(field.SetHoles(plane));

        // Any non zero byte is a cut.
        Assert.Equal(2u, field.HoleCount);
        Assert.True(field.IsHole(0, 0));
        Assert.True(field.IsHole(64, 64));

        // Normalised to the canonical cut byte.
        Assert.Equal(255, field.Holes[0]);

        // A blob of any other size is refused, and the plane is left as it was.
        byte[] wrong = new byte[10];
        Assert.False(field.SetHoles(wrong));
        Assert.Equal(2u, field.HoleCount);
    }

    [Fact]
    public void ARayPassesThroughACutCellRatherThanHittingIt()
    {
        Heightfield field = MakeFlat();

        // Straight down over the middle of a solid field: a hit.
        Float3 origin = new Float3(0.0f, 50.0f, 0.0f);
        Float3 down = new Float3(0.0f, -1.0f, 0.0f);
        Assert.True(field.QueryRay(origin, down, out float solidT));

        // The surface sits five up.
        Assert.True(Abs(solidT - 45.0f) < 0.5f);

        // Cut the cell under it, and the ray goes on through to whatever sits below.
        field.CellOfLocal(0.0f, 0.0f, out int cx, out int cz);
        field.SetHole(cx, cz, true);
        field.SetHole(cx + 1, cz, true);
        field.SetHole(cx, cz + 1, true);
        field.SetHole(cx + 1, cz + 1, true);
        Assert.False(field.QueryRay(origin, down, out _));

        // A ray somewhere else on the same field still hits: the hole is local.
        Float3 elsewhere = new Float3(20.0f, 50.0f, 20.0f);
        Assert.True(field.QueryRay(elsewhere, down, out float farT));
        Assert.True(Abs(farT - 45.0f) < 0.5f);

        // The brushes' pick takes the cut as surface, so the same ray lands on the plane: the
        // plane where the terrain used to be.
        Assert.True(field.QueryRayIgnoringHoles(origin, down, out float planeT));
        Assert.True(Abs(planeT - 45.0f) < 0.5f);
    }

    /// An ANGLED ray whose crossing lies inside the cut, which is the case a straight down ray
    /// cannot tell apart: the surface rule passes through and never comes back above the field, so
    /// there is no hit at all, while the brushes' rule lands on the plane there.
    [Fact]
    public void AnAngledCrossingInsideACutIsAMissForTheSurfaceRuleAndAPlaneForTheBrushes()
    {
        Heightfield field = MakeFlat();

        // A block of cut cells about the middle, wide enough for the crossing to fall inside.
        field.CellOfLocal(0.0f, 0.0f, out int cx, out int cz);
        for (int z = cz - 2; z <= cz + 3; z++)
        {
            for (int x = cx - 2; x <= cx + 3; x++)
            {
                field.SetHole(x, z, true);
            }
        }

        // Entering well left and just above the surface, falling slowly: it crosses near the
        // middle, inside the cut.
        Float3 origin = new Float3(-6.0f, 5.25f, 0.0f);
        Float3 direction = new Float3(1.0f, -0.05f, 0.0f);

        // The crossing is inside the cut, and the ray never rises above the field again.
        Assert.False(field.QueryRay(origin, direction, out _));

        Assert.True(field.QueryRayIgnoringHoles(origin, direction, out float t));
        float hitX = origin.X + (t * (1.0f / Sqrt(1.0f + (0.05f * 0.05f))));

        // And it landed on the plane inside the cut.
        Assert.True(hitX > -3.0f);
        Assert.True(hitX < 3.0f);
    }

    [Fact]
    public void TheBrushesCutAndFillWithAHardEdgeAndBumpTheVersionOnce()
    {
        Heightfield field = MakeFlat();

        ulong before = field.Version;
        HeightfieldRegion region = HeightfieldHoles.Cut(field, 0.0f, 0.0f, 4.0f);

        // The touched rectangle comes back for the undo and rebuild.
        Assert.False(region.IsEmpty);
        Assert.True(field.HasHoles);

        // Once for the whole stroke.
        Assert.Equal(before + 1, field.Version);

        // A HARD edge: the centre is cut and a sample well outside the radius is not.
        field.CellOfLocal(0.0f, 0.0f, out int cx, out int cz);
        Assert.True(field.IsHole(cx, cz));
        Assert.False(field.IsHole(cx + 20, cz + 20));

        uint cutCount = field.HoleCount;
        Assert.True(cutCount > 1);

        // Cutting the same disc again changes nothing, so the version holds: nothing changed, so
        // nothing to re-cook.
        ulong held = field.Version;
        _ = HeightfieldHoles.Cut(field, 0.0f, 0.0f, 4.0f);
        Assert.Equal(held, field.Version);

        // And the fill restores every one of them.
        _ = HeightfieldHoles.Fill(field, 0.0f, 0.0f, 4.0f);
        Assert.Equal(0u, field.HoleCount);
        Assert.Equal(held + 1, field.Version);
    }

    private static Heightfield MakeFlat()
    {
        Heightfield field = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        ushort sample = field.WorldYToSample(5.0f);
        for (int z = 0; z < 65; z++)
        {
            for (int x = 0; x < 65; x++)
            {
                field.SetSample(x, z, sample);
            }
        }

        return field;
    }
}
