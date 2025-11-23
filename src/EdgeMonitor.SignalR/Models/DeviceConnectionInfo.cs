namespace EdgeMonitor.SignalR.Models;

public class DeviceConnectionInfo
{
    public string DeviceId { get; set; } = null!;
    public string ConnectionId { get; set; } = null!;
    public DateTime ConnectedAtUtc { get; set; }
    public DateTime LastHeartbeatUtc { get; set; }
}
