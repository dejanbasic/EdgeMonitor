using System.Collections.Concurrent;
using EdgeMonitor.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace EdgeMonitor.Infrastructure.Resilience;

public class CircuitBreaker : ICircuitBreaker
{
    private CircuitState _state = CircuitState.Closed;
    private int _failureCount;
    private DateTime _lastFailureTime;
    private readonly int _failureThreshold = 5;
    private readonly TimeSpan _openDuration = TimeSpan.FromSeconds(10);
    private readonly ILogger<CircuitBreaker> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public CircuitBreaker(ILogger<CircuitBreaker> logger)
    {
        _logger = logger;
    }

    public CircuitState State => _state;

    public async Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken token)
    {
        await CheckAndTransitionStateAsync();

        if (_state == CircuitState.Open)
        {
            throw new InvalidOperationException("Circuit breaker is open");
        }

        try
        {
            var result = await action();
            RecordSuccess();
            return result;
        }
        catch
        {
            RecordFailure();
            throw;
        }
    }

    private async Task CheckAndTransitionStateAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (_state == CircuitState.Open && 
                DateTime.UtcNow - _lastFailureTime > _openDuration)
            {
                _logger.LogInformation("Circuit transitioning to Half-Open");
                _state = CircuitState.HalfOpen;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public void RecordSuccess()
    {
        _lock.Wait();
        try
        {
            if (_state == CircuitState.HalfOpen)
            {
                _logger.LogInformation("Circuit closing after successful test");
                _state = CircuitState.Closed;
            }
            _failureCount = 0;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void RecordFailure()
    {
        _lock.Wait();
        try
        {
            _failureCount++;
            _lastFailureTime = DateTime.UtcNow;

            // If in HalfOpen state, any failure immediately reopens the circuit
            if (_state == CircuitState.HalfOpen)
            {
                _logger.LogWarning("Circuit re-opening after failure in Half-Open state");
                _state = CircuitState.Open;
                _failureCount = 0;
            }
            else if (_failureCount >= _failureThreshold)
            {
                _logger.LogWarning("Circuit opening after {Count} failures", _failureCount);
                _state = CircuitState.Open;
                _failureCount = 0;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Reset()
    {
        _lock.Wait();
        try
        {
            _state = CircuitState.Closed;
            _failureCount = 0;
        }
        finally
        {
            _lock.Release();
        }
    }
}

public class CircuitBreakerFactory
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ConcurrentDictionary<string, ICircuitBreaker> _breakers = new();

    public CircuitBreakerFactory(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    public ICircuitBreaker GetOrCreate(string deviceId)
    {
        return _breakers.GetOrAdd(deviceId, _ => 
            new CircuitBreaker(_loggerFactory.CreateLogger<CircuitBreaker>()));
    }
}
