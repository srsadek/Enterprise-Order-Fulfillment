using OrderProcessor.Worker.Repositories;

namespace OrderProcessor.Worker.Services;

public sealed class OutboxRelayProcessor(SpannerOutboxRepository outboxRepository, OrderEventPublisher eventPublisher, ILogger<OutboxRelayProcessor> logger)
{
    private const int DefaultBatchSize = 20;
    private const int MaxAttempts = 5;

    /// <summary>Returns the next UTC retry time, or null when the relay has used all five attempts.</summary>
    public static DateTime? NextAttemptAt(long failures, DateTime failedAtUtc) => failures switch
    {
        1 => failedAtUtc.AddSeconds(5),
        2 => failedAtUtc.AddSeconds(15),
        3 => failedAtUtc.AddSeconds(30),
        4 => failedAtUtc.AddMinutes(1),
        _ => null
    };

    /// <summary>Attempts each due confirmation and returns the number marked as published.</summary>
    public async Task<int> ProcessPendingBatchAsync(CancellationToken ct)
    {
        var pending = await outboxRepository.GetPendingMessagesAsync(DefaultBatchSize, ct);
        if (pending.Count == 0)
            return 0;

        var publishedCount = 0;

        foreach (var message in pending)
        {
            ct.ThrowIfCancellationRequested();

            if (message.RetryCount >= MaxAttempts)
            {
                if (await outboxRepository.MarkExhaustedAsync(message.OutboxId, MaxAttempts, ct) > 0)
                    logger.LogError("Outbox {OutboxId} already exhausted its retry budget. Marked FAILED.", message.OutboxId);
                continue;
            }

            try
            {
                // Pub/Sub can accept the event just before a crash. Mark it published
                // only after acceptance and let the inventory consumer handle replays.
                await eventPublisher.PublishOutboxConfirmedAsync(message);
                await outboxRepository.MarkPublishedAsync(message.OutboxId, ct);
                publishedCount++;

                logger.LogInformation(
                    "Outbox message published [OutboxId: {OutboxId}, OrderId: {OrderId}, CorrelationId: {CorrelationId}]",
                    message.OutboxId, message.AggregateId, message.CorrelationId);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                var failures = message.RetryCount + 1;
                var nextAttempt = NextAttemptAt(failures, DateTime.UtcNow);
                if (await outboxRepository.RecordFailureAsync(message, ex.Message, nextAttempt, ct) == 0)
                    continue;

                if (nextAttempt.HasValue)
                {
                    logger.LogWarning(ex,
                        "Outbox {OutboxId} failed on attempt {Attempt}. Next attempt at {NextAttemptAtUtc}.",
                        message.OutboxId, failures, nextAttempt);
                }
                else
                {
                    // Keep the payload in Spanner. A Pub/Sub outage could also prevent delivery to a DLQ.
                    logger.LogError(ex,
                        "Outbox {OutboxId} marked FAILED after {Attempt} attempts. Manual review required for order {OrderId}, correlation {CorrelationId}.",
                        message.OutboxId, failures, message.AggregateId, message.CorrelationId);
                }
            }
        }

        return publishedCount;
    }
}
