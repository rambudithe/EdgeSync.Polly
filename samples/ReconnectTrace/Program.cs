using Polly;
using Polly.IoT;

int attempts = 0;
var retries = new List<int>();
var pipeline = new ResiliencePipelineBuilder()
    .AddMqttReconnect(new MqttReconnectOptions
    {
        DeviceCount = 50,
        MaxAttempts = 2,
        OnReconnectAttempt = index =>
        {
            retries.Add(index);
            Console.WriteLine($"Retry callback {index}");
            return ValueTask.CompletedTask;
        }
    }).Build();

await pipeline.ExecuteAsync(_ =>
{
    attempts++;
    Console.WriteLine($"Connection attempt {attempts}");
    if (attempts < 3)
        throw new IOException("Simulated temporary disconnect.");
    return ValueTask.CompletedTask;
});

if (attempts != 3 || !retries.SequenceEqual(new[] { 0, 1 }))
    throw new InvalidOperationException("Unexpected reconnect trace.");
Console.WriteLine("PASS: connection recovered on attempt 3 after two retry callbacks.");
