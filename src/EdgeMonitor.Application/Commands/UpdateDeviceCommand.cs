using EdgeMonitor.Application.DTOs;
using EdgeMonitor.Domain.Repositories;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace EdgeMonitor.Application.Commands;

public record UpdateDeviceCommand : IRequest<DeviceDto>
{
    public string DeviceId { get; init; } = null!;
    public string? Location { get; init; }
    public string? Firmware { get; init; }
    public string? Status { get; init; }
    public string ETag { get; init; } = null!;
}

public class UpdateDeviceCommandValidator : AbstractValidator<UpdateDeviceCommand>
{
    public UpdateDeviceCommandValidator()
    {
        RuleFor(x => x.DeviceId).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Location).MaximumLength(200).When(x => x.Location != null);
        RuleFor(x => x.Firmware).MaximumLength(50).When(x => x.Firmware != null);
        RuleFor(x => x.ETag).NotEmpty();
    }
}

public class UpdateDeviceCommandHandler : IRequestHandler<UpdateDeviceCommand, DeviceDto>
{
    private readonly IDeviceRepository _deviceRepository;
    private readonly ILogger<UpdateDeviceCommandHandler> _logger;

    public UpdateDeviceCommandHandler(
        IDeviceRepository deviceRepository,
        ILogger<UpdateDeviceCommandHandler> logger)
    {
        _deviceRepository = deviceRepository;
        _logger = logger;
    }

    public async Task<DeviceDto> Handle(
        UpdateDeviceCommand request,
        CancellationToken cancellationToken)
    {
        var device = await _deviceRepository.GetByIdAsync(request.DeviceId, cancellationToken);

        if (device == null)
        {
            throw new InvalidOperationException($"Device {request.DeviceId} not found");
        }

        // Verify ETag matches (optimistic concurrency)
        // "*" is a wildcard that bypasses ETag check (useful for testing)
        if (request.ETag != "*")
        {
            var currentETag = Convert.ToBase64String(device.RowVersion);
            if (currentETag != request.ETag)
            {
                throw new InvalidOperationException("Device has been modified by another user. Please refresh and try again.");
            }
        }

        // Apply updates
        if (request.Location != null)
        {
            device.Location = request.Location;
        }

        if (request.Firmware != null)
        {
            device.Firmware = request.Firmware;
        }

        if (request.Status != null && Enum.TryParse<Domain.Entities.DeviceStatus>(request.Status, out var status))
        {
            device.Status = status;
        }

        await _deviceRepository.UpdateAsync(device, cancellationToken);

        _logger.LogInformation("Device {DeviceId} updated", device.Id);

        return MapToDto(device);
    }

    private static DeviceDto MapToDto(Domain.Entities.Device device)
    {
        return new DeviceDto
        {
            Id = device.Id,
            Name = device.Name,
            Type = device.Type.ToString(),
            Protocol = device.Protocol.ToString(),
            Capabilities = device.Capabilities,
            Status = device.Status.ToString(),
            LastSeenUtc = device.LastSeenUtc,
            Firmware = device.Firmware,
            Location = device.Location,
            ETag = Convert.ToBase64String(device.RowVersion)
        };
    }
}
