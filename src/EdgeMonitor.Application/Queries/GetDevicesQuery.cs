using EdgeMonitor.Application.DTOs;
using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Domain.Repositories;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace EdgeMonitor.Application.Queries;

public record GetDevicesQuery : IRequest<DeviceListResult>
{
    public int Top { get; init; } = 20;
    public string? After { get; init; }
    public DeviceStatus? Status { get; init; }
    public DeviceType? Type { get; init; }
    public string? SearchTerm { get; init; }
}

public class GetDevicesQueryValidator : AbstractValidator<GetDevicesQuery>
{
    public GetDevicesQueryValidator()
    {
        RuleFor(x => x.Top).InclusiveBetween(1, 100);
        RuleFor(x => x.SearchTerm).MaximumLength(200).When(x => x.SearchTerm != null);
    }
}

public class GetDevicesQueryHandler : IRequestHandler<GetDevicesQuery, DeviceListResult>
{
    private readonly IDeviceRepository _deviceRepository;
    private readonly ILogger<GetDevicesQueryHandler> _logger;

    public GetDevicesQueryHandler(
        IDeviceRepository deviceRepository,
        ILogger<GetDevicesQueryHandler> logger)
    {
        _deviceRepository = deviceRepository;
        _logger = logger;
    }

    public async Task<DeviceListResult> Handle(
        GetDevicesQuery request,
        CancellationToken cancellationToken)
    {
        // Calculate skip based on After parameter
        int skip = 0;
        if (!string.IsNullOrEmpty(request.After))
        {
            // In a real implementation, you'd maintain pagination state
            // For now, we'll just skip basic pagination logic
            skip = 0; // Simplified for this implementation
        }

        // Take one extra to determine if there are more results
        var devices = await _deviceRepository.GetAllAsync(
            skip,
            request.Top + 1,
            request.Status,
            request.Type,
            request.SearchTerm,
            cancellationToken);

        var hasMore = devices.Count > request.Top;
        var result = devices.Take(request.Top).ToList();

        _logger.LogInformation(
            "Retrieved {Count} devices (HasMore: {HasMore})",
            result.Count, hasMore);

        return new DeviceListResult
        {
            Devices = result.Select(MapToDto).ToList(),
            TotalCount = result.Count, // Simplified - would need separate count query
            ContinuationToken = hasMore ? result.Last().Id : null
        };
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
