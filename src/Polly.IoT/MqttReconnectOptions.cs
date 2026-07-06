namespace Polly.IoT;

/// <summary>
/// Options for IoT-optimized MQTT reconnection strategy.
/// Addresses reconnect storm amplification that occurs when
/// hundreds of devices reconnect simultaneously after a shared
/// connectivity event.
/// </summary>
public sealed class MqttReconnectOptions
{
    /// <summary>
    /// Initial delay before first reconnection attempt.
    /// Default: 1 second.
    /// </summary>
    public TimeSpan InitialDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Maximum delay between reconnection attempts.
    /// Default: 5 minutes.
    /// </summary>
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Maximum number of reconnection attempts before giving up.
    /// Default: int.MaxValue (retry indefinitely).
    /// </summary>
    public int MaxAttempts { get; init; } = int.MaxValue;

    /// <summary>
    /// Jitter factor applied to reconnection delay.
    /// Higher values spread reconnection load across more time.
    /// For large device fleets (100+ devices) use 0.8 or higher
    /// to prevent reconnect storm broker overload.
    /// Default: 0.5
    /// </summary>
    public double JitterFactor { get; init; } = 0.5;

    /// <summary>
    /// Number of devices in the fleet — used to auto-tune
    /// jitter factor for reconnect storm prevention.
    /// When set, overrides JitterFactor automatically:
    ///   1-10 devices:    JitterFactor = 0.2
    ///   11-50 devices:   JitterFactor = 0.4
    ///   51-100 devices:  JitterFactor = 0.6
    ///   100+ devices:    JitterFactor = 0.8
    /// </summary>
    public int? DeviceCount { get; init; }

    /// <summary>
    /// Called when a reconnection attempt begins.
    /// Use to activate offline buffer mode and log diagnostics.
    /// </summary>
    public Func<int, ValueTask>? OnReconnectAttempt { get; init; }

    /// <summary>
    /// Called when the circuit opens (connectivity lost).
    /// Use to activate offline message buffering.
    /// </summary>
    public Func<ValueTask>? OnCircuitOpen { get; init; }

    /// <summary>
    /// Called when the circuit closes (connectivity restored).
    /// Use to flush offline message buffer.
    /// </summary>
    public Func<ValueTask>? OnCircuitClose { get; init; }

    /// <summary>
    /// Called when all retry attempts are exhausted.
    /// Use to escalate to alerting system.
    /// </summary>
    public Func<Exception, ValueTask>? OnRetriesExhausted { get; init; }

    /// <summary>
    /// Computes the effective jitter factor based on DeviceCount
    /// or the explicitly configured JitterFactor.
    /// </summary>
    internal double EffectiveJitterFactor => DeviceCount switch
    {
        null => JitterFactor,
        <= 10 => 0.2,
        <= 50 => 0.4,
        <= 100 => 0.6,
        _ => 0.8
    };
}
