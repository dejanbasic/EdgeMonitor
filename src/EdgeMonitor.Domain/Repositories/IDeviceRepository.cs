using EdgeMonitor.Domain.Entities;

namespace EdgeMonitor.Domain.Repositories;

public interface IDeviceRepository
{
    Task<Device?> GetByIdAsync(string id, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(string id, CancellationToken cancellationToken = default);
    Task<List<Device>> GetAllAsync(
        int skip,
        int take,
        DeviceStatus? status = null,
        DeviceType? type = null,
        string? searchTerm = null,
        CancellationToken cancellationToken = default);
    Task<Device> UpdateAsync(Device device, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
