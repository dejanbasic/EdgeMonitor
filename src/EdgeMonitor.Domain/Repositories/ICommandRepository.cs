using EdgeMonitor.Domain.Entities;

namespace EdgeMonitor.Domain.Repositories;

public interface ICommandRepository
{
    Task<Command?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Command?> GetByIdempotencyKeyAsync(string deviceId, string idempotencyKey, CancellationToken cancellationToken = default);
    Task<Command> AddAsync(Command command, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
