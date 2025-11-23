namespace EdgeMonitor.Domain.Entities;

public class Command
{
    public Guid Id { get; set; }
    public string DeviceId { get; set; } = null!;
    public string IdempotencyKey { get; set; } = null!;
    public string CommandName { get; set; } = null!;
    public string? Parameters { get; set; }
    public CommandStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string? Result { get; set; }
    public string? ErrorMessage { get; set; }
    public string? CorrelationId { get; set; }
    public int RetryCount { get; set; }
    
    // Navigation
    public Device Device { get; set; } = null!;
}

public enum CommandStatus
{
    Pending,
    InProgress,
    Completed,
    Failed,
    TimedOut
}
