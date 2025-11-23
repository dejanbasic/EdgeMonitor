using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Infrastructure.Chaos;
using EdgeMonitor.Infrastructure.Data;
using EdgeMonitor.Infrastructure.Resilience;
using EdgeMonitor.SignalR.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EdgeMonitor.Infrastructure.Workers;

public class CommandProcessingWorker : BackgroundService
{
    private readonly ICommandChannelService _commandChannel;
    private readonly IServiceProvider _serviceProvider;
    private readonly CircuitBreakerFactory _circuitBreakerFactory;
    private readonly IChaosMonkey _chaosMonkey;
    private readonly ILogger<CommandProcessingWorker> _logger;
    private readonly int _workerCount;

    public CommandProcessingWorker(
        ICommandChannelService commandChannel,
        IServiceProvider serviceProvider,
        CircuitBreakerFactory circuitBreakerFactory,
        IChaosMonkey chaosMonkey,
        ILogger<CommandProcessingWorker> logger)
    {
        _commandChannel = commandChannel;
        _serviceProvider = serviceProvider;
        _circuitBreakerFactory = circuitBreakerFactory;
        _chaosMonkey = chaosMonkey;
        _logger = logger;
        _workerCount = Environment.ProcessorCount; // Scale based on CPU cores
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "CommandProcessingWorker starting with {WorkerCount} workers",
            _workerCount);

        var workers = Enumerable.Range(0, _workerCount)
            .Select(i => ProcessCommandsAsync(i, stoppingToken))
            .ToArray();

        await Task.WhenAll(workers);
        
        _logger.LogInformation("CommandProcessingWorker stopped");
    }

    private async Task ProcessCommandsAsync(int workerId, CancellationToken token)
    {
        _logger.LogInformation("Worker {WorkerId} started", workerId);

        try
        {
            await foreach (var command in _commandChannel.Reader.ReadAllAsync(token))
            {
                await ProcessCommandAsync(workerId, command, token);
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Worker {WorkerId} cancelled", workerId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Worker {WorkerId} encountered fatal error", workerId);
        }

        _logger.LogInformation("Worker {WorkerId} stopped", workerId);
    }

    private async Task ProcessCommandAsync(int workerId, Command command, CancellationToken token)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var hubContext = scope.ServiceProvider.GetRequiredService<IHubContext<DeviceHub>>();

        var circuitBreaker = _circuitBreakerFactory.GetOrCreate(command.DeviceId);

        // Chaos: Maybe inject latency
        await _chaosMonkey.MaybeInjectLatencyAsync(token);

        // Chaos: Maybe drop message
        if (_chaosMonkey.ShouldDropMessage())
        {
            _logger.LogWarning(
                "🐒 Worker {WorkerId} DROPPED command {CommandId} for device {DeviceId} (chaos mode)",
                workerId, command.Id, command.DeviceId);
            return;
        }

        _logger.LogInformation(
            "Worker {WorkerId} processing command {CommandId} for device {DeviceId}",
            workerId, command.Id, command.DeviceId);

        try
        {
            // Check if device is connected
            if (!DeviceHub.IsDeviceConnected(command.DeviceId))
            {
                _logger.LogWarning(
                    "Device {DeviceId} is not connected. Command {CommandId} will be marked as failed.",
                    command.DeviceId, command.Id);
                
                command.Status = CommandStatus.Failed;
                command.ErrorMessage = "Device is not connected";
                await context.SaveChangesAsync(token);
                return;
            }

            // Execute with circuit breaker
            await circuitBreaker.ExecuteAsync(async () =>
            {
                // Route command via SignalR to device
                await hubContext.Clients.Group(command.DeviceId)
                    .SendAsync("ExecuteCommand", command, token);

                // Update command status to InProgress
                command.Status = CommandStatus.InProgress;
                await context.SaveChangesAsync(token);

                _logger.LogInformation(
                    "Command {CommandId} sent to device {DeviceId} via SignalR",
                    command.Id, command.DeviceId);

                return Task.CompletedTask;
            }, token);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Circuit breaker is open"))
        {
            _logger.LogWarning(
                "Circuit breaker open for device {DeviceId}. Command {CommandId} will be retried.",
                command.DeviceId, command.Id);

            command.RetryCount++;
            
            if (command.RetryCount >= 3)
            {
                command.Status = CommandStatus.Failed;
                command.ErrorMessage = "Maximum retry attempts reached. Circuit breaker open.";
                _logger.LogError(
                    "Command {CommandId} failed after {RetryCount} retries",
                    command.Id, command.RetryCount);
            }
            else
            {
                command.Status = CommandStatus.Pending; // Will be requeued
                _logger.LogInformation(
                    "Command {CommandId} will be retried (attempt {RetryCount})",
                    command.Id, command.RetryCount);
            }

            await context.SaveChangesAsync(token);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Command {CommandId} failed for device {DeviceId}: {Error}",
                command.Id, command.DeviceId, ex.Message);

            command.Status = CommandStatus.Failed;
            command.ErrorMessage = ex.Message;
            command.RetryCount++;
            
            await context.SaveChangesAsync(token);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("CommandProcessingWorker stopping...");
        await base.StopAsync(cancellationToken);
    }
}
