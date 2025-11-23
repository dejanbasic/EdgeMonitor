namespace EdgeMonitor.SignalR.Models;

public class CommandExecutionResult
{
    public Guid CommandId { get; set; }
    public bool Success { get; set; }
    public string? Result { get; set; }
    public string? ErrorMessage { get; set; }
    public TimeSpan Latency { get; set; }
    public string? CorrelationId { get; set; }
    public DateTime CompletedAtUtc { get; set; }
}
