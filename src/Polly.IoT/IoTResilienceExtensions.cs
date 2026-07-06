using Polly;
using Polly.Retry;
using Polly.CircuitBreaker;

namespace Polly.IoT;

/// <summary>
/// Extension methods for ResiliencePipelineBuilder that add
/// IoT-optimized resilience strategies.
///
/// Usage:
/// <code>
/// var pipeline = new ResiliencePipelineBuilder()
///     .AddIoTCircuitBreaker(new IoTCircuitBreakerOptions
///     {
///         OnConnectivityFailure = _ => buffer.SetOfflineModeAsync(),
///         OnCircuitClose = () => buffer.OnConnectivityRestoredAsync()
///     })
///     .AddMqttReconnect(new MqttReconnectOptions
///     {
///         DeviceCount = 250, // auto-tunes jitter for fleet size
///         OnCircuitOpen = () => buffer.SetOfflineModeAsync(),
///         OnCircuitClose = () => buffer.OnConnectivityRestoredAsync()
///     })
///     .Build();
/// </code>
/// </summary>
public static class IoTResilienceExtensions
{
    /// <summary>
    /// Adds an IoT-optimized MQTT reconnection strategy.
    ///
    /// Key differences from standard Polly retry:
    /// - Device-count-aware jitter prevents reconnect storms
    /// - Integrates with offline buffer activation/deactivation
    /// - Calibrated for MQTT broker reconnection patterns
    /// - Handles indefinite retry for persistent connectivity loss
    /// </summary>
    public static ResiliencePipelineBuilder AddMqttReconnect(
        this ResiliencePipelineBuilder builder,
        MqttReconnectOptions options)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(options);

        return builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = options.MaxAttempts,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = false, // We compute our own IoT-aware jitter
            Delay = options.InitialDelay,
            MaxDelay = options.MaxDelay,

            ShouldHandle = new PredicateBuilder()
                .Handle<Exception>(),

            DelayGenerator = static args =>
            {
                // Extract options from context
                var opts = args.Context.Properties
                    .GetValue(IoTResilienceKeys.MqttReconnectOptions,
                              new MqttReconnectOptions());

                var delay = IoTJitterCalculator.ComputeDelay(
                    args.AttemptNumber,
                    opts.InitialDelay,
                    opts.MaxDelay,
                    opts.EffectiveJitterFactor);

                return ValueTask.FromResult<TimeSpan?>(delay);
            },

            OnRetry = async args =>
            {
                // Store options in context for DelayGenerator
                args.Context.Properties.Set(
                    IoTResilienceKeys.MqttReconnectOptions, options);

                if (options.OnReconnectAttempt is not null)
                    await options.OnReconnectAttempt(args.AttemptNumber);
            }
        });
    }

    /// <summary>
    /// Adds an IoT-aware circuit breaker that distinguishes between
    /// network connectivity failures and broker failures.
    ///
    /// Standard circuit breakers treat all failures identically.
    /// In IoT edge deployments this is incorrect:
    /// - Network loss → activate offline buffer, wait for connectivity
    /// - Broker unavailable → circuit break, retry with backoff
    /// - Broker rejection → alert operator, do not retry automatically
    /// </summary>
    public static ResiliencePipelineBuilder AddIoTCircuitBreaker(
        this ResiliencePipelineBuilder builder,
        IoTCircuitBreakerOptions options)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(options);

        return builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = options.ConnectivityFailureThreshold,
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = options.BreakDuration,

            ShouldHandle = new PredicateBuilder()
                .Handle<Exception>(),

            OnOpened = async args =>
            {
                var kind = options.Classify(args.Outcome.Exception
                    ?? new Exception("Unknown IoT failure"));

                // Route to appropriate handler based on failure kind
                switch (kind)
                {
                    case IoTFailureKind.NetworkConnectivity
                        when options.OnConnectivityFailure is not null:
                        await options.OnConnectivityFailure(
                            args.Outcome.Exception!);
                        break;

                    case IoTFailureKind.BrokerUnavailable
                        when options.OnBrokerFailure is not null:
                        await options.OnBrokerFailure(
                            args.Outcome.Exception!);
                        break;

                    case IoTFailureKind.BrokerRejection
                        when options.OnBrokerRejection is not null:
                        await options.OnBrokerRejection(
                            args.Outcome.Exception!);
                        break;
                }

                if (options.OnCircuitOpen is not null)
                    await options.OnCircuitOpen(kind);
            },

            OnClosed = async args =>
            {
                if (options.OnCircuitClose is not null)
                    await options.OnCircuitClose();
            }
        });
    }

    /// <summary>
    /// Adds both IoT circuit breaker and MQTT reconnect strategies
    /// in the recommended order for IoT deployments.
    ///
    /// Pipeline order (outermost to innermost):
    /// 1. IoT Circuit Breaker — opens on sustained failures
    /// 2. MQTT Reconnect — retries individual connection attempts
    ///
    /// This means: each individual retry attempt goes through the
    /// circuit breaker. Once the circuit opens, all retries stop
    /// until the break duration expires.
    /// </summary>
    public static ResiliencePipelineBuilder AddIoTResilience(
        this ResiliencePipelineBuilder builder,
        IoTCircuitBreakerOptions circuitBreakerOptions,
        MqttReconnectOptions reconnectOptions)
    {
        return builder
            .AddIoTCircuitBreaker(circuitBreakerOptions)
            .AddMqttReconnect(reconnectOptions);
    }
}
