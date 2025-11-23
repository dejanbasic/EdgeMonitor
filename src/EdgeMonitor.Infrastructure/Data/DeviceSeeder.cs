using EdgeMonitor.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EdgeMonitor.Infrastructure.Data;

public static class DeviceSeeder
{
    public static async Task SeedAsync(ApplicationDbContext context)
    {
        if (await context.Devices.AnyAsync())
        {
            return; // Already seeded
        }

        var devices = new List<Device>
        {
            new() { Id = "device-01", Name = "DisplayWall-A1", Type = DeviceType.Display, Protocol = DeviceProtocol.EdgeSignalR, 
                Capabilities = new List<string> { "Ping", "GetStatus", "Reboot", "SetPower" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.2.3", Location = "ControlRoomA" },
            
            new() { Id = "device-02", Name = "DisplayWall-A2", Type = DeviceType.Display, Protocol = DeviceProtocol.EdgeSignalR, 
                Capabilities = new List<string> { "Ping", "GetStatus", "Reboot", "SetPower" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.2.3", Location = "ControlRoomA" },
            
            new() { Id = "device-03", Name = "Codec-B1", Type = DeviceType.Codec, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "StartCall", "EndCall" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v2.1.0", Location = "ControlRoomB" },
            
            new() { Id = "device-04", Name = "Switcher-Main", Type = DeviceType.Switcher, Protocol = DeviceProtocol.TcpLine, 
                Capabilities = new List<string> { "Ping", "GetStatus", "SwitchInput", "GetInputStatus" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v3.0.1", Location = "ControlRoomA" },
            
            new() { Id = "device-05", Name = "TempSensor-A1", Type = DeviceType.Sensor, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "GetTemperature" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.0.5", Location = "ControlRoomA" },
            
            new() { Id = "device-06", Name = "DisplayWall-B1", Type = DeviceType.Display, Protocol = DeviceProtocol.EdgeSignalR, 
                Capabilities = new List<string> { "Ping", "GetStatus", "Reboot", "SetPower" }, Status = DeviceStatus.Offline, 
                LastSeenUtc = DateTime.UtcNow.AddMinutes(-45), Firmware = "v1.2.2", Location = "ControlRoomB" },
            
            new() { Id = "device-07", Name = "Codec-C1", Type = DeviceType.Codec, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "StartCall", "EndCall" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v2.1.0", Location = "ControlRoomC" },
            
            new() { Id = "device-08", Name = "Switcher-B", Type = DeviceType.Switcher, Protocol = DeviceProtocol.TcpLine, 
                Capabilities = new List<string> { "Ping", "GetStatus", "SwitchInput" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v3.0.1", Location = "ControlRoomB" },
            
            new() { Id = "device-09", Name = "TempSensor-B1", Type = DeviceType.Sensor, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "GetTemperature" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.0.5", Location = "ControlRoomB" },
            
            new() { Id = "device-10", Name = "DisplayWall-C1", Type = DeviceType.Display, Protocol = DeviceProtocol.EdgeSignalR, 
                Capabilities = new List<string> { "Ping", "GetStatus", "Reboot", "SetPower" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.2.4", Location = "ControlRoomC" },
            
            new() { Id = "device-11", Name = "DisplayWall-C2", Type = DeviceType.Display, Protocol = DeviceProtocol.EdgeSignalR, 
                Capabilities = new List<string> { "Ping", "GetStatus", "Reboot", "SetPower" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.2.4", Location = "ControlRoomC" },
            
            new() { Id = "device-12", Name = "Codec-A1", Type = DeviceType.Codec, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "StartCall", "EndCall", "Mute" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v2.2.0", Location = "ControlRoomA" },
            
            new() { Id = "device-13", Name = "Switcher-C", Type = DeviceType.Switcher, Protocol = DeviceProtocol.TcpLine, 
                Capabilities = new List<string> { "Ping", "GetStatus", "SwitchInput", "GetInputStatus" }, Status = DeviceStatus.Degraded, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v2.9.8", Location = "ControlRoomC" },
            
            new() { Id = "device-14", Name = "TempSensor-C1", Type = DeviceType.Sensor, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "GetTemperature", "GetHumidity" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.1.0", Location = "ControlRoomC" },
            
            new() { Id = "device-15", Name = "DisplayWall-D1", Type = DeviceType.Display, Protocol = DeviceProtocol.EdgeSignalR, 
                Capabilities = new List<string> { "Ping", "GetStatus", "Reboot" }, Status = DeviceStatus.Offline, 
                LastSeenUtc = DateTime.UtcNow.AddHours(-2), Firmware = "v1.1.9", Location = "ControlRoomD" },
            
            new() { Id = "device-16", Name = "Codec-D1", Type = DeviceType.Codec, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "StartCall" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v2.0.5", Location = "ControlRoomD" },
            
            new() { Id = "device-17", Name = "Switcher-D", Type = DeviceType.Switcher, Protocol = DeviceProtocol.TcpLine, 
                Capabilities = new List<string> { "Ping", "GetStatus", "SwitchInput" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v3.0.0", Location = "ControlRoomD" },
            
            new() { Id = "device-18", Name = "TempSensor-D1", Type = DeviceType.Sensor, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "GetTemperature" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.0.5", Location = "ControlRoomD" },
            
            new() { Id = "device-19", Name = "DisplayWall-E1", Type = DeviceType.Display, Protocol = DeviceProtocol.EdgeSignalR, 
                Capabilities = new List<string> { "Ping", "GetStatus", "Reboot", "SetPower" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.3.0", Location = "ControlRoomE" },
            
            new() { Id = "device-20", Name = "Codec-E1", Type = DeviceType.Codec, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "StartCall", "EndCall" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v2.1.0", Location = "ControlRoomE" },
            
            new() { Id = "device-21", Name = "Switcher-E", Type = DeviceType.Switcher, Protocol = DeviceProtocol.TcpLine, 
                Capabilities = new List<string> { "Ping", "GetStatus", "SwitchInput" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v3.0.1", Location = "ControlRoomE" },
            
            new() { Id = "device-22", Name = "TempSensor-E1", Type = DeviceType.Sensor, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "GetTemperature" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.0.6", Location = "ControlRoomE" },
            
            new() { Id = "device-23", Name = "DisplayWall-F1", Type = DeviceType.Display, Protocol = DeviceProtocol.EdgeSignalR, 
                Capabilities = new List<string> { "Ping", "GetStatus", "Reboot", "SetPower" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v1.2.3", Location = "ControlRoomF" },
            
            new() { Id = "device-24", Name = "Codec-F1", Type = DeviceType.Codec, Protocol = DeviceProtocol.HttpJson, 
                Capabilities = new List<string> { "Ping", "GetStatus", "StartCall", "EndCall" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v2.1.1", Location = "ControlRoomF" },
            
            new() { Id = "device-25", Name = "Switcher-F", Type = DeviceType.Switcher, Protocol = DeviceProtocol.TcpLine, 
                Capabilities = new List<string> { "Ping", "GetStatus", "SwitchInput", "GetInputStatus" }, Status = DeviceStatus.Online, 
                LastSeenUtc = DateTime.UtcNow, Firmware = "v3.0.1", Location = "ControlRoomF" }
        };

        // EF Core will automatically generate RowVersion values on insert
        await context.Devices.AddRangeAsync(devices);
        await context.SaveChangesAsync();
    }
}
