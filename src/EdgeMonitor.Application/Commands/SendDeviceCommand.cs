using EdgeMonitor.Application.DTOs;
using EdgeMonitor.Application.Interfaces;
using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Domain.Repositories;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace EdgeMonitor.Application.Commands;

public record SendDeviceCommandRequest : IRequest<CommandResult>
{
    public string DeviceId { get; init; } = null!;
    public string IdempotencyKey { get; init; } = Guid.NewGuid().ToString();
    public string CommandName { get; init; } = null!;
    public string? Parameters { get; init; }
}

public class SendDeviceCommandValidator : AbstractValidator<SendDeviceCommandRequest>
{
    public SendDeviceCommandValidator()
    {
        RuleFor(x => x.DeviceId).NotEmpty().MaximumLength(50);
        RuleFor(x => x.CommandName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.IdempotencyKey).NotEmpty().MaximumLength(100);
    }
}

public class SendDeviceCommandHandler : IRequestHandler<SendDeviceCommandRequest, CommandResult>
{
    private readonly ICommandRepository _commandRepository;
    private readonly IDeviceRepository _deviceRepository;
    private readonly ICommandQueue _commandQueue;
    private readonly ILogger<SendDeviceCommandHandler> _logger;

    public SendDeviceCommandHandler(
        ICommandRepository commandRepository,
        IDeviceRepository deviceRepository,
        ICommandQueue commandQueue,
        ILogger<SendDeviceCommandHandler> logger)
    {
        _commandRepository = commandRepository;
        _deviceRepository = deviceRepository;
        _commandQueue = commandQueue;
        _logger = logger;
    }

    public async Task<CommandResult> Handle(
        SendDeviceCommandRequest request,
        CancellationToken cancellationToken)
    {
        // Check idempotency
        var existing = await _commandRepository.GetByIdempotencyKeyAsync(
            request.DeviceId,
            request.IdempotencyKey,
            cancellationToken);

        if (existing != null)
        {
            _logger.LogInformation(
                "Returning cached result for idempotent command {IdempotencyKey}",
                request.IdempotencyKey);
            return MapToResult(existing);
        }

        // Verify device exists
        var deviceExists = await _deviceRepository.ExistsAsync(request.DeviceId, cancellationToken);

        if (!deviceExists)
        {
            throw new InvalidOperationException($"Device {request.DeviceId} not found");
        }

        // Create new command
        var command = new Command
        {
            Id = Guid.NewGuid(),
            DeviceId = request.DeviceId,
            IdempotencyKey = request.IdempotencyKey,
            CommandName = request.CommandName,
            Parameters = request.Parameters,
            Status = CommandStatus.Pending,
            CreatedAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.NewGuid().ToString(),
            RetryCount = 0
        };

        await _commandRepository.AddAsync(command, cancellationToken);

        _logger.LogInformation(
            "Command {CommandId} created for device {DeviceId}",
            command.Id, command.DeviceId);

        // Enqueue to channel for processing
        var enqueued = await _commandQueue.EnqueueAsync(command, cancellationToken);
        
        if (!enqueued)
        {
            _logger.LogWarning(
                "Failed to enqueue command {CommandId} - command queue may be full",
                command.Id);
            throw new InvalidOperationException("Command queue is full. Please retry later.");
        }

        return MapToResult(command);
    }

    private static CommandResult MapToResult(Command command)
    {
        return new CommandResult
        {
            CommandId = command.Id,
            DeviceId = command.DeviceId,
            CommandName = command.CommandName,
            Status = command.Status.ToString(),
            Result = command.Result,
            ErrorMessage = command.ErrorMessage,
            CreatedAtUtc = command.CreatedAtUtc,
            CompletedAtUtc = command.CompletedAtUtc,
            CorrelationId = command.CorrelationId ?? string.Empty,
            RetryCount = command.RetryCount
        };
    }
}
