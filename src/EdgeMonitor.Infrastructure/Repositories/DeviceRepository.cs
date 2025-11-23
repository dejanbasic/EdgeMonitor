using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Domain.Repositories;
using EdgeMonitor.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EdgeMonitor.Infrastructure.Repositories;

public class DeviceRepository : IDeviceRepository
{
    private readonly ApplicationDbContext _context;

    public DeviceRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Device?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        return await _context.Devices
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
    }

    public async Task<bool> ExistsAsync(string id, CancellationToken cancellationToken = default)
    {
        return await _context.Devices
            .AnyAsync(d => d.Id == id, cancellationToken);
    }

    public async Task<List<Device>> GetAllAsync(
        int skip,
        int take,
        DeviceStatus? status = null,
        DeviceType? type = null,
        string? searchTerm = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Devices.AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(d => d.Status == status.Value);
        }

        if (type.HasValue)
        {
            query = query.Where(d => d.Type == type.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var search = searchTerm.ToLowerInvariant();
            query = query.Where(d =>
                d.Name.ToLower().Contains(search) ||
                d.Location.ToLower().Contains(search) ||
                d.Id.ToLower().Contains(search));
        }

        return await query
            .OrderBy(d => d.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<Device> UpdateAsync(Device device, CancellationToken cancellationToken = default)
    {
        _context.Devices.Update(device);
        await _context.SaveChangesAsync(cancellationToken);
        return device;
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
