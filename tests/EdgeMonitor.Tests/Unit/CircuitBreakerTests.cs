using EdgeMonitor.Domain.Interfaces;
using EdgeMonitor.Infrastructure.Resilience;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace EdgeMonitor.Tests.Unit;

public class CircuitBreakerTests
{
    private readonly ILogger<CircuitBreaker> _logger;

    public CircuitBreakerTests()
    {
        _logger = Substitute.For<ILogger<CircuitBreaker>>();
    }

    [Fact]
    public void CircuitBreaker_StartsInClosedState()
    {
        // Arrange
        var breaker = new CircuitBreaker(_logger);

        // Assert
        breaker.State.Should().Be(CircuitState.Closed);
    }

    [Fact]
    public async Task CircuitBreaker_OpensAfter5Failures()
    {
        // Arrange
        var breaker = new CircuitBreaker(_logger);
        var failingAction = new Func<Task<int>>(() => throw new InvalidOperationException("Test failure"));

        // Act & Assert
        for (int i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await breaker.ExecuteAsync(failingAction, CancellationToken.None));
        }

        breaker.State.Should().Be(CircuitState.Open);
    }

    [Fact]
    public async Task CircuitBreaker_ThrowsWhenOpen()
    {
        // Arrange
        var breaker = new CircuitBreaker(_logger);
        var failingAction = new Func<Task<int>>(() => throw new InvalidOperationException("Test failure"));

        // Force circuit to open
        for (int i = 0; i < 5; i++)
        {
            try { await breaker.ExecuteAsync(failingAction, CancellationToken.None); }
            catch { }
        }

        // Act & Assert
        var successAction = new Func<Task<int>>(() => Task.FromResult(42));
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await breaker.ExecuteAsync(successAction, CancellationToken.None));
    }

    [Fact]
    public async Task CircuitBreaker_TransitionsToHalfOpenAfterTimeout()
    {
        // Arrange
        var breaker = new CircuitBreaker(_logger);
        var failingAction = new Func<Task<int>>(() => throw new InvalidOperationException("Test failure"));

        // Force circuit to open
        for (int i = 0; i < 5; i++)
        {
            try { await breaker.ExecuteAsync(failingAction, CancellationToken.None); }
            catch { }
        }

        breaker.State.Should().Be(CircuitState.Open);

        // Wait for timeout (10 seconds)
        await Task.Delay(TimeSpan.FromSeconds(11));

        // Act - Try a successful action
        var successAction = new Func<Task<int>>(() => Task.FromResult(42));
        var result = await breaker.ExecuteAsync(successAction, CancellationToken.None);

        // Assert
        result.Should().Be(42);
        breaker.State.Should().Be(CircuitState.Closed);
    }

    [Fact]
    public async Task CircuitBreaker_ClosesAfterSuccessfulTestInHalfOpen()
    {
        // Arrange
        var breaker = new CircuitBreaker(_logger);
        var failingAction = new Func<Task<int>>(() => throw new InvalidOperationException("Test failure"));

        // Force circuit to open
        for (int i = 0; i < 5; i++)
        {
            try { await breaker.ExecuteAsync(failingAction, CancellationToken.None); }
            catch { }
        }

        // Wait for half-open transition
        await Task.Delay(TimeSpan.FromSeconds(11));

        // Act - Execute successful action
        var successAction = new Func<Task<int>>(() => Task.FromResult(100));
        var result = await breaker.ExecuteAsync(successAction, CancellationToken.None);

        // Assert
        result.Should().Be(100);
        breaker.State.Should().Be(CircuitState.Closed);
    }

    [Fact]
    public async Task CircuitBreaker_ReopensOnFailureInHalfOpen()
    {
        // Arrange
        var breaker = new CircuitBreaker(_logger);
        var failingAction = new Func<Task<int>>(() => throw new InvalidOperationException("Test failure"));

        // Force circuit to open
        for (int i = 0; i < 5; i++)
        {
            try { await breaker.ExecuteAsync(failingAction, CancellationToken.None); }
            catch { }
        }

        // Wait for half-open transition
        await Task.Delay(TimeSpan.FromSeconds(11));

        // Act - Try a failing action in half-open state
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await breaker.ExecuteAsync(failingAction, CancellationToken.None));

        // Assert - Should go back to open
        breaker.State.Should().Be(CircuitState.Open);
    }

    [Fact]
    public async Task CircuitBreaker_ResetClosesCircuit()
    {
        // Arrange
        var breaker = new CircuitBreaker(_logger);
        var failingAction = new Func<Task<int>>(() => throw new InvalidOperationException("Test failure"));

        // Force circuit to open
        for (int i = 0; i < 5; i++)
        {
            try { await breaker.ExecuteAsync(failingAction, CancellationToken.None); }
            catch { }
        }

        breaker.State.Should().Be(CircuitState.Open);

        // Act
        breaker.Reset();

        // Assert
        breaker.State.Should().Be(CircuitState.Closed);
    }

    [Fact]
    public async Task CircuitBreaker_TracksConsecutiveFailures()
    {
        // Arrange
        var breaker = new CircuitBreaker(_logger);
        var failingAction = new Func<Task<int>>(() => throw new InvalidOperationException("Test failure"));

        // Act - Fail 3 times
        for (int i = 0; i < 3; i++)
        {
            try { await breaker.ExecuteAsync(failingAction, CancellationToken.None); }
            catch { }
        }

        // Assert - Still closed
        breaker.State.Should().Be(CircuitState.Closed);

        // Act - Fail 2 more times to reach threshold
        for (int i = 0; i < 2; i++)
        {
            try { await breaker.ExecuteAsync(failingAction, CancellationToken.None); }
            catch { }
        }

        // Assert - Now open
        breaker.State.Should().Be(CircuitState.Open);
    }

    [Fact]
    public async Task CircuitBreaker_ResetsFailureCountOnSuccess()
    {
        // Arrange
        var breaker = new CircuitBreaker(_logger);
        var failingAction = new Func<Task<int>>(() => throw new InvalidOperationException("Test failure"));
        var successAction = new Func<Task<int>>(() => Task.FromResult(42));

        // Act - Fail 3 times
        for (int i = 0; i < 3; i++)
        {
            try { await breaker.ExecuteAsync(failingAction, CancellationToken.None); }
            catch { }
        }

        // Success resets counter
        await breaker.ExecuteAsync(successAction, CancellationToken.None);

        // Fail 3 more times (would be 6 total without reset)
        for (int i = 0; i < 3; i++)
        {
            try { await breaker.ExecuteAsync(failingAction, CancellationToken.None); }
            catch { }
        }

        // Assert - Should still be closed because counter was reset
        breaker.State.Should().Be(CircuitState.Closed);
    }

    [Fact]
    public void CircuitBreakerFactory_CreatesUniqueBreakersPerDevice()
    {
        // Arrange
        var loggerFactory = Substitute.For<ILoggerFactory>();
        loggerFactory.CreateLogger<CircuitBreaker>().Returns(_logger);
        var factory = new CircuitBreakerFactory(loggerFactory);

        // Act
        var breaker1 = factory.GetOrCreate("device-1");
        var breaker2 = factory.GetOrCreate("device-2");
        var breaker1Again = factory.GetOrCreate("device-1");

        // Assert
        breaker1.Should().NotBeSameAs(breaker2);
        breaker1.Should().BeSameAs(breaker1Again);
    }
}
