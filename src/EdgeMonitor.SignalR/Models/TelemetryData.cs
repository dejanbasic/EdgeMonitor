namespace EdgeMonitor.SignalR.Models;

public class TelemetryData
{
    public string MetricName { get; set; } = null!;
    public double Value { get; set; }
    public string? Unit { get; set; }
    public DateTime TimestampUtc { get; set; }
    public Dictionary<string, string>? AdditionalData { get; set; }
}
