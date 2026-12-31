using Google.Cloud.Spanner.Data;
using Shared.Data.Spanner;

namespace OrderProcessor.Worker.Repositories;

public sealed record PendingOutboxMessage(string OutboxId, string EventType, string TopicName, string AggregateId, string CorrelationId, string Payload,
    long RetryCount);

public sealed class SpannerOutboxRepository(ISpannerDbExecutor db)
{
    /// <summary>Reads up to one batch of pending events whose retry time has arrived.</summary>
    public Task<List<PendingOutboxMessage>> GetPendingMessagesAsync(int batchSize, CancellationToken ct)
    {
        // A NULL schedule means the event has never been attempted or was manually requeued.
        return db.QueryAsync(
            @"SELECT OutboxId, EventType, TopicName, AggregateId, CorrelationId, Payload, RetryCount
              FROM OutboxMessages
              WHERE Status = 'PENDING'
                AND (NextAttemptAtUtc IS NULL OR NextAttemptAtUtc <= CURRENT_TIMESTAMP())
              ORDER BY CreatedAtUtc, OutboxId
              LIMIT @batchSize",
            r => new PendingOutboxMessage(
                OutboxId: r.GetFieldValue<string>("OutboxId"),
                EventType: r.GetFieldValue<string>("EventType"),
                TopicName: r.GetFieldValue<string>("TopicName"),
                AggregateId: r.GetFieldValue<string>("AggregateId"),
                CorrelationId: r.GetFieldValue<string>("CorrelationId"),
                Payload: r.GetFieldValue<string>("Payload"),
                RetryCount: r.GetFieldValue<long>("RetryCount")),
            new SpannerParameterCollection { { "batchSize", SpannerDbType.Int64, (long)batchSize } },
            ct: ct);
    }

    // Older relay versions retried indefinitely. Preserve the last error on exhausted rows.
    /// <summary>Moves a pending event left by an older relay to FAILED if it has reached the attempt limit.</summary>
    public Task<int> MarkExhaustedAsync(string outboxId, long limit, CancellationToken ct) =>
        db.ExecuteDmlAsync(
            @"UPDATE OutboxMessages SET Status = 'FAILED', NextAttemptAtUtc = NULL
              WHERE OutboxId = @outboxId AND Status = 'PENDING' AND RetryCount >= @limit",
            new SpannerParameterCollection
            {
                { "outboxId", SpannerDbType.String, outboxId },
                { "limit", SpannerDbType.Int64, limit }
            }, ct: ct);

    /// <summary>Records when Pub/Sub accepted the event and clears its retry schedule and last error.</summary>
    public Task MarkPublishedAsync(string outboxId, CancellationToken ct)
    {
        return db.ExecuteDmlAsync(
            @"UPDATE OutboxMessages
              SET Status = 'PUBLISHED',
                  PublishedAtUtc = @publishedAtUtc,
                  NextAttemptAtUtc = NULL,
                  LastError = NULL
              WHERE OutboxId = @outboxId AND Status = 'PENDING'",
            new SpannerParameterCollection
            {
                { "outboxId", SpannerDbType.String, outboxId },
                { "publishedAtUtc", SpannerDbType.Timestamp, DateTime.UtcNow }
            },
            ct: ct);
    }

    /// <summary>Saves the error and next attempt time. A missing retry time moves the event to FAILED for manual review.</summary>
    public Task<int> RecordFailureAsync(PendingOutboxMessage message, string error, DateTime? nextAttempt, CancellationToken ct)
    {
        // Persist the schedule with the failure count so restarts cannot reset the retry budget.
        // The count check prevents a stale attempt from overwriting a newer result.
        return db.ExecuteDmlAsync(
            @"UPDATE OutboxMessages
              SET RetryCount = RetryCount + 1,
                  Status = @status,
                  NextAttemptAtUtc = @nextAttempt,
                  LastError = @lastError
              WHERE OutboxId = @outboxId AND Status = 'PENDING' AND RetryCount = @previousCount",
            new SpannerParameterCollection
            {
                { "outboxId", SpannerDbType.String, message.OutboxId },
                { "previousCount", SpannerDbType.Int64, message.RetryCount },
                { "status", SpannerDbType.String, nextAttempt.HasValue ? "PENDING" : "FAILED" },
                { "nextAttempt", SpannerDbType.Timestamp, (object?)nextAttempt ?? DBNull.Value },
                { "lastError", SpannerDbType.String, error.Length <= 1024 ? error : error[..1024] }
            },
            ct: ct);
    }
}
