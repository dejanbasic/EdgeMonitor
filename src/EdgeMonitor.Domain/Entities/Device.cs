namespace EdgeMonitor.Domain.Entities;

public class Device
{
    public string Id { get; set; } = null!;
    public string Name { get; set; } = null!;
    public DeviceType Type { get; set; }
    public DeviceProtocol Protocol { get; set; }
    public List<string> Capabilities { get; set; } = new();
    public DeviceStatus Status { get; set; }
    public DateTime LastSeenUtc { get; set; }
    public string Firmware { get; set; } = null!;
    public string Location { get; set; } = null!;
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    
    // Navigation properties
    public List<Command> Commands { get; set; } = new();
    public List<TelemetryEntry> TelemetryEntries { get; set; } = new();
    
    // Circuit breaker state (transient, not persisted)
    public DateTime? CircuitOpenedAt { get; set; }
    public int ConsecutiveFailures { get; set; }
}

public enum DeviceType
{
    Display,
    Codec,
    Switcher,
    Sensor
}

public enum DeviceProtocol
{
    TcpLine,
    HttpJson,
    EdgeSignalR
}

public enum DeviceStatus
{
    Online,
    Offline,
    Degraded
}
