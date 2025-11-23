using EdgeMonitor.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EdgeMonitor.Api.Controllers;

[ApiController]
[Route("[controller]")]
public class HealthController : ControllerBase
{
    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<HealthController> _logger;

    public HealthController(ApplicationDbContext dbContext, ILogger<HealthController> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> GetHealth()
    {
        var health = new
        {
            status = "Healthy",
            timestamp = DateTime.UtcNow,
            checks = new Dictionary<string, object>()
        };

        // Check database connectivity
        try
        {
            await _dbContext.Database.CanConnectAsync();
            var deviceCount = await _dbContext.Devices.CountAsync();
            
            health.checks["database"] = new
            {
                status = "Healthy",
                deviceCount = deviceCount
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database health check failed");
            health.checks["database"] = new
            {
                status = "Unhealthy",
                error = ex.Message
            };
            
            return StatusCode(503, new
            {
                status = "Degraded",
                timestamp = health.timestamp,
                checks = health.checks
            });
        }

        // Add SignalR hub connection stats
        health.checks["signalr"] = new
        {
            status = "Healthy",
            connectedDevices = EdgeMonitor.SignalR.Hubs.DeviceHub.GetConnectedDevices().Count,
            connectedOperators = EdgeMonitor.SignalR.Hubs.ControlHub.GetConnectedOperatorCount()
        };

        return Ok(health);
    }
}
