namespace Polly.IoT;

/// <summary>
/// Failure classification for IoT connectivity failures.
/// Unlike HTTP failures which are typically transient,
/// IoT failures require distinction between:
/// - Network connectivity loss (buffer and wait)
/// - Broker unavailability (circuit break and retry)
/// - Broker rejection (alert and escalate)
/// </summary>
public enum IoTFailureKind
{
    /// <summary>
    /// Device has no network connectivity.
    /// Correct response: activate offline buffering and wait.
    /// </summary>
    NetworkConnectivity,

    /// <summary>
    /// Broker is temporarily unavailable.
    /// Correct response: circuit break and retry with backoff.
    /// </summary>
    BrokerUnavailable,

    /// <summary>
    /// Broker rejected the connection (auth, protocol, config).
    /// Correct response: alert operator and do not retry automatically.
    /// </summary>
    BrokerRejection,

    /// <summary>
    /// Unknown failure type.
    /// </summary>
    Unknown
}

/// <summary>
/// Options for IoT-aware circuit breaker strategy.
/// Distinguishes between connectivity failures and broker failures
/// — a distinction that standard Polly circuit breakers do not make
/// but that is essential for correct IoT edge behavior.
/// </summary>
public sealed class IoTCircuitBreakerOptions
{
    /// <summary>
    /// Number of consecutive connectivity failures before
    /// the circuit opens for connectivity failures.
    /// Default: 3
    /// </summary>
    public int ConnectivityFailureThreshold { get; init; } = 3;

    /// <summary>
    /// Number of consecutive broker failures before
    /// the circuit opens for broker failures.
    /// Default: 5
    /// </summary>
    public int BrokerFailureThreshold { get; init; } = 5;

    /// <summary>
    /// How long the circuit stays open before attempting recovery.
    /// Default: 30 seconds.
    /// </summary>
    public TimeSpan BreakDuration { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Function that classifies an exception as a specific IoT failure kind.
    /// Override to match your MQTT library's exception types.
    /// Default implementation uses exception message heuristics.
    /// </summary>
    public Func<Exception, IoTFailureKind>? FailureClassifier { get; init; }

    /// <summary>
    /// Called when a connectivity failure is detected.
    /// Use to activate offline buffering.
    /// </summary>
    public Func<Exception, ValueTask>? OnConnectivityFailure { get; init; }

    /// <summary>
    /// Called when a broker failure is detected.
    /// Use to log broker health and alert monitoring.
    /// </summary>
    public Func<Exception, ValueTask>? OnBrokerFailure { get; init; }

    /// <summary>
    /// Called when a broker rejection is detected.
    /// Use to alert operator — automatic retry is not appropriate.
    /// </summary>
    public Func<Exception, ValueTask>? OnBrokerRejection { get; init; }

    /// <summary>
    /// Called when the circuit opens.
    /// </summary>
    public Func<IoTFailureKind, ValueTask>? OnCircuitOpen { get; init; }

    /// <summary>
    /// Called when the circuit closes (half-open probe succeeded).
    /// </summary>
    public Func<ValueTask>? OnCircuitClose { get; init; }

    /// <summary>
    /// Classifies an exception using the configured classifier
    /// or the default heuristic classifier.
    /// </summary>
    internal IoTFailureKind Classify(Exception ex)
    {
        if (FailureClassifier is not null)
            return FailureClassifier(ex);

        // Default heuristic classification based on exception message
        var message = ex.Message.ToLowerInvariant();

        if (message.Contains("network") ||
            message.Contains("connection refused") ||
            message.Contains("timed out") ||
            message.Contains("unreachable") ||
            message.Contains("no route"))
            return IoTFailureKind.NetworkConnectivity;

        if (message.Contains("unauthorized") ||
            message.Contains("forbidden") ||
            message.Contains("not authorized") ||
            message.Contains("bad user name") ||
            message.Contains("identifier rejected"))
            return IoTFailureKind.BrokerRejection;

        if (message.Contains("broker") ||
            message.Contains("server unavailable") ||
            message.Contains("service unavailable"))
            return IoTFailureKind.BrokerUnavailable;

        return IoTFailureKind.Unknown;
    }
}
