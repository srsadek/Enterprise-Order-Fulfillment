using Google.Cloud.Spanner.Data;
using Google.Cloud.Spanner.V1;
using Shared.Data.Spanner;

namespace OrderIngest.Api.Repositories;

public sealed record IdempotencyRecord(string IdempotencyKey, string OrderId, string CorrelationId, decimal TotalAmount);

public sealed class IdempotencyRepository(ISpannerDbExecutor db)
{
    /// <summary>Returns the original order for a known key. For a new key, runs the callback inside a retriable transaction.</summary>
    public Task<(bool IsDuplicate, IdempotencyRecord Record)> TryClaimKeyAndExecuteAsync(string idempotencyKey, IdempotencyRecord candidate,
        Func<Task> onNewKeyAction, CancellationToken ct)
    {
        return db.ExecuteInTransactionAsync(async tx =>
        {
            var existing = await db.QuerySingleOrDefaultAsync(
                @"SELECT IdempotencyKey, OrderId, CorrelationId, TotalAmount
                  FROM ApiIdempotencyKeys
                  WHERE IdempotencyKey = @key",
                r => new IdempotencyRecord(
                    IdempotencyKey: r.GetFieldValue<string>("IdempotencyKey"),
                    OrderId: r.GetFieldValue<string>("OrderId"),
                    CorrelationId: r.GetFieldValue<string>("CorrelationId"),
                    TotalAmount: r.GetFieldValue<SpannerNumeric>("TotalAmount").ToDecimal(LossOfPrecisionHandling.Throw)),
                new SpannerParameterCollection { { "key", SpannerDbType.String, idempotencyKey } },
                tx,
                ct);

            if (existing is not null)
            {
                return (true, existing);
            }

            await db.InsertAsync(
                "ApiIdempotencyKeys",
                new SpannerParameterCollection
                {
                    { "IdempotencyKey", SpannerDbType.String, idempotencyKey },
                    { "OrderId", SpannerDbType.String, candidate.OrderId },
                    { "CorrelationId", SpannerDbType.String, candidate.CorrelationId },
                    { "TotalAmount", SpannerDbType.Numeric, SpannerNumeric.FromDecimal(candidate.TotalAmount, LossOfPrecisionHandling.Throw) },
                    { "CreatedAtUtc", SpannerDbType.Timestamp, DateTime.UtcNow }
                },
                tx,
                ct);

            await onNewKeyAction();

            return (false, candidate);
        }, ct);
    }
}
