using EdgeMonitor.Api.Models;
using EdgeMonitor.Application.Commands;
using EdgeMonitor.Application.Queries;
using EdgeMonitor.Domain.Entities;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Threading.Channels;

namespace EdgeMonitor.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DevicesController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly ILogger<DevicesController> _logger;

    public DevicesController(IMediator mediator, ILogger<DevicesController> logger)
    {
        _mediator = mediator;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> GetDevices(
        [FromQuery] int top = 20,
        [FromQuery] string? after = null,
        [FromQuery] DeviceStatus? status = null,
        [FromQuery] DeviceType? type = null,
        [FromQuery] string? search = null)
    {
        var query = new GetDevicesQuery
        {
            Top = top,
            After = after,
            Status = status,
            Type = type,
            SearchTerm = search
        };

        var result = await _mediator.Send(query);
        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetDevice(string id)
    {
        var query = new GetDeviceByIdQuery { DeviceId = id };
        var result = await _mediator.Send(query);

        if (result == null)
            return NotFound(new { error = $"Device {id} not found" });

        return Ok(result);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateDevice(
        string id,
        [FromBody] UpdateDeviceRequest request,
        [FromHeader(Name = "If-Match")] string? etag)
    {
        if (string.IsNullOrEmpty(etag))
            return BadRequest(new { error = "If-Match header required for optimistic concurrency" });

        // Strip quotes from ETag if present (HTTP spec requires quotes)
        var cleanEtag = etag.Trim('"');

        var command = new UpdateDeviceCommand
        {
            DeviceId = id,
            Location = request.Location,
            Firmware = request.Firmware,
            Status = request.Status,
            ETag = cleanEtag
        };

        try
        {
            var result = await _mediator.Send(command);
            return Ok(result);
        }
        catch (DbUpdateConcurrencyException)
        {
            return StatusCode(412, new { error = "Precondition failed - device has been modified by another user" });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("modified by another user"))
        {
            return StatusCode(412, new { error = ex.Message });
        }
    }

    [HttpPost("{id}/commands")]
    public async Task<IActionResult> SendCommand(
        string id,
        [FromBody] SendCommandRequest request)
    {
        var command = new SendDeviceCommandRequest
        {
            DeviceId = id,
            IdempotencyKey = request.IdempotencyKey ?? Guid.NewGuid().ToString(),
            CommandName = request.Command,
            Parameters = request.Parameters
        };

        try
        {
            var result = await _mediator.Send(command);
            return Accepted(result);
        }
        catch (ChannelClosedException)
        {
            Response.Headers["Retry-After"] = "5";
            return StatusCode(429, new { error = "Command queue full - please retry later" });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(new { error = ex.Message });
        }
    }

    [HttpGet("{id}/commands/{commandId}")]
    public async Task<IActionResult> GetCommand(string id, Guid commandId)
    {
        var query = new GetCommandByIdQuery { CommandId = commandId };
        var result = await _mediator.Send(query);

        if (result == null)
            return NotFound(new { error = $"Command {commandId} not found" });

        // Verify command belongs to the specified device
        if (result.DeviceId != id)
            return BadRequest(new { error = $"Command {commandId} does not belong to device {id}" });

        return Ok(result);
    }
}
