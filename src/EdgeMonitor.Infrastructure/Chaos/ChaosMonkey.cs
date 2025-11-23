using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EdgeMonitor.Infrastructure.Chaos;

public interface IChaosMonkey
{
    Task MaybeInjectLatencyAsync(CancellationToken cancellationToken = default);
    bool ShouldDropMessage();
}

public class ChaosMonkey : IChaosMonkey
{
    private readonly ChaosSettings _settings;
    private readonly ILogger<ChaosMonkey> _logger;
    private readonly Random _random = new();

    public ChaosMonkey(IOptions<ChaosSettings> settings, ILogger<ChaosMonkey> logger)
    {
        _settings = settings.Value;
        _logger = logger;

        if (_settings.Enabled)
        {
            _logger.LogWarning(
                "🐒 Chaos Monkey ENABLED - Latency: {LatencyMin}-{LatencyMax}s, DropRate: {DropRate:P0}",
                _settings.LatencyMin, _settings.LatencyMax, _settings.DropRate);
        }
    }

    public async Task MaybeInjectLatencyAsync(CancellationToken cancellationToken = default)
    {
        if (_settings.LatencyMax > 0)
        {
            var latency = _random.NextDouble() * (_settings.LatencyMax - _settings.LatencyMin) + _settings.LatencyMin;
            var delayMs = (int)(latency * 1000);
            
            _logger.LogDebug("🐒 Chaos: Injecting {Delay}ms latency", delayMs);
            await Task.Delay(delayMs, cancellationToken);
        }
    }

    public bool ShouldDropMessage()
    {
        if (_settings.DropRate > 0)
        {
            var drop = _random.NextDouble() < _settings.DropRate;
            if (drop)
            {
                _logger.LogDebug("🐒 Chaos: Dropping message");
            }
            return drop;
        }
        return false;
    }
}
