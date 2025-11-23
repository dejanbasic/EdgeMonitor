using EdgeMonitor.Application.DTOs;
using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Domain.Repositories;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace EdgeMonitor.Application.Queries;

public record GetDeviceByIdQuery : IRequest<DeviceDto?>
{
    public string DeviceId { get; init; } = null!;
}

public class GetDeviceByIdQueryValidator : AbstractValidator<GetDeviceByIdQuery>
{
    public GetDeviceByIdQueryValidator()
    {
        RuleFor(x => x.DeviceId).NotEmpty().MaximumLength(50);
    }
}

public class GetDeviceByIdQueryHandler : IRequestHandler<GetDeviceByIdQuery, DeviceDto?>
{
    private readonly IDeviceRepository _deviceRepository;
    private readonly ILogger<GetDeviceByIdQueryHandler> _logger;

    public GetDeviceByIdQueryHandler(
        IDeviceRepository deviceRepository,
        ILogger<GetDeviceByIdQueryHandler> logger)
    {
        _deviceRepository = deviceRepository;
        _logger = logger;
    }

    public async Task<DeviceDto?> Handle(
        GetDeviceByIdQuery request,
        CancellationToken cancellationToken)
    {
        var device = await _deviceRepository.GetByIdAsync(request.DeviceId, cancellationToken);

        if (device == null)
        {
            _logger.LogWarning("Device {DeviceId} not found", request.DeviceId);
            return null;
        }

        _logger.LogInformation("Retrieved device {DeviceId}", device.Id);

        return MapToDto(device);
    }

    private static DeviceDto MapToDto(Device device)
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
