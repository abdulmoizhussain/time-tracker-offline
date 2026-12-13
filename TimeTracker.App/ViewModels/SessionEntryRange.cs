namespace TimeTracker.App.ViewModels;

internal static class SessionEntryRange
{
    private static DateTime WholeSeconds(DateTime utc) => utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerSecond));

    public static long DurationSeconds(DateTime startUtc, DateTime endUtc) =>
        (WholeSeconds(endUtc) - WholeSeconds(startUtc)).Ticks / TimeSpan.TicksPerSecond;

    public static IReadOnlyList<(DateTime StartUtc, DateTime EndUtc)> SplitAtLocalMidnight(DateTime startUtc, DateTime endUtc)
    {
        var start = WholeSeconds(startUtc);
        var end = WholeSeconds(endUtc);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(end, start);
        var ranges = new List<(DateTime StartUtc, DateTime EndUtc)>();
        var lastDate = end.ToLocalTime().Date;
        for (var date = start.ToLocalTime().Date; date < lastDate;)
        {
            date = date.AddDays(1);
            var midnight = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
            var zone = TimeZoneInfo.Local;
            var boundary = zone.IsAmbiguousTime(midnight)
                ? new DateTimeOffset(midnight, zone.GetAmbiguousTimeOffsets(midnight).Max()).UtcDateTime
                : midnight.ToUniversalTime();
            if (boundary <= start || boundary >= end) continue;
            ranges.Add((start, boundary));
            start = boundary;
        }
        ranges.Add((start, end));
        return ranges;
    }
}
