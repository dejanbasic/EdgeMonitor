using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Domain.Repositories;
using EdgeMonitor.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EdgeMonitor.Infrastructure.Repositories;

public class CommandRepository : ICommandRepository
{
    private readonly ApplicationDbContext _context;

    public CommandRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Command?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.Commands
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<Command?> GetByIdempotencyKeyAsync(
        string deviceId,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        return await _context.Commands
            .FirstOrDefaultAsync(c =>
                c.DeviceId == deviceId &&
                c.IdempotencyKey == idempotencyKey,
                cancellationToken);
    }

    public async Task<Command> AddAsync(Command command, CancellationToken cancellationToken = default)
    {
        _context.Commands.Add(command);
        await _context.SaveChangesAsync(cancellationToken);
        return command;
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
