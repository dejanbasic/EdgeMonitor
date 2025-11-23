using EdgeMonitor.Domain.Entities;

namespace EdgeMonitor.Application.Interfaces;

public interface ICommandQueue
{
    ValueTask<bool> EnqueueAsync(Command command, CancellationToken cancellationToken = default);
}
