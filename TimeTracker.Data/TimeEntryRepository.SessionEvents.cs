using Dapper;
using Microsoft.Data.Sqlite;
using TimeTracker.Core.Models;

namespace TimeTracker.Data;

public sealed partial class TimeEntryRepository
{
    private static async Task ApplySessionEventsMigrationAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        using var transaction = connection.BeginTransaction();
        var version = await connection.ExecuteScalarAsync<int>(new CommandDefinition("PRAGMA user_version;",
            transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (version >= 5) return;

        // Existing rows have no provenance. Leave their machine columns empty so a copied DB cannot claim them.
        const string sql = """
            ALTER TABLE ScreenSessionEvents ADD COLUMN ComputerName TEXT;
            ALTER TABLE ScreenSessionEvents ADD COLUMN ComputerId TEXT;
            ALTER TABLE ScreenSessionEvents ADD COLUMN WindowsEventKey TEXT;
            DROP INDEX IF EXISTS IX_ScreenSessionEvents_OccurredUtc;
            CREATE INDEX IX_ScreenSessionEvents_Computer_Occurred ON ScreenSessionEvents(ComputerId, OccurredUtc DESC, Id DESC);
            CREATE UNIQUE INDEX IX_ScreenSessionEvents_Computer_WindowsEvent ON ScreenSessionEvents(ComputerId, WindowsEventKey)
                WHERE WindowsEventKey IS NOT NULL;
            PRAGMA user_version = 5;
            """;
        await connection.ExecuteAsync(new CommandDefinition(sql, transaction: transaction, cancellationToken: cancellationToken))
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RecordSessionEventAsync(string eventType, DateTime occurredUtc, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT INTO ScreenSessionEvents (ComputerId, ComputerName, EventType, OccurredUtc, CreatedUtc)
            SELECT @ComputerId, @ComputerName, @EventType, @OccurredUtc, @CreatedUtc
            WHERE NOT EXISTS (
                SELECT 1 FROM ScreenSessionEvents
                WHERE ComputerId = @ComputerId AND EventType = @EventType
                AND (OccurredUtc = @OccurredUtc OR (WindowsEventKey IS NOT NULL AND OccurredUtc BETWEEN @FromUtc AND @ToUtc)));
            """;
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql, SessionEventParameters(eventType, occurredUtc),
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    public async Task ImportSessionEventsAsync(IReadOnlyList<WindowsSessionEvent> events, CancellationToken cancellationToken = default)
    {
        if (events.Count == 0) return;
        // Prefer the Windows timestamp when it matches a live notification. Keep the original row ID.
        const string sql = """
            UPDATE ScreenSessionEvents
            SET WindowsEventKey = @WindowsEventKey, OccurredUtc = @OccurredUtc
            WHERE Id = (
                SELECT Id FROM ScreenSessionEvents
                WHERE ComputerId = @ComputerId AND EventType = @EventType AND WindowsEventKey IS NULL
                AND OccurredUtc BETWEEN @FromUtc AND @ToUtc
                ORDER BY ABS(julianday(OccurredUtc) - julianday(@OccurredUtc)), Id LIMIT 1)
            AND NOT EXISTS (SELECT 1 FROM ScreenSessionEvents WHERE ComputerId = @ComputerId AND WindowsEventKey = @WindowsEventKey);

            INSERT INTO ScreenSessionEvents (ComputerId, ComputerName, EventType, OccurredUtc, CreatedUtc, WindowsEventKey)
            VALUES (@ComputerId, @ComputerName, @EventType, @OccurredUtc, @CreatedUtc, @WindowsEventKey)
            ON CONFLICT(ComputerId, WindowsEventKey) WHERE WindowsEventKey IS NOT NULL DO NOTHING;
            """;
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = connection.BeginTransaction();
        foreach (var item in events)
        {
            await connection.ExecuteAsync(new CommandDefinition(sql,
                SessionEventParameters(item.EventType, item.OccurredUtc, item.EventKey), transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScreenSessionPage> GetSessionEventsPageAsync(int pageIndex, int pageSize, int? throughId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        const string capSql = "SELECT COALESCE(MAX(Id), 0) FROM ScreenSessionEvents;";
        const string countSql = "SELECT COUNT(*) FROM ScreenSessionEvents WHERE ComputerId = @ComputerId AND Id <= @ThroughId;";
        const string pageSql = """
            SELECT Id, EventType, OccurredUtc, CreatedUtc FROM ScreenSessionEvents
            WHERE ComputerId = @ComputerId AND Id <= @ThroughId
            ORDER BY OccurredUtc DESC, Id DESC LIMIT @Take OFFSET @Skip;
            """;
        var computerId = GetSessionComputerId();
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = connection.BeginTransaction(deferred: true);
        // Keep live inserts from shifting older pages until the user refreshes.
        var cap = throughId ?? await connection.ExecuteScalarAsync<int>(new CommandDefinition(capSql,
            transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var count = await connection.ExecuteScalarAsync<int>(new CommandDefinition(countSql, new { ComputerId = computerId, ThroughId = cap },
            transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var index = Math.Clamp(pageIndex, 0, Math.Max(0, (count - 1) / pageSize));
        var events = await connection.QueryAsync<ScreenSessionEventDto>(new CommandDefinition(pageSql,
            new { ComputerId = computerId, ThroughId = cap, Take = pageSize, Skip = index * pageSize }, transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new ScreenSessionPage(index, count, cap, events.Select(ToModel).ToList());
    }

    private string GetSessionComputerId() => _computerId ?? throw new InvalidOperationException("The Windows computer identity is unavailable.");

    private object SessionEventParameters(string eventType, DateTime occurredUtc, string? windowsEventKey = null) => new
    {
        ComputerId = GetSessionComputerId(),
        ComputerName = _computerName,
        EventType = eventType,
        OccurredUtc = ToUtcString(occurredUtc),
        CreatedUtc = ToUtcString(DateTime.UtcNow),
        FromUtc = ToUtcString(occurredUtc.AddSeconds(-5)),
        ToUtc = ToUtcString(occurredUtc.AddSeconds(5)),
        WindowsEventKey = windowsEventKey
    };
}
