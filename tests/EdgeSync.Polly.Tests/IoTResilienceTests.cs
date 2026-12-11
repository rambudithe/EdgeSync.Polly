using FluentAssertions;
using global::Polly;
using global::Polly.IoT;
using Xunit;

namespace EdgeSync.Polly.Tests;

public class MqttReconnectOptionsTests
{
    [Fact]
    public void EffectiveJitterFactor_WhenDeviceCountNull_UsesConfiguredJitterFactor()
    {
        var options = new MqttReconnectOptions { JitterFactor = 0.7 };
        options.EffectiveJitterFactor.Should().Be(0.7);
    }

    [Theory]
    [InlineData(5, 0.2)]
    [InlineData(10, 0.2)]
    [InlineData(25, 0.4)]
    [InlineData(50, 0.4)]
    [InlineData(75, 0.6)]
    [InlineData(100, 0.6)]
    [InlineData(101, 0.8)]
    [InlineData(500, 0.8)]
    public void EffectiveJitterFactor_WhenDeviceCountSet_AutoTunesJitter(
        int deviceCount, double expectedJitter)
    {
        var options = new MqttReconnectOptions { DeviceCount = deviceCount };
        options.EffectiveJitterFactor.Should().Be(expectedJitter);
    }

    [Fact]
    public void DefaultOptions_HaveReasonableValues()
    {
        var options = new MqttReconnectOptions();
        options.InitialDelay.Should().Be(TimeSpan.FromSeconds(1));
        options.MaxDelay.Should().Be(TimeSpan.FromMinutes(5));
        options.MaxAttempts.Should().Be(int.MaxValue);
        options.JitterFactor.Should().Be(0.5);
    }
}

public class IoTCircuitBreakerOptionsTests
{
    [Theory]
    [InlineData("network error", IoTFailureKind.NetworkConnectivity)]
    [InlineData("connection refused", IoTFailureKind.NetworkConnectivity)]
    [InlineData("timed out", IoTFailureKind.NetworkConnectivity)]
    [InlineData("unauthorized access", IoTFailureKind.BrokerRejection)]
    [InlineData("bad user name or password", IoTFailureKind.BrokerRejection)]
    [InlineData("broker unavailable", IoTFailureKind.BrokerUnavailable)]
    [InlineData("server unavailable", IoTFailureKind.BrokerUnavailable)]
    [InlineData("something unexpected", IoTFailureKind.Unknown)]
    public void DefaultClassifier_CorrectlyClassifiesExceptions(
        string message, IoTFailureKind expected)
    {
        var options = new IoTCircuitBreakerOptions();
        var ex = new Exception(message);
        options.Classify(ex).Should().Be(expected);
    }

    [Fact]
    public void CustomClassifier_OverridesDefaultClassification()
    {
        var options = new IoTCircuitBreakerOptions
        {
            FailureClassifier = _ => IoTFailureKind.BrokerRejection
        };
        options.Classify(new Exception("network error"))
               .Should().Be(IoTFailureKind.BrokerRejection);
    }

    [Fact]
    public void DefaultOptions_HaveReasonableValues()
    {
        var options = new IoTCircuitBreakerOptions();
        options.ConnectivityFailureThreshold.Should().Be(3);
        options.BrokerFailureThreshold.Should().Be(5);
        options.BreakDuration.Should().Be(TimeSpan.FromSeconds(30));
    }
}

public class IoTJitterCalculatorTests
{
    [Fact]
    public void ComputeDelay_FirstAttempt_ReturnsNearInitialDelay()
    {
        var delay = IoTJitterCalculator.ComputeDelay(
            attemptNumber: 0,
            initialDelay: TimeSpan.FromSeconds(1),
            maxDelay: TimeSpan.FromMinutes(5),
            jitterFactor: 0.0); // No jitter for predictable test

        delay.Should().BeCloseTo(TimeSpan.FromSeconds(1),
            precision: TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public void ComputeDelay_NeverExceedsMaxDelay()
    {
        var maxDelay = TimeSpan.FromMinutes(5);

        for (int attempt = 0; attempt < 20; attempt++)
        {
            var delay = IoTJitterCalculator.ComputeDelay(
                attempt,
                TimeSpan.FromSeconds(1),
                maxDelay,
                jitterFactor: 0.0);

            delay.Should().BeLessOrEqualTo(maxDelay);
        }
    }

    [Fact]
    public void ComputeDelay_NeverNegative()
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            var delay = IoTJitterCalculator.ComputeDelay(
                attempt,
                TimeSpan.FromSeconds(1),
                TimeSpan.FromMinutes(5),
                jitterFactor: 1.0); // Max jitter

            delay.Should().BeGreaterOrEqualTo(TimeSpan.Zero);
        }
    }

