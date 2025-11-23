using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Infrastructure.Chaos;
using EdgeMonitor.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace EdgeMonitor.Infrastructure.Workers;

public class TelemetryIngestionWorker : BackgroundService
{
    private readonly ITelemetryChannelService _telemetryChannel;
    private readonly IServiceProvider _serviceProvider;
    private readonly IChaosMonkey _chaosMonkey;
    private readonly ILogger<TelemetryIngestionWorker> _logger;
    private readonly int _batchSize;
    private readonly TimeSpan _batchInterval;

    public TelemetryIngestionWorker(
        ITelemetryChannelService telemetryChannel,
        IServiceProvider serviceProvider,
        IChaosMonkey chaosMonkey,
        ILogger<TelemetryIngestionWorker> logger)
    {
        _telemetryChannel = telemetryChannel;
        _serviceProvider = serviceProvider;
        _chaosMonkey = chaosMonkey;
        _logger = logger;
        _batchSize = 50; // Batch size for database writes
        _batchInterval = TimeSpan.FromSeconds(5); // Max wait time before writing partial batch
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("TelemetryIngestionWorker starting");

        try
        {
            await ProcessTelemetryBatchesAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("TelemetryIngestionWorker cancelled");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "TelemetryIngestionWorker encountered fatal error");
        }

        _logger.LogInformation("TelemetryIngestionWorker stopped");
    }

    private async Task ProcessTelemetryBatchesAsync(CancellationToken token)
    {
        var batch = new List<(string DeviceId, EdgeMonitor.SignalR.Models.TelemetryData Telemetry)>(_batchSize);
        
        using var batchTimer = new PeriodicTimer(_batchInterval);

        while (!token.IsCancellationRequested)
        {
            try
            {
                // Try to fill batch or timeout
                var hasMore = true;
                while (batch.Count < _batchSize && hasMore && !token.IsCancellationRequested)
                {
                    // Try to read with timeout
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    cts.CancelAfter(TimeSpan.FromSeconds(1));

                    try
                    {
                        var item = await _telemetryChannel.Reader.ReadAsync(cts.Token);
                        batch.Add(item);
                    }
                    catch (OperationCanceledException)
                    {
                        // Timeout or cancellation - process what we have
                        hasMore = false;
                    }
                }

                // Write batch if we have data
                if (batch.Count > 0)
                {
                    await WriteBatchAsync(batch, token);
                    batch.Clear();
                }
                else
                {
                    // No data, wait a bit before checking again
                    await Task.Delay(500, token);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing telemetry batch");
                batch.Clear(); // Clear batch on error to prevent reprocessing bad data
                await Task.Delay(1000, token); // Back off on error
            }
        }
    }

    private async Task WriteBatchAsync(
        List<(string DeviceId, EdgeMonitor.SignalR.Models.TelemetryData Telemetry)> batch,
        CancellationToken token)
    {
        // Chaos: Maybe inject latency before database write
        await _chaosMonkey.MaybeInjectLatencyAsync(token);

        // Chaos: Maybe drop the entire batch
        if (_chaosMonkey.ShouldDropMessage())
        {
            _logger.LogWarning(
                "🐒 DROPPED batch of {Count} telemetry entries (chaos mode)",
                batch.Count);
            return;
        }

        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        try
        {
            var entries = batch.Select(item => new TelemetryEntry
            {
                Id = Guid.NewGuid(),
                DeviceId = item.DeviceId,
                TimestampUtc = item.Telemetry.TimestampUtc,
                MetricName = item.Telemetry.MetricName,
                Value = item.Telemetry.Value,
                Unit = item.Telemetry.Unit,
                AdditionalData = item.Telemetry.AdditionalData != null
                    ? JsonSerializer.Serialize(item.Telemetry.AdditionalData)
                    : null
            }).ToList();

            context.TelemetryEntries.AddRange(entries);
            await context.SaveChangesAsync(token);

            _logger.LogInformation(
                "Successfully wrote batch of {Count} telemetry entries to database",
                batch.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to write batch of {Count} telemetry entries to database",
                batch.Count);
            throw;
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("TelemetryIngestionWorker stopping...");
        await base.StopAsync(cancellationToken);
    }
}
