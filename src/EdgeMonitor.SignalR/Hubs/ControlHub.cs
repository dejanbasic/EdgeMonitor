using EdgeMonitor.SignalR.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace EdgeMonitor.SignalR.Hubs;

public class ControlHub : Hub
{
    private readonly ILogger<ControlHub> _logger;
    private static readonly ConcurrentDictionary<string, string> OperatorConnections = new();
    private static readonly string ApiKeyHeaderName = "X-Api-Key";
    private static readonly string OperatorIdHeaderName = "X-Operator-Id";
    private static readonly string ValidApiKey = "edgemonitor-dev-key-12345"; // TODO: Move to configuration

    public ControlHub(ILogger<ControlHub> logger)
    {
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        var httpContext = Context.GetHttpContext();
        if (httpContext == null)
        {
            _logger.LogWarning("Control connection rejected - no HTTP context");
            Context.Abort();
            return;
        }

        // Try to get from headers first, then query string
        var operatorId = httpContext.Request.Headers[OperatorIdHeaderName].FirstOrDefault()
            ?? httpContext.Request.Query[OperatorIdHeaderName].FirstOrDefault();
        var apiKey = httpContext.Request.Headers[ApiKeyHeaderName].FirstOrDefault()
            ?? httpContext.Request.Query[ApiKeyHeaderName].FirstOrDefault();

        if (string.IsNullOrEmpty(operatorId))
        {
            operatorId = $"Operator-{Guid.NewGuid().ToString()[..8]}";
        }

        if (!ValidateApiKey(apiKey))
        {
            _logger.LogWarning("Control connection rejected - invalid API key for operator {OperatorId}", operatorId);
            Context.Abort();
            return;
        }

        // Store operator connection
        OperatorConnections[operatorId] = Context.ConnectionId;

        // Add to control room group
        await Groups.AddToGroupAsync(Context.ConnectionId, "ControlRoom");

        _logger.LogInformation(
            "Operator {OperatorId} connected to Control Hub with ConnectionId {ConnectionId}, added to ControlRoom group",
            operatorId, Context.ConnectionId);

        // Send test message to verify group messaging works
        await Clients.Caller.SendAsync("TestMessage", $"You are now in ControlRoom group with ConnectionId: {Context.ConnectionId}");

        // Send current device connection status
        var connectedDevices = DeviceHub.GetConnectedDevices();
        await Clients.Caller.SendAsync("ConnectedDevices", connectedDevices);

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var operatorId = OperatorConnections
            .FirstOrDefault(x => x.Value == Context.ConnectionId).Key;

        if (operatorId != null)
        {
            OperatorConnections.TryRemove(operatorId, out _);

            _logger.LogInformation(
                "Operator {OperatorId} disconnected from Control Hub. ConnectionId: {ConnectionId}",
                operatorId, Context.ConnectionId);
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task SubscribeToDevice(string deviceId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"Device-{deviceId}");
        _logger.LogInformation(
            "Operator {ConnectionId} subscribed to device {DeviceId}",
            Context.ConnectionId, deviceId);
    }

    public async Task UnsubscribeFromDevice(string deviceId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"Device-{deviceId}");
        _logger.LogInformation(
            "Operator {ConnectionId} unsubscribed from device {DeviceId}",
            Context.ConnectionId, deviceId);
    }

    public Task<bool> GetDeviceStatus(string deviceId)
    {
        var isConnected = DeviceHub.IsDeviceConnected(deviceId);
        _logger.LogDebug("Device {DeviceId} connection status: {IsConnected}", deviceId, isConnected);
        return Task.FromResult(isConnected);
    }

    public Task<Dictionary<string, DeviceConnectionInfo>> GetAllConnectedDevices()
    {
        var devices = DeviceHub.GetConnectedDevices();
        _logger.LogDebug("Returning {Count} connected devices", devices.Count);
        return Task.FromResult(new Dictionary<string, DeviceConnectionInfo>(devices));
    }

    private bool ValidateApiKey(string? apiKey)
    {
        return !string.IsNullOrEmpty(apiKey) && apiKey == ValidApiKey;
    }

    public static int GetConnectedOperatorCount()
    {
        return OperatorConnections.Count;
    }
}
