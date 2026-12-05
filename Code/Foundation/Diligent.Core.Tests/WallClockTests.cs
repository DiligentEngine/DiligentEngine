using System;
using Xunit;
using Path = Diligent.Core.IO.Path;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.WallClock;

namespace Diligent.Core.Tests;

/// The wall clock is in Unix seconds and agrees with a file's modified time; CivilTimeOf reads a
/// time as a calendar date and a clock; the local offset is one a zone can have.
public class WallClockTests
{
    private const string Scratch = "scratch_wall_clock";

    [Fact]
    public void TheWallClockIsInUnixSecondsAndAgreesWithAFilesModifiedTime()
    {
        long now = UnixTime;
        Assert.True(now > 1767225600, "after 2026-01-01, when this was written");
        Assert.True(now < 4102444800, "before 2100: seconds, not milliseconds");

        // A file written now has a modified time within a few seconds of the clock.
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        try
        {
            string path = Path.Join(Scratch, "now.bin");
            Assert.True(WriteFile(path, [7]).IsOk);
            Assert.True(TryStat(path, out long _, out long modifiedTicks));

            long modified = UnixTimeOfTicks(modifiedTicks);
            Assert.True(modified >= now - 5);
            Assert.True(modified <= UnixTime + 5);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Scratch);
        }

        // Ticks before the epoch round down, as seconds do.
        Assert.Equal(0, UnixTimeOfTicks(UnixEpochTicks));
        Assert.Equal(-1, UnixTimeOfTicks(UnixEpochTicks - 1));
    }

    [Fact]
    public void CivilTimeOfReadsAUnixTimeAsACalendarDateAndAClock()
    {
        CivilTime epoch = CivilTimeOf(0);
        Assert.Equal(1970, epoch.Year);
        Assert.Equal(1u, epoch.Month);
        Assert.Equal(1u, epoch.Day);

        CivilTime leap = CivilTimeOf(951782400 + 3723); // 2000-02-29 01:02:03 UTC
        Assert.Equal(2000, leap.Year);
        Assert.Equal(2u, leap.Month);
        Assert.Equal(29u, leap.Day);
        Assert.Equal(1u, leap.Hour);
        Assert.Equal(2u, leap.Minute);
        Assert.Equal(3u, leap.Second);

        CivilTime before = CivilTimeOf(-1); // 1969-12-31 23:59:59
        Assert.Equal(1969, before.Year);
        Assert.Equal(12u, before.Month);
        Assert.Equal(31u, before.Day);
        Assert.Equal(23u, before.Hour);

        Assert.Equal(1u, CivilTimeOf(1793491200).Day); // 2026-11-01
    }

    /// The local offset is a whole number of minutes, within the zones there are. The Beef read it
    /// from the platform because its corlib's zone reader was a stub off Windows; this framework
    /// reads the system's zone database everywhere, and this is what says the answer is sane.
    [Fact]
    public void TheLocalOffsetIsOneAZoneCanHave()
    {
        long offset = GetLocalTimeOffset(UnixTime);
        Assert.Equal(0, offset % 60);
        Assert.True(offset >= -12 * 3600, $"{offset} seconds");
        Assert.True(offset <= 14 * 3600, $"{offset} seconds");

        // A summer time zone answers differently in January and in July, and a zone without one
        // answers the same; either way both answers are sane, which is the invariant that holds
        // without knowing where this is running.
        long january = GetLocalTimeOffset(1767225600); // 2026-01-01
        long july = GetLocalTimeOffset(1783123200); // 2026-07-01
        Assert.Equal(0, january % 60);
        Assert.Equal(0, july % 60);
        long difference = january > july ? january - july : july - january;
        Assert.True(difference <= 2 * 3600, $"{difference} seconds apart");
    }
}
