namespace EdgeMonitor.Api.Models;

public class SendCommandRequest
{
    public string Command { get; set; } = null!;
    public string? Parameters { get; set; }
    public string? IdempotencyKey { get; set; }
}
