using EdgeMonitor.Domain.Repositories;
using EdgeMonitor.SignalR.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace EdgeMonitor.SignalR.Hubs;

public class DeviceHub : Hub
{
    private readonly ILogger<DeviceHub> _logger;
    private readonly IDeviceRepository _deviceRepository;
    private readonly IHubContext<ControlHub> _controlHubContext;
    private static readonly ConcurrentDictionary<string, DeviceConnectionInfo> DeviceConnections = new();
    private static readonly string ApiKeyHeaderName = "X-Api-Key";
    private static readonly string DeviceIdHeaderName = "X-Device-Id";
    private static readonly string ValidApiKey = "edgemonitor-dev-key-12345"; // TODO: Move to configuration

    public DeviceHub(
        ILogger<DeviceHub> logger,
        IDeviceRepository deviceRepository,
        IHubContext<ControlHub> controlHubContext)
    {
        _logger = logger;
        _deviceRepository = deviceRepository;
        _controlHubContext = controlHubContext;
    }

    public override async Task OnConnectedAsync()
    {
        var httpContext = Context.GetHttpContext();
        if (httpContext == null)
        {
            _logger.LogWarning("Connection rejected - no HTTP context");
            Context.Abort();
            return;
        }

        var deviceId = httpContext.Request.Headers[DeviceIdHeaderName].ToString();
        var apiKey = httpContext.Request.Headers[ApiKeyHeaderName].ToString();

        if (string.IsNullOrEmpty(deviceId))
        {
            _logger.LogWarning("Connection rejected - missing device ID");
            Context.Abort();
            return;
        }

        if (!ValidateApiKey(apiKey))
        {
            _logger.LogWarning("Connection rejected - invalid API key for device {DeviceId}", deviceId);
            Context.Abort();
            return;
        }

        // Verify device exists in database
        var deviceExists = await _deviceRepository.ExistsAsync(deviceId);
        if (!deviceExists)
        {
            _logger.LogWarning("Connection rejected - device {DeviceId} not found in database", deviceId);
            Context.Abort();
            return;
        }

        // Store connection info
        var connectionInfo = new DeviceConnectionInfo
        {
            DeviceId = deviceId,
            ConnectionId = Context.ConnectionId,
            ConnectedAtUtc = DateTime.UtcNow,
            LastHeartbeatUtc = DateTime.UtcNow
        };

        DeviceConnections[deviceId] = connectionInfo;

        // Add to device-specific group
        await Groups.AddToGroupAsync(Context.ConnectionId, deviceId);

        _logger.LogInformation(
            "Device {DeviceId} connected with ConnectionId {ConnectionId}",
            deviceId, Context.ConnectionId);

        // Update device LastSeenUtc in database
        var device = await _deviceRepository.GetByIdAsync(deviceId);
        if (device != null)
        {
            device.LastSeenUtc = DateTime.UtcNow;
            device.Status = Domain.Entities.DeviceStatus.Online;
            await _deviceRepository.UpdateAsync(device);
        }

        // Notify control hub about device connection
        await _controlHubContext.Clients.Group("ControlRoom").SendAsync("DeviceConnected", deviceId, DateTime.UtcNow);

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var connectionInfo = DeviceConnections.Values
            .FirstOrDefault(x => x.ConnectionId == Context.ConnectionId);

        if (connectionInfo != null)
        {
            DeviceConnections.TryRemove(connectionInfo.DeviceId, out _);

            _logger.LogInformation(
                "Device {DeviceId} disconnected. ConnectionId: {ConnectionId}",
                connectionInfo.DeviceId, Context.ConnectionId);

            // Update device status in database
            var device = await _deviceRepository.GetByIdAsync(connectionInfo.DeviceId);
            if (device != null)
            {
                device.Status = Domain.Entities.DeviceStatus.Offline;
                await _deviceRepository.UpdateAsync(device);
            }

            // Notify control hub about device disconnection
            await _controlHubContext.Clients.Group("ControlRoom").SendAsync(
                "DeviceDisconnected",
                connectionInfo.DeviceId,
                DateTime.UtcNow);
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task Heartbeat(string deviceId)
    {
        _logger.LogDebug("Heartbeat received from device {DeviceId}", deviceId);

        if (DeviceConnections.TryGetValue(deviceId, out var connectionInfo))
        {
            connectionInfo.LastHeartbeatUtc = DateTime.UtcNow;

            // Update LastSeenUtc in database
            var device = await _deviceRepository.GetByIdAsync(deviceId);
            if (device != null)
            {
                device.LastSeenUtc = DateTime.UtcNow;
                await _deviceRepository.UpdateAsync(device);
            }
        }
    }

    public async Task CommandCompleted(Guid commandId, CommandExecutionResult result)
    {
        _logger.LogInformation(
            "Command {CommandId} completed with status {Success}. Latency: {Latency}ms",
            commandId, result.Success, result.Latency.TotalMilliseconds);

        // TODO: Update command in database via MediatR command
        // For now, just broadcast to control hub
        await _controlHubContext.Clients.Group("ControlRoom").SendAsync("CommandCompleted", commandId, result);
    }

    public async Task StreamTelemetry(string deviceId, TelemetryData data)
    {
        _logger.LogInformation(
            "Telemetry received from device {DeviceId}: {MetricName} = {Value} {Unit}",
            deviceId, data.MetricName, data.Value, data.Unit);

        // TODO: Store telemetry in database via MediatR command
        // TODO: Consider batching for performance

        // Broadcast to ControlHub's ControlRoom group
        _logger.LogInformation("Broadcasting telemetry to ControlHub ControlRoom group for device {DeviceId}", deviceId);
        await _controlHubContext.Clients.Group("ControlRoom").SendAsync("TelemetryReceived", deviceId, data);
    }

    private bool ValidateApiKey(string? apiKey)
    {
        return !string.IsNullOrEmpty(apiKey) && apiKey == ValidApiKey;
    }

    public static bool IsDeviceConnected(string deviceId)
    {
        return DeviceConnections.ContainsKey(deviceId);
    }

    public static IReadOnlyDictionary<string, DeviceConnectionInfo> GetConnectedDevices()
    {
        return DeviceConnections;
    }
}
