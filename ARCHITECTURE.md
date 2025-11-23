# EdgeMonitor System Architecture

## Table of Contents
1. [System Overview](#system-overview)
2. [Communication Flow](#communication-flow)
3. [Edge-Initiated SignalR Pattern](#edge-initiated-signalr-pattern)
4. [Command Processing Pipeline](#command-processing-pipeline)
5. [Resilience & Circuit Breakers](#resilience--circuit-breakers)
6. [Concurrency & Backpressure](#concurrency--backpressure)
7. [Protocol Adapter Architecture](#protocol-adapter-architecture)
8. [Security Model](#security-model)
9. [Database Schema](#database-schema)
10. [Deployment Architecture](#deployment-architecture)

---

## System Overview

EdgeMonitor is a distributed monitoring and management platform designed for mission-critical control room environments where devices operate behind corporate firewalls and network conditions may be constrained or unstable.

### Key Design Principles

1. **Firewall-Friendly**: All device connections are outbound, eliminating NAT/firewall traversal issues
2. **Exactly-Once Semantics**: Commands are idempotent and deduplicated using idempotency keys
3. **Resilient by Design**: Circuit breakers, retries with jitter, and graceful degradation
4. **Observable**: Structured logging, distributed tracing, and custom metrics
5. **Scalable**: Sharded workers, bounded channels, and stateless API design

### Technology Stack

**Backend (.NET 8)**
- ASP.NET Core Web API
- SignalR for real-time bidirectional communication
- Entity Framework Core with SQLite
- MediatR for CQRS pattern
- FluentValidation for input validation
- Serilog for structured logging
- System.Threading.Channels for bounded concurrency
- OpenTelemetry for distributed tracing

**Frontend (React 18 + TypeScript)**
- Material-UI (MUI) components
- TanStack Query for server state management
- SignalR JavaScript client
- Recharts for telemetry visualization
- Vite for build tooling

---

## Communication Flow

```mermaid
sequenceDiagram
    participant Operator as Operator UI
    participant API as Control API
    participant ControlHub as Control Hub
    participant DeviceHub as Device Hub
    participant EdgeAgent as Edge Agent
    participant Device as Physical Device

    Note over EdgeAgent,Device: Behind Corporate Firewall

    EdgeAgent->>DeviceHub: Connect (outbound WebSocket)
    DeviceHub-->>EdgeAgent: Connection Established
    EdgeAgent->>DeviceHub: Heartbeat (every 5s)
    
    Operator->>API: POST /api/devices/{id}/commands
    API->>API: Validate & Store Command
    API->>DeviceHub: RouteCommand(deviceId, command)
    DeviceHub->>EdgeAgent: ExecuteCommand(command)
    
    EdgeAgent->>Device: Send Protocol-Specific Command
    Device-->>EdgeAgent: Response
    
    EdgeAgent->>DeviceHub: CommandCompleted(result)
    DeviceHub->>API: Update Command Status
    API->>ControlHub: Broadcast CommandCompleted
    ControlHub->>Operator: Real-time Update
    
    loop Every 1-3 seconds
        EdgeAgent->>DeviceHub: StreamTelemetry(data)
        DeviceHub->>API: Store Telemetry
        API->>ControlHub: Broadcast Telemetry
        ControlHub->>Operator: Live Chart Update
    end
```

### Flow Description

1. **Edge Agent Initialization**
   - Edge agent starts and initiates outbound SignalR connection to DeviceHub
   - Authenticates using API key in connection headers
   - Joins device-specific SignalR group for targeted messaging

2. **Command Routing**
   - Operator sends command via REST API
   - API validates, assigns idempotency key, and persists to database
   - Command enqueued to bounded channel (capacity: 50)
   - Worker dequeues and routes via SignalR to specific device group
   - Edge agent receives command and executes against physical device
   - Result flows back through SignalR → API → database → broadcast

3. **Telemetry Streaming**
   - Edge agents continuously stream telemetry (1-3s intervals)
   - Telemetry stored in database (rolling window: 50 entries per device)
   - Latest snapshot cached in memory for hot-path queries
   - Live updates pushed to all connected operator UIs via ControlHub

---

## Edge-Initiated SignalR Pattern

### Why Outbound Connections?

Traditional monitoring systems require inbound connections to devices, which fails in:
- Corporate networks with strict firewall policies
- NAT environments without port forwarding
- VPN scenarios with dynamic addressing
- High-security zones with ingress blocking

### Solution: Reverse Connection Pattern

```
Traditional (FAILS):
Control Server ──[blocked by firewall]──X──> Device

EdgeMonitor (WORKS):
Control Server <──[outbound connection]──── Device
```

### Implementation Details

**Edge Agent Connection (C#)**
```csharp
var connection = new HubConnectionBuilder()
    .WithUrl("https://control.edgemonitor.com/devicehub", options =>
    {
        options.Headers.Add("X-Api-Key", deviceApiKey);
        options.AccessTokenProvider = () => Task.FromResult(deviceToken);
    })
    .WithAutomaticReconnect(new ExponentialBackoffRetryPolicy())
    .ConfigureLogging(logging => logging.AddSerilog())
    .Build();

// Exponential backoff: 0s, 2s, 10s, 30s, 60s (custom policy)
connection.Reconnecting += error =>
{
    Log.Warning("Connection lost. Reconnecting... {Error}", error);
    return Task.CompletedTask;
};

connection.Reconnected += connectionId =>
{
    Log.Information("Reconnected with ID: {ConnectionId}", connectionId);
    return ReRegisterDeviceAsync(); // Re-join SignalR groups
};

await connection.StartAsync();

// Register handlers
connection.On<Command>("ExecuteCommand", async (command) =>
{
    var result = await ExecuteDeviceCommandAsync(command);
    await connection.InvokeAsync("CommandCompleted", result);
});

// Heartbeat loop
while (!cancellationToken.IsCancellationRequested)
{
    await connection.InvokeAsync("Heartbeat", deviceId);
    await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
}
```

**Server Hub (C#)**
```csharp
public class DeviceHub : Hub
{
    private readonly ILogger<DeviceHub> _logger;
    private readonly IDeviceService _deviceService;
    
    public override async Task OnConnectedAsync()
    {
        var deviceId = Context.GetHttpContext()?.Request.Headers["X-Device-Id"];
        
        if (string.IsNullOrEmpty(deviceId))
        {
            Context.Abort();
            return;
        }
        
        await Groups.AddToGroupAsync(Context.ConnectionId, deviceId);
        await _deviceService.MarkDeviceOnlineAsync(deviceId);
        
        _logger.LogInformation("Device {DeviceId} connected", deviceId);
        await base.OnConnectedAsync();
    }
    
    public async Task Heartbeat(string deviceId)
    {
        await _deviceService.UpdateLastSeenAsync(deviceId, DateTime.UtcNow);
    }
    
    public async Task CommandCompleted(CommandResult result)
    {
        await _deviceService.UpdateCommandStatusAsync(result);
        await Clients.All.SendAsync("CommandStatusChanged", result);
    }
}
```

### Reconnection Strategy

**Exponential Backoff with Jitter**
```
Attempt 1: 0s (immediate)
Attempt 2: 2s ± 500ms
Attempt 3: 10s ± 2s
Attempt 4: 30s ± 5s
Attempt 5+: 60s ± 10s (max delay)
```

**Connection Health Monitoring**
- Heartbeat expected every 5 seconds
- Timeout after 30 seconds of no heartbeat
- Device status set to `Offline` automatically
- Missed heartbeats tracked for metrics

---

## Command Processing Pipeline

```mermaid
graph LR
    A[REST API] --> B[Validate Input]
    B --> C[Check Idempotency]
    C --> D{Duplicate?}
    D -->|Yes| E[Return Cached Result]
    D -->|No| F[Persist Command]
    F --> G[Enqueue to Channel]
    G --> H{Channel Full?}
    H -->|Yes| I[Return HTTP 429]
    H -->|No| J[Worker Dequeues]
    J --> K[Select Shard]
    K --> L[Circuit Breaker Check]
    L --> M{Open?}
    M -->|Yes| N[Fail Fast]
    M -->|No| O[Route via SignalR]
    O --> P[Edge Executes]
    P --> Q[Result Returned]
    Q --> R[Update Database]
    R --> S[Broadcast to Clients]
```

### Idempotency Implementation

**Database Schema**
```sql
CREATE TABLE Commands (
    Id UUID PRIMARY KEY,
    DeviceId VARCHAR(50) NOT NULL,
    IdempotencyKey VARCHAR(100) NOT NULL,
    CommandName VARCHAR(100) NOT NULL,
    Status VARCHAR(20) NOT NULL,
    Result TEXT NULL,
    CreatedAtUtc DATETIME NOT NULL,
    CompletedAtUtc DATETIME NULL,
    UNIQUE (DeviceId, IdempotencyKey)  -- Prevents duplicates
);
```

**Deduplication Logic**
```csharp
public async Task<CommandResult> SendCommandAsync(SendCommandRequest request)
{
    // Check if command with this idempotency key already exists
    var existing = await _context.Commands
        .FirstOrDefaultAsync(c => 
            c.DeviceId == request.DeviceId && 
            c.IdempotencyKey == request.IdempotencyKey);
    
    if (existing != null)
    {
        // Return cached result (idempotent)
        _logger.LogInformation("Idempotent command detected: {Key}", request.IdempotencyKey);
        _metrics.IncrementIdempotentHits();
        return MapToResult(existing);
    }
    
    // New command - proceed with execution
    var command = new Command
    {
        Id = Guid.NewGuid(),
        DeviceId = request.DeviceId,
        IdempotencyKey = request.IdempotencyKey,
        CommandName = request.CommandName,
        Status = CommandStatus.Pending,
        CreatedAtUtc = DateTime.UtcNow
    };
    
    _context.Commands.Add(command);
    await _context.SaveChangesAsync();
    
    // Enqueue for processing
    await _commandChannel.Writer.WriteAsync(command);
    
    return MapToResult(command);
}
```

### ETag-based Optimistic Concurrency

**Update Device with Concurrency Check**
```csharp
[HttpPut("{id}")]
public async Task<IActionResult> UpdateDevice(
    string id, 
    [FromBody] UpdateDeviceRequest request,
    [FromHeader(Name = "If-Match")] string? etag)
{
    if (string.IsNullOrEmpty(etag))
    {
        return BadRequest(new { error = "If-Match header required" });
    }
    
    var device = await _context.Devices.FindAsync(id);
    if (device == null) return NotFound();
    
    var currentEtag = Convert.ToBase64String(device.RowVersion);
    if (currentEtag != etag)
    {
        return StatusCode(412, new 
        { 
            error = "Precondition failed. Device was modified by another request.",
            currentEtag 
        });
    }
    
    device.Location = request.Location;
    device.Firmware = request.Firmware;
    
    try
    {
        await _context.SaveChangesAsync();
        return Ok(device);
    }
    catch (DbUpdateConcurrencyException)
    {
        return StatusCode(409, new { error = "Concurrency conflict" });
    }
}
```

---

## Resilience & Circuit Breakers

### Circuit Breaker State Machine

```
┌─────────┐  5 consecutive    ┌──────┐  10 seconds    ┌──────────┐
│ CLOSED  │──failures────────►│ OPEN │──elapsed──────►│ HALF-OPEN│
└─────────┘                   └──────┘                └──────────┘
     ▲                            │                         │
     │                            │                         │
     └────────────────────────────┴─────success─────────────┘
          (success)                      (1 success attempt)
```

### Implementation

```csharp
public class CircuitBreaker : ICircuitBreaker
{
    private CircuitState _state = CircuitState.Closed;
    private int _failureCount = 0;
    private DateTime _lastFailureTime;
    private readonly int _failureThreshold;
    private readonly TimeSpan _openDuration;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken token)
    {
        await _lock.WaitAsync(token);
        try
        {
            // Check if circuit should transition to Half-Open
            if (_state == CircuitState.Open && 
                DateTime.UtcNow - _lastFailureTime > _openDuration)
            {
                _logger.LogInformation("Circuit transitioning to Half-Open");
                _state = CircuitState.HalfOpen;
            }

            // Fail fast if circuit is open
            if (_state == CircuitState.Open)
            {
                throw new CircuitBreakerOpenException(
                    $"Circuit is open. Retry after {_openDuration.TotalSeconds}s");
            }
        }
        finally
        {
            _lock.Release();
        }

        try
        {
            var result = await action();
            RecordSuccess();
            return result;
        }
        catch (Exception ex)
        {
            RecordFailure();
            throw;
        }
    }

    public void RecordFailure()
    {
        _lock.Wait();
        try
        {
            _failureCount++;
            _lastFailureTime = DateTime.UtcNow;

            if (_failureCount >= _failureThreshold)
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
}
```

### Per-Device Circuit Breakers

Each device has its own circuit breaker instance to prevent cascading failures:

```csharp
public class CircuitBreakerFactory
{
    private readonly ConcurrentDictionary<string, ICircuitBreaker> _breakers = new();
    
    public ICircuitBreaker GetOrCreate(string deviceId)
    {
        return _breakers.GetOrAdd(deviceId, _ => new CircuitBreaker(
            failureThreshold: 5,
            openDuration: TimeSpan.FromSeconds(10),
            logger: _loggerFactory.CreateLogger<CircuitBreaker>()
        ));
    }
}
```

### Retry Policy with Exponential Backoff and Jitter

```csharp
public class RetryPolicy
{
    private static readonly int[] RetryDelaysMs = { 100, 300, 700 };
    private readonly Random _random = new();

    public async Task<T> ExecuteAsync<T>(
        Func<Task<T>> action,
        int maxAttempts,
        CancellationToken token)
    {
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            try
            {
                return await action();
            }
            catch (Exception ex) when (attempt < maxAttempts - 1)
            {
                var baseDelay = RetryDelaysMs[Math.Min(attempt, RetryDelaysMs.Length - 1)];
                var jitter = _random.Next(-baseDelay / 4, baseDelay / 4);
                var delay = baseDelay + jitter;
                
                _logger.LogWarning(ex, "Attempt {Attempt} failed. Retrying in {Delay}ms", 
                    attempt + 1, delay);
                
                await Task.Delay(delay, token);
            }
        }
        
        throw new MaxRetriesExceededException($"Failed after {maxAttempts} attempts");
    }
}
```

---

## Concurrency & Backpressure

### Bounded Channel Architecture

```csharp
public class CommandProcessingService : BackgroundService
{
    private readonly Channel<Command> _commandChannel;
    private readonly int _workerCount;
    private readonly CircuitBreakerFactory _circuitBreakerFactory;
    
    public CommandProcessingService(IConfiguration config)
    {
        var capacity = config.GetValue<int>("Workers:CommandChannelCapacity", 50);
        _commandChannel = Channel.CreateBounded<Command>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait // Backpressure on write
        });
        
        _workerCount = config.GetValue<int>("Workers:WorkerCount", 4);
    }
    
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Start N worker tasks
        var workers = Enumerable.Range(0, _workerCount)
            .Select(i => ProcessCommandsAsync(i, stoppingToken))
            .ToArray();
        
        await Task.WhenAll(workers);
    }
    
    private async Task ProcessCommandsAsync(int workerId, CancellationToken token)
    {
        await foreach (var command in _commandChannel.Reader.ReadAllAsync(token))
        {
            // Process command with circuit breaker and retry
            var circuitBreaker = _circuitBreakerFactory.GetOrCreate(command.DeviceId);
            
            try
            {
                await circuitBreaker.ExecuteAsync(async () =>
                {
                    await _retryPolicy.ExecuteAsync(
                        async () => await SendCommandToDeviceAsync(command),
                        maxAttempts: 3,
                        token);
                }, token);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Command {CommandId} failed permanently", command.Id);
                await MarkCommandAsFailedAsync(command.Id, ex.Message);
            }
        }
    }
}
```

### Backpressure Handling (HTTP 429)

```csharp
public async Task<IActionResult> SendCommand([FromBody] SendCommandRequest request)
{
    var command = CreateCommand(request);
    
    // Try to write to channel with timeout
    using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
    
    try
    {
        await _commandChannel.Writer.WriteAsync(command, cts.Token);
        return Accepted(new { commandId = command.Id });
    }
    catch (OperationCanceledException)
    {
        // Channel is full - apply backpressure
        _metrics.IncrementBackpressureEvents();
        
        Response.Headers["Retry-After"] = "5"; // Retry after 5 seconds
        return StatusCode(429, new 
        { 
            error = "Command queue is full. Please retry later.",
            retryAfterSeconds = 5
        });
    }
}
```

### Sharded Workers

Commands are distributed to workers using consistent hashing to ensure:
- Same device always processed by same worker (affinity)
- Even distribution across workers
- Minimal resharding when worker count changes

```csharp
public class WorkerSharding
{
    private readonly int _workerCount;
    
    public int GetWorkerShard(string deviceId)
    {
        // Use consistent hashing
        var hash = deviceId.GetHashCode();
        return Math.Abs(hash) % _workerCount;
    }
}

// Usage in channel reader
await foreach (var command in _commandChannel.Reader.ReadAllAsync(token))
{
    var targetShard = _sharding.GetWorkerShard(command.DeviceId);
    if (targetShard == myWorkerId)
    {
        await ProcessCommandAsync(command);
    }
}
```

---

## Protocol Adapter Architecture

### Adapter Interface

```csharp
public interface IDeviceProtocolAdapter
{
    Task ConnectAsync(Device device, CancellationToken token);
    Task<CommandResult> SendCommandAsync(Device device, Command command, CancellationToken token);
    IAsyncEnumerable<Telemetry> StreamTelemetryAsync(Device device, CancellationToken token);
    Task DisconnectAsync(Device device);
}
```

### Extron SIS Protocol Adapter

**Protocol Specification**:
- **Transport**: RS-232 Serial or Telnet (TCP port 23)
- **Baud Rate**: 9600, 8N1, No Flow Control
- **Command Format**: ASCII text, commands typically bracketed
- **Response Format**: Responses terminated with `]` character
- **Example Commands**:
  - `1*!` - Select input 1
  - `2*!` - Select input 2
  - `25V` - Set volume to 25
  - `I` - Query current input

**Implementation**:
```csharp
public class ExtronSISAdapter : IDeviceProtocolAdapter
{
    private TcpClient? _client;
    private NetworkStream? _stream;
    private readonly ILogger _logger;
    
    public async Task ConnectAsync(Device device, CancellationToken token)
    {
        // Parse device address (e.g., "tcp://192.168.1.100:23")
        var uri = new Uri(device.ConnectionString);
        
        _client = new TcpClient();
        await _client.ConnectAsync(uri.Host, uri.Port);
        _stream = _client.GetStream();
        
        // Extron devices send verbose messages - switch to terse mode
        await SendRawAsync("W3CV\r\n", token); // Verbose mode 3
        
        _logger.LogInformation("Connected to Extron device {DeviceId}", device.Id);
    }
    
    public async Task<CommandResult> SendCommandAsync(
        Device device, 
        Command command, 
        CancellationToken token)
    {
        var stopwatch = Stopwatch.StartNew();
        
        try
        {
            // Map generic command to Extron SIS command
            var sisCommand = MapToSISCommand(command);
            
            // Send command (e.g., "2*!\r\n")
            await SendRawAsync($"{sisCommand}\r\n", token);
            
            // Read response until ']' terminator
            var response = await ReadUntilTerminatorAsync(']', token);
            
            return new CommandResult
            {
                Success = true,
                Result = response,
                Latency = stopwatch.Elapsed,
                CorrelationId = command.CorrelationId ?? Guid.NewGuid().ToString()
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Extron SIS command failed for {DeviceId}", device.Id);
            return new CommandResult
            {
                Success = false,
                ErrorMessage = ex.Message,
                Latency = stopwatch.Elapsed
            };
        }
    }
    
    public async IAsyncEnumerable<Telemetry> StreamTelemetryAsync(
        Device device, 
        [EnumeratorCancellation] CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            // Query device status every 3 seconds
            await Task.Delay(TimeSpan.FromSeconds(3), token);
            
            // Query current input
            await SendRawAsync("I\r\n", token);
            var inputResponse = await ReadUntilTerminatorAsync(']', token);
            
            // Parse response (e.g., "In2 All")
            if (int.TryParse(Regex.Match(inputResponse, @"\d+").Value, out var inputNumber))
            {
                yield return new Telemetry
                {
                    DeviceId = device.Id,
                    TimestampUtc = DateTime.UtcNow,
                    MetricName = "CurrentInput",
                    Value = inputNumber
                };
            }
        }
    }
    
    private string MapToSISCommand(Command command)
    {
        return command.CommandName switch
        {
            "SwitchInput" => $"{command.Parameters}*!",
            "GetStatus" => "I",
            "SetVolume" => $"{command.Parameters}V",
            _ => throw new NotSupportedException($"Command {command.CommandName} not supported")
        };
    }
}
```

### Avocor Serial Protocol Adapter

**Protocol Specification**:
- **Transport**: RS-232 Serial
- **Baud Rate**: 9600, 8N1
- **Command Format**: Binary frames with header, command, data, checksum
- **Frame Structure**: `[Header 0xAA] [Cmd] [DataLen] [Data...] [Checksum]`
- **Checksum**: XOR of all bytes except header

**Example Commands**:
```
Power On:  AA 11 00 01 01 AD
Power Off: AA 11 00 01 00 AC
Input HDMI1: AA 14 00 01 11 C7
```

**Implementation**:
```csharp
public class AvocorSerialAdapter : IDeviceProtocolAdapter
{
    private SerialPort? _port;
    private const byte HEADER = 0xAA;
    private const byte CMD_POWER = 0x11;
    private const byte CMD_INPUT = 0x14;
    
    public async Task ConnectAsync(Device device, CancellationToken token)
    {
        // Parse COM port from device config (e.g., "COM3")
        _port = new SerialPort(device.ConnectionString, 9600, Parity.None, 8, StopBits.One);
        _port.Open();
        
        _logger.LogInformation("Connected to Avocor device on {Port}", device.ConnectionString);
    }
    
    public async Task<CommandResult> SendCommandAsync(
        Device device, 
        Command command, 
        CancellationToken token)
    {
        var stopwatch = Stopwatch.StartNew();
        
        try
        {
            // Build command frame
            var frame = BuildCommandFrame(command);
            
            // Send frame
            _port!.Write(frame, 0, frame.Length);
            
            // Read ACK response (timeout: 500ms)
            var response = await ReadResponseAsync(token);
            
            // Validate checksum
            if (!ValidateChecksum(response))
            {
                throw new InvalidDataException("Invalid checksum in response");
            }
            
            return new CommandResult
            {
                Success = response[2] == 0x00, // Status byte
                Result = BitConverter.ToString(response),
                Latency = stopwatch.Elapsed,
                CorrelationId = command.CorrelationId ?? Guid.NewGuid().ToString()
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Avocor serial command failed");
            return new CommandResult
            {
                Success = false,
                ErrorMessage = ex.Message,
                Latency = stopwatch.Elapsed
            };
        }
    }
    
    private byte[] BuildCommandFrame(Command command)
    {
        return command.CommandName switch
        {
            "PowerOn" => new byte[] { HEADER, CMD_POWER, 0x00, 0x01, 0x01, CalculateChecksum(CMD_POWER, 0x01) },
            "PowerOff" => new byte[] { HEADER, CMD_POWER, 0x00, 0x01, 0x00, CalculateChecksum(CMD_POWER, 0x00) },
            "SetInput" => BuildInputFrame(int.Parse(command.Parameters!)),
            _ => throw new NotSupportedException($"Command {command.CommandName} not supported")
        };
    }
    
    private byte CalculateChecksum(params byte[] data)
    {
        byte checksum = 0;
        foreach (var b in data)
        {
            checksum ^= b;
        }
        return checksum;
    }
}
```

### Adapter Registration

```csharp
// Startup.cs / Program.cs
services.AddSingleton<IDeviceProtocolAdapter, ExtronSISAdapter>();
services.AddSingleton<IDeviceProtocolAdapter, AvocorSerialAdapter>();
services.AddSingleton<IDeviceProtocolAdapter, SignalREdgeAdapter>();

services.AddSingleton<IProtocolAdapterFactory, ProtocolAdapterFactory>();

// Factory selects adapter based on device protocol
public class ProtocolAdapterFactory : IProtocolAdapterFactory
{
    public IDeviceProtocolAdapter GetAdapter(DeviceProtocol protocol)
    {
        return protocol switch
        {
            DeviceProtocol.TcpLine => _serviceProvider.GetRequiredService<ExtronSISAdapter>(),
            DeviceProtocol.HttpJson => _serviceProvider.GetRequiredService<AvocorSerialAdapter>(),
            DeviceProtocol.EdgeSignalR => _serviceProvider.GetRequiredService<SignalREdgeAdapter>(),
            _ => throw new NotSupportedException($"Protocol {protocol} not supported")
        };
    }
}
```

---

## Security Model

### API Key Authentication

**Middleware Implementation**:
```csharp
public class ApiKeyAuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IConfiguration _config;
    private const string API_KEY_HEADER = "X-Api-Key";
    
    public async Task InvokeAsync(HttpContext context)
    {
        // Skip auth for health checks
        if (context.Request.Path.StartsWithSegments("/health"))
        {
            await _next(context);
            return;
        }
        
        if (!context.Request.Headers.TryGetValue(API_KEY_HEADER, out var providedKey))
        {
            context.Response.StatusCode = 401;
            await context.Response.WriteAsJsonAsync(new { error = "API key required" });
            return;
        }
        
        var validKeys = _config.GetSection("ApiKeys").Get<Dictionary<string, string>>();
        if (!validKeys.Values.Contains(providedKey.ToString()))
        {
            context.Response.StatusCode = 403;
            await context.Response.WriteAsJsonAsync(new { error = "Invalid API key" });
            return;
        }
        
        await _next(context);
    }
}
```

**Configuration** (`appsettings.json`):
```json
{
  "ApiKeys": {
    "Operator1": "edgemonitor-operator-key-abc123",
    "Operator2": "edgemonitor-operator-key-def456",
    "DeviceAgent": "edgemonitor-device-key-xyz789"
  }
}
```

### SignalR Connection Authentication

```csharp
public class DeviceHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var apiKey = Context.GetHttpContext()?.Request.Headers["X-Api-Key"];
        if (!await _authService.ValidateApiKeyAsync(apiKey))
        {
            Context.Abort();
            return;
        }
        
        var deviceId = Context.GetHttpContext()?.Request.Headers["X-Device-Id"];
        await Groups.AddToGroupAsync(Context.ConnectionId, deviceId);
        
        await base.OnConnectedAsync();
    }
}
```

### Firewall Configuration Recommendations

**Required Outbound Rules (Edge Devices)**:
```
Source: Edge Device Network
Destination: Control Server IP
Port: 443 (HTTPS)
Protocol: TCP
Purpose: SignalR WebSocket connection
```

**Azure App Service Configuration**:
- Enable WebSockets in App Service settings
- Configure CORS for frontend origin
- Use Azure SignalR Service for scale-out with managed backplane
- Store API keys in Azure Key Vault

**Network Topology**:
```
┌─────────────────────────────────────────────────┐
│  Corporate Network (Behind Firewall/NAT)        │
│                                                 │
│  ┌──────────┐  ┌──────────┐  ┌──────────┐       │
│  │ Device 1 │  │ Device 2 │  │ Device N │       │
│  └────┬─────┘  └────┬─────┘  └─────┬────┘       │
│       │             │              │            │
│       └─────────────┴──────────────┘            │
│                     │                           │
│          ┌──────────▼──────────┐                │
│          │   Edge Agent Host   │                │
│          │  (SignalR Client)   │                │
│          └──────────┬──────────┘                │
│                     │                           │
└─────────────────────┼───────────────────────────┘
                      │ Outbound HTTPS
                      │ (Port 443)
                      ▼
          ┌───────────────────────┐
          │  Azure App Service    │
          │  (Control Server)     │
          └───────────────────────┘
```

---

## Database Schema

### Entity Relationship Diagram

```mermaid
erDiagram
    DEVICES ||--o{ COMMANDS : "has many"
    DEVICES ||--o{ TELEMETRY_ENTRIES : "has many"
    
    DEVICES {
        string Id PK
        string Name
        int Type
        int Protocol
        string Capabilities
        int Status
        datetime LastSeenUtc
        string Firmware
        string Location
        byte[] RowVersion
    }
    
    COMMANDS {
        uuid Id PK
        string DeviceId FK
        string IdempotencyKey
        string CommandName
        string Parameters
        int Status
        datetime CreatedAtUtc
        datetime CompletedAtUtc
        string Result
        string ErrorMessage
        string CorrelationId
        int RetryCount
    }
    
    TELEMETRY_ENTRIES {
        uuid Id PK
        string DeviceId FK
        datetime TimestampUtc
        string MetricName
        double Value
        string Unit
        string AdditionalData
    }
```

### Indexes

**Performance Optimizations**:
```sql
-- Device lookup by status
CREATE INDEX IX_Devices_Status ON Devices(Status);

-- Device lookup by type
CREATE INDEX IX_Devices_Type ON Devices(Type);

-- Command deduplication
CREATE UNIQUE INDEX IX_Commands_Idempotency 
    ON Commands(DeviceId, IdempotencyKey);

-- Command status queries
CREATE INDEX IX_Commands_Status ON Commands(Status);

-- Time-series telemetry queries
CREATE INDEX IX_Telemetry_DeviceTime 
    ON TelemetryEntries(DeviceId, TimestampUtc DESC);
```

### Data Retention

**Telemetry Cleanup Job**:
```csharp
public class TelemetryCleanupService : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
            
            // Keep only latest 50 entries per device
            var devicesToClean = await _context.Devices
                .Select(d => d.Id)
                .ToListAsync(stoppingToken);
            
            foreach (var deviceId in devicesToClean)
            {
                var entriesToDelete = _context.TelemetryEntries
                    .Where(t => t.DeviceId == deviceId)
                    .OrderByDescending(t => t.TimestampUtc)
                    .Skip(50);
                
                _context.TelemetryEntries.RemoveRange(entriesToDelete);
            }
            
            await _context.SaveChangesAsync(stoppingToken);
            _logger.LogInformation("Telemetry cleanup completed");
        }
    }
}
```

---

## Deployment Architecture

### Azure Deployment (Production)

```
┌───────────────────────────────────────────────────┐
│            Azure Front Door (Global CDN)          │
│              SSL Termination, WAF                 │
└────────────────────┬──────────────────────────────┘
                     │
        ┌────────────┴────────────┐
        │                         │
┌───────▼────────┐       ┌────────▼────────┐
│  App Service   │       │  App Service    │
│  (Region 1)    │       │  (Region 2)     │
│  • API         │       │  • API          │
│  • SignalR     │       │  • SignalR      │
└───┬────────────┘       └────────┬────────┘
    │                             │
    └──────────┬──────────────────┘
               │
    ┌──────────▼──────────┐
    │  Azure SignalR      │
    │  Service (Backplane)│
    └─────────────────────┘
               │
    ┌──────────▼──────────┐
    │  Azure SQL Database │
    │  (Geo-Replicated)   │
    └─────────────────────┘
               │
    ┌──────────▼──────────┐
    │ Application Insights│
    │ (Monitoring/Logs)   │
    └─────────────────────┘
```

**Scaling Strategy**:
- **App Service**: Scale out to 3-10 instances based on CPU/memory
- **SignalR Service**: Standard tier with auto-scaling
- **Database**: S3 tier minimum, scale up for production load
- **CDN**: Azure Front Door for global distribution

### Kubernetes Deployment (Alternative)

```yaml
apiVersion: apps/v1
kind: Deployment
metadata:
  name: edgemonitor-api
spec:
  replicas: 3
  selector:
    matchLabels:
      app: edgemonitor-api
  template:
    metadata:
      labels:
        app: edgemonitor-api
    spec:
      containers:
      - name: api
        image: edgemonitor-api:latest
        ports:
        - containerPort: 5130
        env:
        - name: ASPNETCORE_ENVIRONMENT
          value: "Production"
        - name: ConnectionStrings__DefaultConnection
          valueFrom:
            secretKeyRef:
              name: db-connection
              key: connectionString
        resources:
          requests:
            memory: "256Mi"
            cpu: "250m"
          limits:
            memory: "512Mi"
            cpu: "500m"
        livenessProbe:
          httpGet:
            path: /health
            port: 5130
          initialDelaySeconds: 10
          periodSeconds: 30
        readinessProbe:
          httpGet:
            path: /health
            port: 5130
          initialDelaySeconds: 5
          periodSeconds: 10
---
apiVersion: autoscaling/v2
kind: HorizontalPodAutoscaler
metadata:
  name: edgemonitor-api-hpa
spec:
  scaleTargetRef:
    apiVersion: apps/v1
    kind: Deployment
    name: edgemonitor-api
  minReplicas: 3
  maxReplicas: 10
  metrics:
  - type: Resource
    resource:
      name: cpu
      target:
        type: Utilization
        averageUtilization: 70
```

---

## Observability

### Structured Logging (Serilog)

```csharp
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithMachineName()
    .Enrich.WithEnvironmentName()
    .WriteTo.Console(new CompactJsonFormatter())
    .WriteTo.File(
        new CompactJsonFormatter(),
        "logs/edgemonitor-.log",
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 7)
    .CreateLogger();
```

### Custom Metrics

```csharp
public class MetricsService
{
    private long _commandLatencyP95;
    private long _telemetryRate;
    private int _reconnects;
    private int _circuitBreakersOpen;
    
    public object GetMetrics()
    {
        return new
        {
            command_latency_p95 = _commandLatencyP95,
            telemetry_rate = _telemetryRate,
            reconnects = _reconnects,
            circuit_breakers_open = _circuitBreakersOpen,
            timestamp = DateTime.UtcNow
        };
    }
}
```

### OpenTelemetry Tracing

```csharp
services.AddOpenTelemetry()
    .WithTracing(builder =>
    {
        builder
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddSource("EdgeMonitor.Commands")
            .AddConsoleExporter();
    });

// Usage in command handler
using var activity = ActivitySource.StartActivity("ProcessCommand");
activity?.SetTag("device.id", command.DeviceId);
activity?.SetTag("command.name", command.CommandName);
```
