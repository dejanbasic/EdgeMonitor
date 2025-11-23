using EdgeMonitor.Application.Interfaces;
using EdgeMonitor.Domain.Entities;
using Microsoft.Extensions.Logging;
using System.Threading.Channels;

namespace EdgeMonitor.Infrastructure.Workers;

public interface ICommandChannelService : ICommandQueue
{
    ChannelReader<Command> Reader { get; }
    int QueuedCount { get; }
}

public class CommandChannelService : ICommandChannelService
{
    private readonly Channel<Command> _channel;
    private readonly ILogger<CommandChannelService> _logger;

    public CommandChannelService(ILogger<CommandChannelService> logger)
    {
        _logger = logger;
        
        // Create bounded channel with capacity limits
        var options = new BoundedChannelOptions(100)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false,
            SingleWriter = false
        };

        _channel = Channel.CreateBounded<Command>(options);
    }

    public ChannelReader<Command> Reader => _channel.Reader;

    public int QueuedCount => _channel.Reader.Count;

    public async ValueTask<bool> EnqueueAsync(Command command, CancellationToken cancellationToken = default)
    {
        try
        {
            // Try to write with timeout to prevent indefinite blocking
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(5));

            await _channel.Writer.WriteAsync(command, cts.Token);
            
            _logger.LogInformation(
                "Command {CommandId} enqueued for device {DeviceId}. Queue depth: {QueueDepth}",
                command.Id, command.DeviceId, _channel.Reader.Count);
            
            return true;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning(
                "Failed to enqueue command {CommandId} - queue full or timeout",
                command.Id);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error enqueueing command {CommandId}", command.Id);
            return false;
        }
    }
}
