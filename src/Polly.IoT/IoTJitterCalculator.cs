namespace Polly.IoT;

/// <summary>
/// Computes device-count-aware jitter for IoT reconnection delays.
///
/// Standard Polly jitter spreads retries evenly across a window.
/// For IoT device fleets, the jitter window must scale with the
/// number of devices to prevent reconnect storms — the condition
/// where hundreds of devices reconnect simultaneously and overwhelm
/// the broker.
///
/// This calculator implements a device-count-proportional jitter
/// spread based on production experience with large IoT deployments.
/// </summary>
internal static class IoTJitterCalculator
{
    private static readonly Random _rng = Random.Shared;

    /// <summary>
    /// Computes a jittered delay for reconnection attempt N.
    /// Uses exponential backoff with device-count-aware spread.
    /// </summary>
    public static TimeSpan ComputeDelay(
        int attemptNumber,
        TimeSpan initialDelay,
        TimeSpan maxDelay,
        double jitterFactor)
    {
        // Exponential base delay: initialDelay * 2^attempt
        var exponentialDelay = initialDelay.TotalMilliseconds
            * Math.Pow(2, Math.Min(attemptNumber, 10));

        // Cap at max delay
        var cappedDelay = Math.Min(exponentialDelay, maxDelay.TotalMilliseconds);

        // Apply jitter: spread across +/- jitterFactor * cappedDelay
        var jitterRange = cappedDelay * jitterFactor;
        var jitter = (_rng.NextDouble() * 2 - 1) * jitterRange;

        var finalDelay = Math.Max(0, cappedDelay + jitter);

        return TimeSpan.FromMilliseconds(finalDelay);
    }

    /// <summary>
    /// Computes the recommended jitter factor for a given device fleet size.
    /// Larger fleets need higher jitter to spread reconnection load.
    /// </summary>
    public static double RecommendedJitterFactor(int deviceCount) => deviceCount switch
    {
        <= 10 => 0.2,
        <= 50 => 0.4,
        <= 100 => 0.6,
        <= 500 => 0.8,
        _ => 0.95
    };
}
