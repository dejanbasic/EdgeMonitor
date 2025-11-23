using EdgeMonitor.Domain.Entities;
using EdgeMonitor.SignalR.Models;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;

namespace EdgeMonitor.SignalR;

public class EdgeAgentSimulator
{
    private readonly string _deviceId;
    private readonly Device _device;
    private readonly HubConnection _connection;
    private readonly ILogger<EdgeAgentSimulator> _logger;
    private readonly Random _random = new();
    private CancellationTokenSource? _cts;

    public EdgeAgentSimulator(
        Device device,
        string serverUrl,
        string apiKey,
        ILogger<EdgeAgentSimulator> logger)
    {
        _device = device;
        _deviceId = device.Id;
        _logger = logger;

        _connection = new HubConnectionBuilder()
            .WithUrl($"{serverUrl}/devicehub", options =>
            {
                options.Headers.Add("X-Device-Id", _deviceId);
                options.Headers.Add("X-Api-Key", apiKey);
            })
            .WithAutomaticReconnect(new ExponentialBackoffRetryPolicy())
            .Build();

        RegisterHandlers();
    }

    private void RegisterHandlers()
    {
        _connection.On<Command>("ExecuteCommand", async (command) =>
        {
            _logger.LogInformation(
                "[{DeviceId}] Received command: {CommandName} (ID: {CommandId})",
                _deviceId, command.CommandName, command.Id);

            var startTime = DateTime.UtcNow;

            // Simulate command execution with random delay
            await Task.Delay(_random.Next(50, 300));

            // Simulate 10% failure rate
            var success = _random.NextDouble() > 0.1;

            var result = new CommandExecutionResult
            {
                CommandId = command.Id,
                Success = success,
                Result = success
                    ? $"Command '{command.CommandName}' executed successfully on device {_deviceId}"
                    : $"Command '{command.CommandName}' failed: Simulated error",
                ErrorMessage = success ? null : "Simulated random failure",
                Latency = DateTime.UtcNow - startTime,
                CorrelationId = command.CorrelationId,
                CompletedAtUtc = DateTime.UtcNow
            };

            _logger.LogInformation(
                "[{DeviceId}] Command {CommandId} completed. Success: {Success}, Latency: {Latency}ms",
                _deviceId, command.Id, result.Success, result.Latency.TotalMilliseconds);

            try
            {
                await _connection.InvokeAsync("CommandCompleted", command.Id, result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[{DeviceId}] Failed to send command completion", _deviceId);
            }
        });

        _connection.Reconnecting += error =>
        {
            _logger.LogWarning("[{DeviceId}] Connection lost. Reconnecting... Error: {Error}",
                _deviceId, error?.Message);
            return Task.CompletedTask;
        };

        _connection.Reconnected += connectionId =>
        {
            _logger.LogInformation("[{DeviceId}] Reconnected successfully. ConnectionId: {ConnectionId}",
                _deviceId, connectionId);
            return Task.CompletedTask;
        };

        _connection.Closed += error =>
        {
            if (error != null)
            {
                _logger.LogError("[{DeviceId}] Connection closed with error: {Error}",
                    _deviceId, error.Message);
            }
            else
            {
                _logger.LogInformation("[{DeviceId}] Connection closed gracefully", _deviceId);
            }
            return Task.CompletedTask;
        };
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        try
        {
            await _connection.StartAsync(_cts.Token);
            _logger.LogInformation(
                "[{DeviceId}] Edge agent connected. Name: {DeviceName}, Type: {DeviceType}",
                _deviceId, _device.Name, _device.Type);

            // Start background tasks
            _ = Task.Run(() => HeartbeatLoopAsync(_cts.Token), _cts.Token);
            _ = Task.Run(() => TelemetryLoopAsync(_cts.Token), _cts.Token);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[{DeviceId}] Failed to start edge agent", _deviceId);
            throw;
        }
    }

    public async Task StopAsync()
    {
        _logger.LogInformation("[{DeviceId}] Stopping edge agent...", _deviceId);

        _cts?.Cancel();

        if (_connection.State == HubConnectionState.Connected)
        {
            await _connection.StopAsync();
        }

        await _connection.DisposeAsync();
        _logger.LogInformation("[{DeviceId}] Edge agent stopped", _deviceId);
    }

    private async Task HeartbeatLoopAsync(CancellationToken token)
    {
        _logger.LogDebug("[{DeviceId}] Heartbeat loop started", _deviceId);

        while (!token.IsCancellationRequested)
        {
            try
            {
                if (_connection.State == HubConnectionState.Connected)
                {
                    await _connection.InvokeAsync("Heartbeat", _deviceId, token);
                    _logger.LogTrace("[{DeviceId}] Heartbeat sent", _deviceId);
                }

                await Task.Delay(TimeSpan.FromSeconds(5), token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[{DeviceId}] Heartbeat failed", _deviceId);
                await Task.Delay(TimeSpan.FromSeconds(2), token);
            }
        }

        _logger.LogDebug("[{DeviceId}] Heartbeat loop stopped", _deviceId);
    }

    private async Task TelemetryLoopAsync(CancellationToken token)
    {
        _logger.LogDebug("[{DeviceId}] Telemetry loop started", _deviceId);

        while (!token.IsCancellationRequested)
        {
            try
            {
                if (_connection.State == HubConnectionState.Connected)
                {
                    var telemetry = GenerateTelemetry();
                    await _connection.InvokeAsync("StreamTelemetry", _deviceId, telemetry, token);

                    _logger.LogDebug(
                        "[{DeviceId}] Telemetry sent: {MetricName} = {Value} {Unit}",
                        _deviceId, telemetry.MetricName, telemetry.Value, telemetry.Unit);
                }

                // Random interval between 1-4 seconds
                var delay = TimeSpan.FromSeconds(_random.Next(1, 5));
                await Task.Delay(delay, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[{DeviceId}] Telemetry streaming failed", _deviceId);
                await Task.Delay(TimeSpan.FromSeconds(2), token);
            }
        }

        _logger.LogDebug("[{DeviceId}] Telemetry loop stopped", _deviceId);
    }

    private TelemetryData GenerateTelemetry()
    {
        // Generate device-type-specific telemetry
        var metricName = _device.Type switch
        {
            DeviceType.Display => _random.Next(3) switch
            {
                0 => "Brightness",
                1 => "Temperature",
                _ => "PowerConsumption"
            },
            DeviceType.Codec => _random.Next(3) switch
            {
                0 => "Bitrate",
                1 => "PacketLoss",
                _ => "Latency"
            },
            DeviceType.Switcher => _random.Next(3) switch
            {
                0 => "ActiveInputs",
                1 => "Temperature",
                _ => "NetworkThroughput"
            },
            DeviceType.Sensor => _random.Next(3) switch
            {
                0 => "Temperature",
                1 => "Humidity",
                _ => "LightLevel"
            },
            _ => "Generic"
        };

        var (value, unit) = metricName switch
        {
            "Temperature" => (20 + _random.NextDouble() * 15, "°C"),
            "Brightness" => (_random.NextDouble() * 100, "%"),
            "PowerConsumption" => (50 + _random.NextDouble() * 200, "W"),
            "Bitrate" => (1000 + _random.NextDouble() * 5000, "kbps"),
            "PacketLoss" => (_random.NextDouble() * 2, "%"),
            "Latency" => (10 + _random.NextDouble() * 50, "ms"),
            "ActiveInputs" => (_random.Next(1, 9), "count"),
            "NetworkThroughput" => (100 + _random.NextDouble() * 900, "Mbps"),
            "Humidity" => (30 + _random.NextDouble() * 40, "%"),
            "LightLevel" => (_random.NextDouble() * 1000, "lux"),
            _ => (_random.NextDouble() * 100, "units")
        };

        return new TelemetryData
        {
            MetricName = metricName,
            Value = Math.Round(value, 2),
            Unit = unit,
            TimestampUtc = DateTime.UtcNow,
            AdditionalData = new Dictionary<string, string>
            {
                ["DeviceType"] = _device.Type.ToString(),
                ["Location"] = _device.Location,
                ["Firmware"] = _device.Firmware
            }
        };
    }

    public bool IsConnected => _connection.State == HubConnectionState.Connected;

    public HubConnectionState ConnectionState => _connection.State;
}

// Custom retry policy with exponential backoff and jitter
public class ExponentialBackoffRetryPolicy : IRetryPolicy
{
    private readonly TimeSpan[] _delays = new[]
    {
        TimeSpan.Zero,              // First retry immediately
        TimeSpan.FromSeconds(2),    // 2s
        TimeSpan.FromSeconds(10),   // 10s
        TimeSpan.FromSeconds(30),   // 30s
        TimeSpan.FromMinutes(1)     // 1m (max)
    };

    public TimeSpan? NextRetryDelay(RetryContext retryContext)
    {
        if (retryContext.PreviousRetryCount >= 10)
        {
            // Stop retrying after 10 attempts
            return null;
        }

        var index = Math.Min(retryContext.PreviousRetryCount, _delays.Length - 1);
        var baseDelay = _delays[index];

        // Add jitter: ±25% randomization
        var jitterMs = (int)(baseDelay.TotalMilliseconds * 0.25);
        var jitter = TimeSpan.FromMilliseconds(Random.Shared.Next(-jitterMs, jitterMs));

        return baseDelay + jitter;
    }
}
