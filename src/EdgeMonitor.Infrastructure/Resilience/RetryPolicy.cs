using Microsoft.Extensions.Logging;

namespace EdgeMonitor.Infrastructure.Resilience;

public class RetryPolicy
{
    private static readonly int[] RetryDelaysMs = { 100, 300, 700 };
    private readonly Random _random = new();
    private readonly ILogger<RetryPolicy> _logger;

    public RetryPolicy(ILogger<RetryPolicy> logger)
    {
        _logger = logger;
    }

    public async Task<T> ExecuteAsync<T>(
        Func<Task<T>> action,
        int maxAttempts,
        CancellationToken token)
    {
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            try
            {
                return await action();
            }
            catch (Exception ex) when (attempt < maxAttempts - 1)
            {
                var baseDelay = RetryDelaysMs[Math.Min(attempt, RetryDelaysMs.Length - 1)];
                var jitter = _random.Next(-baseDelay / 4, baseDelay / 4);
                var delay = baseDelay + jitter;
                
                _logger.LogWarning(ex, "Attempt {Attempt} failed. Retrying in {Delay}ms", 
                    attempt + 1, delay);
                
                await Task.Delay(delay, token);
            }
        }
        
        throw new InvalidOperationException($"Failed after {maxAttempts} attempts");
    }
}
