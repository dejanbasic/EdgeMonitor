using EdgeMonitor.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EdgeMonitor.Api.Controllers;

[ApiController]
[Route("[controller]")]
public class MetricsController : ControllerBase
{
    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<MetricsController> _logger;

    public MetricsController(ApplicationDbContext dbContext, ILogger<MetricsController> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> GetMetrics()
    {
        var metrics = new
        {
            timestamp = DateTime.UtcNow,
            devices = new
            {
                total = await _dbContext.Devices.CountAsync(),
                online = await _dbContext.Devices.CountAsync(d => d.Status == Domain.Entities.DeviceStatus.Online),
                offline = await _dbContext.Devices.CountAsync(d => d.Status == Domain.Entities.DeviceStatus.Offline),
                degraded = await _dbContext.Devices.CountAsync(d => d.Status == Domain.Entities.DeviceStatus.Degraded),
                byType = await _dbContext.Devices
                    .GroupBy(d => d.Type)
                    .Select(g => new { type = g.Key.ToString(), count = g.Count() })
                    .ToListAsync()
            },
            commands = new
            {
                total = await _dbContext.Commands.CountAsync(),
                pending = await _dbContext.Commands.CountAsync(c => c.Status == Domain.Entities.CommandStatus.Pending),
                inProgress = await _dbContext.Commands.CountAsync(c => c.Status == Domain.Entities.CommandStatus.InProgress),
                completed = await _dbContext.Commands.CountAsync(c => c.Status == Domain.Entities.CommandStatus.Completed),
                failed = await _dbContext.Commands.CountAsync(c => c.Status == Domain.Entities.CommandStatus.Failed),
                last24Hours = await _dbContext.Commands
                    .Where(c => c.CreatedAtUtc >= DateTime.UtcNow.AddHours(-24))
                    .CountAsync()
            },
            signalr = new
            {
                connectedDevices = EdgeMonitor.SignalR.Hubs.DeviceHub.GetConnectedDevices().Count,
                connectedOperators = EdgeMonitor.SignalR.Hubs.ControlHub.GetConnectedOperatorCount()
            }
        };

        return Ok(metrics);
    }
}
