namespace EdgeMonitor.Domain.Interfaces;

/// <summary>
/// Circuit breaker states for device communication resilience
/// </summary>
public enum CircuitState
{
    Closed,    // Normal operation
    Open,      // Circuit is open, requests fail fast
    HalfOpen   // Testing if service recovered
}

/// <summary>
/// Circuit breaker for protecting against cascading failures
/// </summary>
public interface ICircuitBreaker
{
    CircuitState State { get; }
    Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken token);
    void RecordSuccess();
    void RecordFailure();
    void Reset();
}
