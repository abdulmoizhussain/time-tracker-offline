using TimeTracker.Core.Models;

namespace TimeTracker.Core.Contracts;

public interface IScreenSessionEventRepository
{
    Task RecordSessionEventAsync(string eventType, DateTime occurredUtc, CancellationToken cancellationToken = default);
    Task ImportSessionEventsAsync(IReadOnlyList<WindowsSessionEvent> events, CancellationToken cancellationToken = default);
    Task<ScreenSessionPage> GetSessionEventsPageAsync(int pageIndex, int pageSize, int? throughId = null,
        CancellationToken cancellationToken = default);
}
