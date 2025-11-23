using EdgeMonitor.Domain.Entities;

namespace EdgeMonitor.Domain.Interfaces;

/// <summary>
/// Abstraction for device protocol adapters.
/// Implementations handle specific protocols like Extron SIS, Avocor serial commands, etc.
/// </summary>
public interface IDeviceProtocolAdapter
{
    /// <summary>
    /// Establishes connection to the device.
    /// For TCP-based protocols: opens socket and performs handshake.
    /// For HTTP-based protocols: validates endpoint reachability.
    /// For SignalR-based protocols: initiates WebSocket connection.
    /// </summary>
    Task ConnectAsync(Device device, CancellationToken token);
    
    /// <summary>
    /// Sends a command to the device and waits for response.
    /// Must be idempotent - duplicate commands with same IdempotencyKey should return cached result.
    /// </summary>
    Task<CommandResult> SendCommandAsync(Device device, Command command, CancellationToken token);
    
    /// <summary>
    /// Streams telemetry data from the device.
    /// Implementation should yield telemetry as it arrives.
    /// For polling-based protocols, yield at regular intervals.
    /// </summary>
    IAsyncEnumerable<Telemetry> StreamTelemetryAsync(Device device, CancellationToken token);
    
    /// <summary>
    /// Closes connection and releases resources.
    /// </summary>
    Task DisconnectAsync(Device device);
}

public record CommandResult
{
    public bool Success { get; init; }
    public string? Result { get; init; }
    public string? ErrorMessage { get; init; }
    public TimeSpan Latency { get; init; }
    public string CorrelationId { get; init; } = null!;
}

public record Telemetry
{
    public string DeviceId { get; init; } = null!;
    public DateTime TimestampUtc { get; init; }
    public string MetricName { get; init; } = null!;
    public double Value { get; init; }
    public string? Unit { get; init; }
    public Dictionary<string, object>? AdditionalData { get; init; }
}
