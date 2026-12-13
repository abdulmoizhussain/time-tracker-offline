namespace TimeTracker.Core.Models;

public sealed class ScreenSessionEvent
{
    public int Id { get; set; }
    public string EventType { get; set; } = string.Empty;
    public DateTime OccurredUtc { get; set; }
    public DateTime CreatedUtc { get; set; }
}

public sealed record WindowsSessionEvent(string EventKey, string EventType, DateTime OccurredUtc);

public sealed record ScreenSessionPage(int PageIndex, int TotalCount, int ThroughId, IReadOnlyList<ScreenSessionEvent> Events);
