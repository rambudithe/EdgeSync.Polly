# EdgeSync.Polly

[![NuGet version](https://img.shields.io/nuget/v/EdgeSync.Polly.svg)](https://www.nuget.org/packages/EdgeSync.Polly)
[![CI](https://github.com/rambudithe/EdgeSync.Polly/actions/workflows/ci.yml/badge.svg)](https://github.com/rambudithe/EdgeSync.Polly/actions/workflows/ci.yml)

EdgeSync.Polly adds MQTT reconnect and IoT circuit-breaker strategies to Polly v8 for .NET 8. Your application supplies the MQTT client and the operation to execute.

## Install

```sh
dotnet add package EdgeSync.Polly
```

The NuGet package and assembly are named **EdgeSync.Polly**. Version 1.0.0 exposes its extension methods and options in the **Polly.IoT** namespace.

## Try a reconnect locally

With Git and the .NET 8 SDK, run the example from a fresh checkout.

```sh
git clone https://github.com/rambudithe/EdgeSync.Polly.git
cd EdgeSync.Polly
dotnet run --project samples/ReconnectTrace/ReconnectTrace.csproj
```

The sample restores EdgeSync.Polly 1.0.0 from NuGet. Its local connection operation fails twice and succeeds on the third invocation. It checks that the retry callback received indices 0 and 1. No MQTT broker or credentials are required.

[Read the sample source](https://github.com/rambudithe/EdgeSync.Polly/tree/main/samples/ReconnectTrace).

To see what happens to readings collected during an outage, try the [EdgeSync.Buffer offline replay example](https://github.com/rambudithe/EdgeSyncBuffer/tree/main/samples/TenEventReplay).

## Configure a pipeline

```csharp
using Polly;
using Polly.IoT;

var pipeline = new ResiliencePipelineBuilder()
    .AddMqttReconnect(new MqttReconnectOptions
    {
        DeviceCount = 50,
        MaxAttempts = 2,
        OnReconnectAttempt = index =>
        {
            Console.WriteLine($"Scheduling retry {index + 1}");
            return ValueTask.CompletedTask;
        }
    })
    .Build();
```

Pass a cancellable connection operation to `pipeline.ExecuteAsync`. Two retries allow up to three operation invocations including the initial attempt. In 1.0.0 the delay generator reads settings from the execution context before the retry callback stores the configured options, so the first retry on a fresh context uses default delay settings. Fleet-size tuning affects subsequent delays. This strategy handles exceptions broadly; check which broker errors are appropriate to retry in your application.

## Circuit breaking and buffering

Use `AddIoTCircuitBreaker` to observe circuit transitions. When the circuit opens, the strategy classifies the triggering exception and can invoke `OnConnectivityFailure`, `OnBrokerFailure`, or `OnBrokerRejection`. Supply a `FailureClassifier` if your client exposes structured error information. Classification routes notifications when the circuit opens. The retry predicate is configured separately by the strategy.

`AddIoTResilience` places the breaker outside the retry strategy. The breaker observes the final outcome of each pipeline execution. Applications that need offline telemetry storage can use [EdgeSync.Buffer](https://www.nuget.org/packages/EdgeSync.Buffer/) and connect its offline and recovery operations to their own connectivity policy.

[NuGet package](https://www.nuget.org/packages/EdgeSync.Polly) · [Polly](https://github.com/App-vNext/Polly) · [MIT license](https://github.com/rambudithe/EdgeSync.Polly/blob/main/LICENSE)
