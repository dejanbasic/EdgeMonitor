using EdgeMonitor.Application.DTOs;
using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Domain.Repositories;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace EdgeMonitor.Application.Queries;

public record GetCommandByIdQuery : IRequest<CommandResult?>
{
    public Guid CommandId { get; init; }
}

public class GetCommandByIdQueryValidator : AbstractValidator<GetCommandByIdQuery>
{
    public GetCommandByIdQueryValidator()
    {
        RuleFor(x => x.CommandId).NotEmpty();
    }
}

public class GetCommandByIdQueryHandler : IRequestHandler<GetCommandByIdQuery, CommandResult?>
{
    private readonly ICommandRepository _commandRepository;
    private readonly ILogger<GetCommandByIdQueryHandler> _logger;

    public GetCommandByIdQueryHandler(
        ICommandRepository commandRepository,
        ILogger<GetCommandByIdQueryHandler> logger)
    {
        _commandRepository = commandRepository;
        _logger = logger;
    }

    public async Task<CommandResult?> Handle(
        GetCommandByIdQuery request,
        CancellationToken cancellationToken)
    {
        var command = await _commandRepository.GetByIdAsync(request.CommandId, cancellationToken);

        if (command == null)
        {
            _logger.LogWarning("Command {CommandId} not found", request.CommandId);
            return null;
        }

        _logger.LogDebug("Retrieved command {CommandId}", command.Id);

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
