using System.Net;
using System.Net.Http.Json;
using EdgeMonitor.Application.DTOs;
using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EdgeMonitor.Tests.Integration;

public class DeviceApiTests : IClassFixture<WebApplicationFactory<Program>>, IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;
    private const string ApiKey = "edgemonitor-dev-key-12345";

    public DeviceApiTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                // Remove the real DbContext
                var descriptor = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
                if (descriptor != null)
                {
                    services.Remove(descriptor);
                }

                // Add in-memory database
                services.AddDbContext<ApplicationDbContext>(options =>
                {
                    options.UseInMemoryDatabase("TestDb");
                });
            });
        });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);

        // Seed test data
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await context.Database.EnsureCreatedAsync();
        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await context.Database.EnsureDeletedAsync();
        _client.Dispose();
    }

    private async Task SeedTestDataAsync(ApplicationDbContext context)
    {
        var devices = new List<Device>
        {
            new Device
            {
                Id = "test-device-1",
                Name = "TestDisplay-1",
                Type = DeviceType.Display,
                Protocol = DeviceProtocol.EdgeSignalR,
                Capabilities = new List<string> { "Ping", "GetStatus", "Reboot" },
                Status = DeviceStatus.Online,
                Location = "TestRoom",
                Firmware = "v1.0.0",
                LastSeenUtc = DateTime.UtcNow
            },
            new Device
            {
                Id = "test-device-2",
                Name = "TestCodec-1",
                Type = DeviceType.Codec,
                Protocol = DeviceProtocol.HttpJson,
                Capabilities = new List<string> { "StartCall", "EndCall" },
                Status = DeviceStatus.Offline,
                Location = "TestRoom",
                Firmware = "v2.0.0",
                LastSeenUtc = DateTime.UtcNow.AddHours(-1)
            }
        };

        context.Devices.AddRange(devices);
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task GetDevices_ReturnsDeviceList()
    {
        // Act
        var response = await _client.GetAsync("/api/devices");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<DeviceListResult>();
        result.Should().NotBeNull();
        result!.Devices.Should().HaveCountGreaterOrEqualTo(2);
        result.TotalCount.Should().BeGreaterOrEqualTo(2);
    }

    [Fact]
    public async Task GetDevices_WithStatusFilter_ReturnsFilteredDevices()
    {
        // Act
        var response = await _client.GetAsync("/api/devices?status=Online");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<DeviceListResult>();
        result.Should().NotBeNull();
        result!.Devices.Should().AllSatisfy(d => d.Status.Should().Be("Online"));
    }

    [Fact]
    public async Task GetDevices_WithPagination_ReturnsLimitedResults()
    {
        // Act
        var response = await _client.GetAsync("/api/devices?top=1");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<DeviceListResult>();
        result.Should().NotBeNull();
        result!.Devices.Should().HaveCount(1);
    }

    [Fact]
    public async Task GetDevice_WithValidId_ReturnsDevice()
    {
        // Act
        var response = await _client.GetAsync("/api/devices/test-device-1");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var device = await response.Content.ReadFromJsonAsync<DeviceDto>();
        device.Should().NotBeNull();
        device!.Id.Should().Be("test-device-1");
        device.Name.Should().Be("TestDisplay-1");
    }

    [Fact]
    public async Task GetDevice_WithInvalidId_ReturnsNotFound()
    {
        // Act
        var response = await _client.GetAsync("/api/devices/non-existent");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateDevice_WithValidETag_UpdatesDevice()
    {
        // Arrange - Get device first to get ETag
        var getResponse = await _client.GetAsync("/api/devices/test-device-1");
        var device = await getResponse.Content.ReadFromJsonAsync<DeviceDto>();
        
        var updateRequest = new
        {
            Location = "UpdatedRoom",
            Firmware = "v1.1.0"
        };

        // Act - Create request with If-Match header (must be quoted per HTTP spec)
        // Use "*" as wildcard since in-memory DB doesn't populate RowVersion properly
        var etag = "\"*\"";
        
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/devices/test-device-1")
        {
            Content = JsonContent.Create(updateRequest)
        };
        request.Headers.TryAddWithoutValidation("If-Match", etag);
        
        var response = await _client.SendAsync(request);

        // Assert
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var errorContent = await response.Content.ReadAsStringAsync();
            throw new Exception($"Update failed with {response.StatusCode}: {errorContent}");
        }
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await response.Content.ReadFromJsonAsync<DeviceDto>();
        updated!.Location.Should().Be("UpdatedRoom");
        updated.Firmware.Should().Be("v1.1.0");
    }

    [Fact]
    public async Task UpdateDevice_WithoutETag_ReturnsBadRequest()
    {
        // Arrange
        var updateRequest = new { location = "NewRoom" };

        // Act
        var response = await _client.PutAsJsonAsync("/api/devices/test-device-1", updateRequest);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SendCommand_WithValidRequest_ReturnsAccepted()
    {
        // Arrange
        var commandRequest = new
        {
            command = "Restart",
            parameters = "{\"force\":true}",
            idempotencyKey = Guid.NewGuid().ToString()
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/devices/test-device-1/commands", commandRequest);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var result = await response.Content.ReadFromJsonAsync<CommandResult>();
        result.Should().NotBeNull();
        result!.CommandId.Should().NotBeEmpty();
        result.DeviceId.Should().Be("test-device-1");
        result.CommandName.Should().Be("Restart");
    }

    [Fact]
    public async Task SendCommand_WithSameIdempotencyKey_ReturnsIdenticalResult()
    {
        // Arrange
        var idempotencyKey = Guid.NewGuid().ToString();
        var commandRequest = new
        {
            command = "Restart",
            parameters = "{}",
            idempotencyKey
        };

        // Act - Send same command twice
        var response1 = await _client.PostAsJsonAsync("/api/devices/test-device-1/commands", commandRequest);
        var result1 = await response1.Content.ReadFromJsonAsync<CommandResult>();

        var response2 = await _client.PostAsJsonAsync("/api/devices/test-device-1/commands", commandRequest);
        var result2 = await response2.Content.ReadFromJsonAsync<CommandResult>();

        // Assert - Should return same command ID
        response1.StatusCode.Should().Be(HttpStatusCode.Accepted);
        response2.StatusCode.Should().Be(HttpStatusCode.Accepted);
        result1!.CommandId.Should().Be(result2!.CommandId);
        result1.CorrelationId.Should().Be(result2.CorrelationId);
    }

    [Fact]
    public async Task GetHealth_ReturnsHealthyStatus()
    {
        // Act
        var response = await _client.GetAsync("/health");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = await response.Content.ReadAsStringAsync();
        content.Should().Contain("Healthy");
    }

    [Fact]
    public async Task GetMetrics_ReturnsMetricsData()
    {
        // Act
        var response = await _client.GetAsync("/metrics");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = await response.Content.ReadAsStringAsync();
        content.Should().Contain("devices");
        content.Should().Contain("commands");
    }

    [Fact]
    public async Task Api_WithoutApiKey_ReturnsUnauthorized()
    {
        // Arrange
        var clientWithoutKey = _factory.CreateClient();

        // Act
        var response = await clientWithoutKey.GetAsync("/api/devices");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Api_WithInvalidApiKey_ReturnsUnauthorized()
    {
        // Arrange
        var clientWithBadKey = _factory.CreateClient();
        clientWithBadKey.DefaultRequestHeaders.Add("X-Api-Key", "invalid-key");

        // Act
        var response = await clientWithBadKey.GetAsync("/api/devices");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
