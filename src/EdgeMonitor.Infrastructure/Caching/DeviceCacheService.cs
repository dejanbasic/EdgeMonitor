using EdgeMonitor.Domain.Entities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace EdgeMonitor.Infrastructure.Caching;

public interface IDeviceCacheService
{
    Task<Device?> GetDeviceAsync(string deviceId);
    Task SetDeviceAsync(Device device, TimeSpan? expiration = null);
    Task RemoveDeviceAsync(string deviceId);
    Task<List<Device>> GetAllDevicesAsync();
    Task SetAllDevicesAsync(List<Device> devices, TimeSpan? expiration = null);
}

public class DeviceCacheService : IDeviceCacheService
{
    private readonly IMemoryCache _cache;
    private readonly ILogger<DeviceCacheService> _logger;
    private const string DeviceKeyPrefix = "device:";
    private const string AllDevicesKey = "devices:all";
    private static readonly TimeSpan DefaultExpiration = TimeSpan.FromMinutes(5);

    public DeviceCacheService(IMemoryCache cache, ILogger<DeviceCacheService> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public async Task<Device?> GetDeviceAsync(string deviceId)
    {
        var key = $"{DeviceKeyPrefix}{deviceId}";
        
        if (_cache.TryGetValue(key, out Device? device))
        {
            _logger.LogDebug("Cache hit for device {DeviceId}", deviceId);
            return device;
        }

        _logger.LogDebug("Cache miss for device {DeviceId}", deviceId);
        return await Task.FromResult<Device?>(null);
    }

    public async Task SetDeviceAsync(Device device, TimeSpan? expiration = null)
    {
        var key = $"{DeviceKeyPrefix}{device.Id}";
        var cacheExpiration = expiration ?? DefaultExpiration;

        _cache.Set(key, device, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = cacheExpiration,
            SlidingExpiration = TimeSpan.FromMinutes(2)
        });

        _logger.LogDebug("Cached device {DeviceId} with expiration {Expiration}", 
            device.Id, cacheExpiration);

        await Task.CompletedTask;
    }

    public async Task RemoveDeviceAsync(string deviceId)
    {
        var key = $"{DeviceKeyPrefix}{deviceId}";
        _cache.Remove(key);
        
        _logger.LogDebug("Removed device {DeviceId} from cache", deviceId);
        
        await Task.CompletedTask;
    }

    public async Task<List<Device>> GetAllDevicesAsync()
    {
        if (_cache.TryGetValue(AllDevicesKey, out List<Device>? devices))
        {
            _logger.LogDebug("Cache hit for all devices");
            return devices ?? new List<Device>();
        }

        _logger.LogDebug("Cache miss for all devices");
        return await Task.FromResult(new List<Device>());
    }

    public async Task SetAllDevicesAsync(List<Device> devices, TimeSpan? expiration = null)
    {
        var cacheExpiration = expiration ?? DefaultExpiration;

        _cache.Set(AllDevicesKey, devices, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = cacheExpiration,
            SlidingExpiration = TimeSpan.FromMinutes(2)
        });

        _logger.LogDebug("Cached {Count} devices with expiration {Expiration}", 
            devices.Count, cacheExpiration);

        await Task.CompletedTask;
    }
}
