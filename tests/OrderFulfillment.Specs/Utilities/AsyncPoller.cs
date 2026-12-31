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
        T? lastValue = default;

        while (stopwatch.Elapsed < effectiveTimeout)
        {
            lastValue = await probe();
            if (lastValue is not null && predicate(lastValue))
            {
                return lastValue;
            }

            await Task.Delay(effectiveInterval);
        }

        throw new TimeoutException(
            $"Timed out after {effectiveTimeout.TotalSeconds:F1}s waiting for {description ?? "condition"}. Last observed value: {lastValue}");
    }
}
