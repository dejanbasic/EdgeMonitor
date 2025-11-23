namespace EdgeMonitor.Application.DTOs;

public class CommandResult
{
    public Guid CommandId { get; set; }
    public string DeviceId { get; set; } = null!;
    public string CommandName { get; set; } = null!;
    public string Status { get; set; } = null!;
    public string? Result { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string CorrelationId { get; set; } = null!;
    public int RetryCount { get; set; }
}