    [Theory]
    [InlineData(5, 0.2)]
    [InlineData(50, 0.4)]
    [InlineData(100, 0.6)]
    [InlineData(500, 0.8)]
    [InlineData(1000, 0.95)]
    public void RecommendedJitterFactor_ScalesWithFleetSize(
        int deviceCount, double expected)
    {
        IoTJitterCalculator.RecommendedJitterFactor(deviceCount)
            .Should().Be(expected);
    }
}

public class IoTResilienceExtensionsTests
{
    [Fact]
    public void AddMqttReconnect_BuildsPipelineSuccessfully()
    {
        var pipeline = new ResiliencePipelineBuilder()
            .AddMqttReconnect(new MqttReconnectOptions
            {
                MaxAttempts = 3,
                InitialDelay = TimeSpan.FromMilliseconds(10),
                MaxDelay = TimeSpan.FromMilliseconds(100)
            })
            .Build();

        pipeline.Should().NotBeNull();
    }

    [Fact]
    public void AddIoTCircuitBreaker_BuildsPipelineSuccessfully()
    {
        var pipeline = new ResiliencePipelineBuilder()
            .AddIoTCircuitBreaker(new IoTCircuitBreakerOptions
            {
                ConnectivityFailureThreshold = 3,
                BreakDuration = TimeSpan.FromSeconds(1)
            })
            .Build();

        pipeline.Should().NotBeNull();
    }

    [Fact]
    public void AddIoTResilience_CombinesBothStrategies()
    {
        var pipeline = new ResiliencePipelineBuilder()
            .AddIoTResilience(
                new IoTCircuitBreakerOptions(),
                new MqttReconnectOptions { MaxAttempts = 3 })
            .Build();

        pipeline.Should().NotBeNull();
    }

    [Fact]
    public async Task MqttReconnect_CallsOnReconnectAttempt()
    {
        var attempts = new List<int>();

        var pipeline = new ResiliencePipelineBuilder()
            .AddMqttReconnect(new MqttReconnectOptions
            {
                MaxAttempts = 2,
                InitialDelay = TimeSpan.FromMilliseconds(1),
                MaxDelay = TimeSpan.FromMilliseconds(10),
                OnReconnectAttempt = attempt =>
                {
                    attempts.Add(attempt);
                    return ValueTask.CompletedTask;
                }
            })
            .Build();

        await Assert.ThrowsAnyAsync<Exception>(async () =>
            await pipeline.ExecuteAsync(
                _ => ValueTask.FromException(
                    new Exception("connection refused"))));

        attempts.Should().NotBeEmpty();
    }

    [Fact]
    public async Task IoTCircuitBreaker_CallsOnConnectivityFailure()
    {
        bool connectivityFailureCalled = false;

        var pipeline = new ResiliencePipelineBuilder()
            .AddIoTCircuitBreaker(new IoTCircuitBreakerOptions
            {
                ConnectivityFailureThreshold = 2,
                BreakDuration = TimeSpan.FromSeconds(1),
                OnConnectivityFailure = _ =>
                {
                    connectivityFailureCalled = true;
                    return ValueTask.CompletedTask;
                }
            })
            .Build();

        // Trigger enough failures to open the circuit
        for (int i = 0; i < 5; i++)
        {
            try
            {
                await pipeline.ExecuteAsync(
                    _ => ValueTask.FromException(
                        new Exception("network error")));
            }
            catch { }
        }

        connectivityFailureCalled.Should().BeTrue();
    }
}
