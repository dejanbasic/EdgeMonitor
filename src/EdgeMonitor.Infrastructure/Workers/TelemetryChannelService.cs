using EdgeMonitor.SignalR.Models;
using Microsoft.Extensions.Logging;
using System.Threading.Channels;

namespace EdgeMonitor.Infrastructure.Workers;

public interface ITelemetryChannelService
{
    ValueTask<bool> EnqueueAsync(string deviceId, TelemetryData telemetry, CancellationToken cancellationToken = default);
    ChannelReader<(string DeviceId, TelemetryData Telemetry)> Reader { get; }
    int QueuedCount { get; }
}

public class TelemetryChannelService : ITelemetryChannelService
{
    private readonly Channel<(string DeviceId, TelemetryData Telemetry)> _channel;
    private readonly ILogger<TelemetryChannelService> _logger;

    public TelemetryChannelService(ILogger<TelemetryChannelService> logger)
    {
        _logger = logger;
        
        // Create unbounded channel for high-throughput telemetry
        // In production, consider bounded with DropWrite or DropOldest
        var options = new UnboundedChannelOptions
        {
            SingleReader = false,
            SingleWriter = false
        };

        _channel = Channel.CreateUnbounded<(string, TelemetryData)>(options);
    }

    public ChannelReader<(string DeviceId, TelemetryData Telemetry)> Reader => _channel.Reader;

    public int QueuedCount => _channel.Reader.Count;

    public async ValueTask<bool> EnqueueAsync(
        string deviceId,
        TelemetryData telemetry,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _channel.Writer.WriteAsync((deviceId, telemetry), cancellationToken);
            
            _logger.LogDebug(
                "Telemetry {MetricName} enqueued for device {DeviceId}",
                telemetry.MetricName, deviceId);
            
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Error enqueueing telemetry {MetricName} for device {DeviceId}",
                telemetry.MetricName, deviceId);
            return false;
        }
    }
}
