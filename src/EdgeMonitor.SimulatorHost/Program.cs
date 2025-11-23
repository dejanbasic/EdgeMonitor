using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Infrastructure.Data;
using EdgeMonitor.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

Console.WriteLine("🤖 EdgeMonitor Device Simulator Host");
Console.WriteLine("=====================================");
Console.WriteLine();

// Configuration
const string serverUrl = "http://localhost:5130";
const string apiKey = "edgemonitor-dev-key-12345";
const int deviceCount = 5; // Simulate 5 devices

// Get devices from database
// Find the solution root by looking for the src directory
var currentDir = AppContext.BaseDirectory;
var solutionRoot = currentDir;
while (solutionRoot != null && !Directory.Exists(Path.Combine(solutionRoot, "src", "EdgeMonitor.Api")))
{
    solutionRoot = Directory.GetParent(solutionRoot)?.FullName;
}

if (solutionRoot == null)
{
    Console.WriteLine("❌ Could not find solution root directory");
    return;
}

var dbPath = Path.Combine(solutionRoot, "src", "EdgeMonitor.Api", "edgemonitor.db");
var connectionString = $"Data Source={dbPath}";

Console.WriteLine($"📁 Database: {dbPath}");
Console.WriteLine($"🔗 Server: {serverUrl}");
Console.WriteLine($"🔑 API Key: {apiKey}");
Console.WriteLine($"📊 Simulating {deviceCount} devices");
Console.WriteLine();

var options = new DbContextOptionsBuilder<ApplicationDbContext>()
    .UseSqlite(connectionString)
    .Options;

using var context = new ApplicationDbContext(options);

// First, check if database exists
if (!File.Exists(dbPath))
{
    Console.WriteLine($"❌ Database file not found at: {dbPath}");
    return;
}

Console.WriteLine($"✅ Database file found");

// Check total device count
var totalDevices = await context.Devices.CountAsync();
Console.WriteLine($"📊 Total devices in database: {totalDevices}");

// Check online devices count
var onlineDeviceCount = await context.Devices.CountAsync(d => d.Status == DeviceStatus.Online);
Console.WriteLine($"🟢 Online devices: {onlineDeviceCount}");

// Get first N devices to simulate (any status, we'll set them to Online)
var devices = await context.Devices
    .OrderBy(d => d.Id)
    .Take(deviceCount)
    .ToListAsync();

if (devices.Count == 0)
{
    Console.WriteLine("❌ No devices found in database. Please ensure the API has seeded the database.");
    return;
}

// Set devices to Online
foreach (var device in devices)
{
    device.Status = DeviceStatus.Online;
    device.LastSeenUtc = DateTime.UtcNow;
}
await context.SaveChangesAsync();
Console.WriteLine($"✅ Set {devices.Count} devices to Online status");
Console.WriteLine();

Console.WriteLine($"✅ Found {devices.Count} devices to simulate:");
foreach (var device in devices)
{
    Console.WriteLine($"   • {device.Name} ({device.Type}) - {device.Id}");
}
Console.WriteLine();

// Create logger factory
using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder
        .SetMinimumLevel(LogLevel.Debug)
        .AddConsole()
        .AddFilter("EdgeMonitor.SignalR.EdgeAgentSimulator", LogLevel.Debug);
});

// Create simulators
var simulators = new List<EdgeAgentSimulator>();
foreach (var device in devices)
{
    var logger = loggerFactory.CreateLogger<EdgeAgentSimulator>();
    var simulator = new EdgeAgentSimulator(device, serverUrl, apiKey, logger);
    simulators.Add(simulator);
}

// Start all simulators
Console.WriteLine("🚀 Starting simulators...");
var cts = new CancellationTokenSource();

try
{
    foreach (var simulator in simulators)
    {
        await simulator.StartAsync(cts.Token);
        await Task.Delay(500); // Stagger connections
    }

    Console.WriteLine();
    Console.WriteLine("✅ All simulators started successfully!");
    Console.WriteLine("📡 Devices are now sending telemetry every 1-4 seconds");
    Console.WriteLine("💓 Heartbeats sent every 5 seconds");
    Console.WriteLine();
    Console.WriteLine("Press Ctrl+C to stop...");
    Console.WriteLine();

    // Wait for cancellation
    Console.CancelKeyPress += (sender, e) =>
    {
        e.Cancel = true;
        cts.Cancel();
    };

    await Task.Delay(Timeout.Infinite, cts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine();
    Console.WriteLine("🛑 Shutting down simulators...");
}
catch (Exception ex)
{
    Console.WriteLine();
    Console.WriteLine($"❌ Error: {ex.Message}");
}
finally
{
    // Stop all simulators
    foreach (var simulator in simulators)
    {
        try
        {
            await simulator.StopAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"⚠️  Error stopping simulator: {ex.Message}");
        }
    }

    Console.WriteLine("✅ All simulators stopped");
}
