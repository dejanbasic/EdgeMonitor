using MediatR;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace EdgeMonitor.Application.Behaviors;

public class PerformanceBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly ILogger<PerformanceBehavior<TRequest, TResponse>> _logger;
    private readonly int _thresholdMilliseconds;
    private static readonly ActivitySource ActivitySource = new("EdgeMonitor.CommandPipeline");

    public PerformanceBehavior(
        ILogger<PerformanceBehavior<TRequest, TResponse>> logger,
        int thresholdMilliseconds = 500)
    {
        _logger = logger;
        _thresholdMilliseconds = thresholdMilliseconds;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity($"Command: {typeof(TRequest).Name}");
        activity?.SetTag("command.type", typeof(TRequest).Name);

        var stopwatch = Stopwatch.StartNew();

        try
        {
            var response = await next();

            stopwatch.Stop();

            var elapsedMs = stopwatch.ElapsedMilliseconds;
            activity?.SetTag("duration.ms", elapsedMs);

            if (elapsedMs > _thresholdMilliseconds)
            {
                var requestName = typeof(TRequest).Name;

                _logger.LogWarning(
                    "Slow request detected: {RequestName} took {ElapsedMilliseconds}ms (Threshold: {Threshold}ms)",
                    requestName,
                    elapsedMs,
                    _thresholdMilliseconds);
                activity?.SetTag("performance.slow", true);
            }

            return response;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            activity?.SetTag("error", true);
            activity?.SetTag("exception.type", ex.GetType().Name);
            activity?.SetTag("exception.message", ex.Message);
            throw;
        }
    }
}
