using OrderProcessor.Worker.Services;

namespace OrderFulfillment.UnitTests;

public class OutboxRelayProcessorTests
{
    /// <summary>Checks the scheduled delay after each retryable failure.</summary>
    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 15)]
    [InlineData(3, 30)]
    [InlineData(4, 60)]
    public void FailedPublishSchedulesNextAttempt(int failures, int delaySeconds)
    {
        var now = DateTime.UtcNow;
        Assert.Equal(now.AddSeconds(delaySeconds), OutboxRelayProcessor.NextAttemptAt(failures, now));
    }

    /// <summary>Checks that a fifth or later failure stops automatic retries.</summary>
    [Theory]
    [InlineData(5)]
    [InlineData(100)]
    public void ExhaustedRetryBudgetHasNoNextAttempt(int failures)
    {
        Assert.Null(OutboxRelayProcessor.NextAttemptAt(failures, DateTime.UtcNow));
    }
}
