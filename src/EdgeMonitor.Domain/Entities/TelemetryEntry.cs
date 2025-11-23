namespace EdgeMonitor.Domain.Entities;

public class TelemetryEntry
{
    public Guid Id { get; set; }
    public string DeviceId { get; set; } = null!;
    public DateTime TimestampUtc { get; set; }
    public string MetricName { get; set; } = null!;
    public double Value { get; set; }
    public string? Unit { get; set; }
    public string? AdditionalData { get; set; }
    
    // Navigation
    public Device Device { get; set; } = null!;
}
