namespace EdgeMonitor.Api.Models;

public class UpdateDeviceRequest
{
    public string? Location { get; set; }
    public string? Firmware { get; set; }
    public string? Status { get; set; }
}
