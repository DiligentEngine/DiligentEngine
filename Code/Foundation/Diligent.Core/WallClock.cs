using System;

namespace Diligent.Core;

/// A date and a time of day on the proleptic Gregorian calendar.
[NoAlloc]
public struct CivilTime
{
    public int Year = 1970;

    /// 1 to 12.
    public uint Month = 1;

    /// 1 to 31.
    public uint Day = 1;

    public uint Hour;

    public uint Minute;

    public uint Second;

    public CivilTime()
    {
    }
}

/// The wall clock, the user's time zone, and calendar dates: when something happened, as a user
/// reads it. Not for measuring durations: the wall clock jumps when the system's clock is set.
///
/// The Beef went to the platform for the zone offset, and said why: corlib's TimeZoneInfo.Local
/// is UTC off Windows, because its tz file reader is a stub. That is not true of this framework,
/// which reads the system's zone database on every platform, so three Windows imports and
/// localtime_r are gone and <see cref="GetLocalTimeOffset"/> is one call.
public static class WallClock
{
    /// DateTime's ticks (100 ns since 0001-01-01) at 1970-01-01 UTC: 719,162 days.
    public const long UnixEpochTicks = 719162L * TimeSpan.TicksPerDay;

    /// The wall clock: seconds since 1970-01-01 UTC.
    ///
    /// A property where the Beef had `GetUnixTime()`, because C# says a parameterless query is
    /// one.
    public static long UnixTime => UnixTimeOfTicks(DateTime.UtcNow.Ticks);

    /// A UTC time in DateTime's ticks (a file's modified time) as Unix seconds, rounded down.
    public static long UnixTimeOfTicks(long utcTicks)
    {
        long since = utcTicks - UnixEpochTicks;
        long seconds = since / TimeSpan.TicksPerSecond;
        if (since % TimeSpan.TicksPerSecond < 0)
        {
            seconds--;
        }

        return seconds;
    }

    /// Seconds the user's time zone is ahead of UTC at <paramref name="unixTime"/>, summer time
    /// included: add it to a Unix time to read the local date and clock with
    /// <see cref="CivilTimeOf"/>. 0 when the platform cannot say.
    public static long GetLocalTimeOffset(long unixTime)
    {
        try
        {
            return (long)TimeZoneInfo.Local
                .GetUtcOffset(DateTimeOffset.FromUnixTimeSeconds(unixTime))
                .TotalSeconds;
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException
            or ArgumentOutOfRangeException)
        {
            // No zone database, or a time outside what one can describe: the Beef answered 0 for
            // a platform that could not say, and so does this.
            return 0;
        }
    }

    /// The calendar date and time <paramref name="seconds"/> after 1970-01-01 00:00 (Howard
    /// Hinnant's civil_from_days): UTC for a Unix time, local time for one plus
    /// <see cref="GetLocalTimeOffset"/>.
    ///
    /// Kept as the arithmetic rather than handed to DateTime, which would be shorter and would
    /// also throw outside the years 1 to 9999 where this answers for any Unix time at all. It is
    /// pure integer work with no platform in it.
    public static CivilTime CivilTimeOf(long seconds)
    {
        long days = seconds / 86400;
        long rest = seconds % 86400;
        if (rest < 0)
        {
            rest += 86400;
            days--;
        }

        days += 719468;
        long era = (days >= 0 ? days : days - 146096) / 146097;
        long doe = days - (era * 146097);
        long yoe = (doe - (doe / 1460) + (doe / 36524) - (doe / 146096)) / 365;
        long doy = doe - ((365 * yoe) + (yoe / 4) - (yoe / 100));
        long mp = ((5 * doy) + 2) / 153;

        CivilTime civil = new CivilTime();
        civil.Day = (uint)(doy - (((153 * mp) + 2) / 5) + 1);
        civil.Month = (uint)(mp < 10 ? mp + 3 : mp - 9);
        civil.Year = (int)(yoe + (era * 400) + (civil.Month <= 2 ? 1 : 0));
        civil.Hour = (uint)(rest / 3600);
        civil.Minute = (uint)(rest % 3600 / 60);
        civil.Second = (uint)(rest % 60);
        return civil;
    }
}
