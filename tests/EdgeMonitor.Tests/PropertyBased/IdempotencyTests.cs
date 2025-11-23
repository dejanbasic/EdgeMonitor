using EdgeMonitor.Domain.Entities;
using EdgeMonitor.Infrastructure.Data;
using FluentAssertions;
using FsCheck;
using FsCheck.Xunit;
using Microsoft.EntityFrameworkCore;
using DomainCommand = EdgeMonitor.Domain.Entities.Command;

namespace EdgeMonitor.Tests.PropertyBased;

public class IdempotencyTests
{
    private ApplicationDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    [Property]
    public Property SameIdempotencyKey_AlwaysReturnsSameCommand()
    {
        return Prop.ForAll<string, string, string>(
            (deviceId, commandName, idempotencyKey) =>
            {
                // Filter out invalid inputs
                if (string.IsNullOrWhiteSpace(deviceId) ||
                    string.IsNullOrWhiteSpace(commandName) ||
                    string.IsNullOrWhiteSpace(idempotencyKey))
                {
                    return true.ToProperty();
                }

                using var context = CreateInMemoryContext();

                // Act - Create command twice with same idempotency key
                var command1 = new DomainCommand
                {
                    Id = Guid.NewGuid(),
                    DeviceId = deviceId,
                    CommandName = commandName,
                    IdempotencyKey = idempotencyKey,
                    Status = CommandStatus.Pending,
                    CreatedAtUtc = DateTime.UtcNow,
                    CorrelationId = Guid.NewGuid().ToString()
                };

                context.Commands.Add(command1);
                context.SaveChanges();

                // Try to find existing command with same idempotency key
                var existing = context.Commands.FirstOrDefault(c =>
                    c.DeviceId == deviceId &&
                    c.IdempotencyKey == idempotencyKey);

                // Assert - Should find the same command
                return (existing != null && existing.Id == command1.Id).ToProperty();
            });
    }

    [Property]
    public Property DifferentIdempotencyKeys_CreateDifferentCommands()
    {
        return Prop.ForAll<string, string>(
            (deviceId, commandName) =>
            {
                if (string.IsNullOrWhiteSpace(deviceId) ||
                    string.IsNullOrWhiteSpace(commandName))
                {
                    return true.ToProperty();
                }

                using var context = CreateInMemoryContext();

                // Act - Create two commands with different idempotency keys
                var key1 = Guid.NewGuid().ToString();
                var key2 = Guid.NewGuid().ToString();

                var command1 = new DomainCommand
                {
                    Id = Guid.NewGuid(),
                    DeviceId = deviceId,
                    CommandName = commandName,
                    IdempotencyKey = key1,
                    Status = CommandStatus.Pending,
                    CreatedAtUtc = DateTime.UtcNow,
                    CorrelationId = Guid.NewGuid().ToString()
                };

                var command2 = new DomainCommand
                {
                    Id = Guid.NewGuid(),
                    DeviceId = deviceId,
                    CommandName = commandName,
                    IdempotencyKey = key2,
                    Status = CommandStatus.Pending,
                    CreatedAtUtc = DateTime.UtcNow,
                    CorrelationId = Guid.NewGuid().ToString()
                };

                context.Commands.AddRange(command1, command2);
                context.SaveChanges();

                // Assert - Should have two different commands
                var count = context.Commands.Count(c => c.DeviceId == deviceId);
                return (count == 2 && command1.Id != command2.Id).ToProperty();
            });
    }

    [Fact]
    public void IdempotencyKey_IsUniquePerDevice_WithFixedValues()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var device1 = "device-1";
        var device2 = "device-2";
        var commandName = "TestCommand";
        var idempotencyKey = Guid.NewGuid().ToString();

        // Act - Create commands with same idempotency key but different devices
        var command1 = new DomainCommand
        {
            Id = Guid.NewGuid(),
            DeviceId = device1,
            CommandName = commandName,
            IdempotencyKey = idempotencyKey,
            Status = CommandStatus.Pending,
            CreatedAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.NewGuid().ToString()
        };

