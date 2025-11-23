namespace EdgeMonitor.Application.DTOs;

public class DeviceDto
{
    public string Id { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string Type { get; set; } = null!;
    public string Protocol { get; set; } = null!;
    public List<string> Capabilities { get; set; } = new();
    public string Status { get; set; } = null!;
    public DateTime LastSeenUtc { get; set; }
    public string Firmware { get; set; } = null!;
    public string Location { get; set; } = null!;
    public string ETag { get; set; } = null!;
}

public class DeviceListResult
{
    public List<DeviceDto> Devices { get; set; } = new();
    public int TotalCount { get; set; }
    public string? ContinuationToken { get; set; }
}
