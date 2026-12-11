namespace Polly.IoT;

/// <summary>
/// Resilience context property keys for Polly.IoT strategies.
/// </summary>
internal static class IoTResilienceKeys
{
    public static readonly ResiliencePropertyKey<MqttReconnectOptions> MqttReconnectOptions =
        new("Polly.IoT.MqttReconnectOptions");

    public static readonly ResiliencePropertyKey<IoTCircuitBreakerOptions> CircuitBreakerOptions =
        new("Polly.IoT.CircuitBreakerOptions");
}
