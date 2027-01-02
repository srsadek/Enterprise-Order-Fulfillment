using System.Diagnostics;

namespace OrderFulfillment.Specs.Utilities;

public static class AsyncPoller
{
    /// <summary>Repeats the probe until the condition holds or the timeout expires.</summary>
    public static async Task<T> WaitUntilAsync<T>(Func<Task<T?>> probe, Func<T, bool> predicate, TimeSpan? timeout = null, TimeSpan? interval = null,
        string? description = null)
    {
        var effectiveTimeout = timeout ?? TimeSpan.FromSeconds(20);
        var effectiveInterval = interval ?? TimeSpan.FromMilliseconds(250);
        var stopwatch = Stopwatch.StartNew();
        var attempts = 0;
        var outcome = "Interrupted";

        try
        {
            while (stopwatch.Elapsed < effectiveTimeout)
            {
                attempts++;
                var value = await probe();
                if (value is not null && predicate(value))
                {
                    outcome = "Matched";
                    return value;
                }

                await Task.Delay(effectiveInterval);
            }

            outcome = "Timed out";
            throw new TimeoutException($"Timed out after {effectiveTimeout.TotalSeconds:F1}s waiting for {description ?? "condition"}.");
        }
        finally
        {
            // One attachment per wait, including when the probe throws.
            AllureLogger.Json("Polling summary", new
            {
                Condition = description,
                Attempts = attempts,
                DurationMs = stopwatch.ElapsedMilliseconds,
                Status = outcome
            });
        }
    }
}