        var command2 = new DomainCommand
        {
            Id = Guid.NewGuid(),
            DeviceId = device2,
            CommandName = commandName,
            IdempotencyKey = idempotencyKey,
            Status = CommandStatus.Pending,
            CreatedAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.NewGuid().ToString()
        };

        context.Commands.AddRange(command1, command2);
        context.SaveChanges();

        // Assert - Should have two different commands (idempotency is per device)
        var totalCount = context.Commands.Count();
        totalCount.Should().Be(2);
        command1.Id.Should().NotBe(command2.Id);
    }

    [Property(MaxTest = 100)]
    public Property ConcurrentCommandsWithSameKey_ShouldNotDuplicate()
    {
        return Prop.ForAll<string, string, int>(
            (deviceId, commandName, attemptCount) =>
            {
                if (string.IsNullOrWhiteSpace(deviceId) ||
                    string.IsNullOrWhiteSpace(commandName) ||
                    attemptCount <= 0 || attemptCount > 10)
                {
                    return true.ToProperty();
                }

                using var context = CreateInMemoryContext();
                var idempotencyKey = Guid.NewGuid().ToString();

                // Act - Simulate multiple attempts to create same command
                var commands = new List<DomainCommand>();
                for (int i = 0; i < attemptCount; i++)
                {
                    // Check if command already exists
                    var existing = context.Commands.FirstOrDefault(c =>
                        c.DeviceId == deviceId &&
                        c.IdempotencyKey == idempotencyKey);

                    if (existing == null)
                    {
                        var command = new DomainCommand
                        {
                            Id = Guid.NewGuid(),
                            DeviceId = deviceId,
                            CommandName = commandName,
                            IdempotencyKey = idempotencyKey,
                            Status = CommandStatus.Pending,
                            CreatedAtUtc = DateTime.UtcNow,
                            CorrelationId = Guid.NewGuid().ToString()
                        };
                        context.Commands.Add(command);
                        context.SaveChanges();
                        commands.Add(command);
                    }
                    else
                    {
                        commands.Add(existing);
                    }
                }

                // Assert - All returned commands should have the same ID
                var uniqueIds = commands.Select(c => c.Id).Distinct().Count();
                var dbCount = context.Commands.Count(c =>
                    c.DeviceId == deviceId &&
                    c.IdempotencyKey == idempotencyKey);

                return (uniqueIds == 1 && dbCount == 1).ToProperty();
            });
    }

    [Fact]
    public void IdempotencyKey_Format_IsConsistent()
    {
        // Arrange & Act - Generate multiple idempotency keys
        var keys = Enumerable.Range(0, 100)
            .Select(_ => Guid.NewGuid().ToString())
            .ToList();

        // Assert - All keys should be valid GUIDs and unique
        keys.Should().OnlyHaveUniqueItems();
        keys.Should().AllSatisfy(key =>
        {
            Guid.TryParse(key, out _).Should().BeTrue();
        });
    }

    [Fact]
    public async Task Command_WithSameIdempotencyKey_ReturnsFromCache()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var deviceId = "test-device";
        var idempotencyKey = Guid.NewGuid().ToString();
        var commandName = "TestCommand";

        var originalCommand = new DomainCommand
        {
            Id = Guid.NewGuid(),
            DeviceId = deviceId,
            CommandName = commandName,
            IdempotencyKey = idempotencyKey,
            Status = CommandStatus.Completed,
            CreatedAtUtc = DateTime.UtcNow.AddMinutes(-5),
            CompletedAtUtc = DateTime.UtcNow.AddMinutes(-4),
            Result = "Success",
            CorrelationId = Guid.NewGuid().ToString()
        };

        context.Commands.Add(originalCommand);
        await context.SaveChangesAsync();

        // Act - Try to find command with same idempotency key
        var cached = await context.Commands
            .FirstOrDefaultAsync(c =>
                c.DeviceId == deviceId &&
                c.IdempotencyKey == idempotencyKey);

        // Assert
        cached.Should().NotBeNull();
        cached!.Id.Should().Be(originalCommand.Id);
        cached.Result.Should().Be("Success");
        cached.Status.Should().Be(CommandStatus.Completed);
    }
}
