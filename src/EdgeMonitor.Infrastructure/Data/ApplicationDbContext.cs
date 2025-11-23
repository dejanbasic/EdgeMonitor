using EdgeMonitor.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EdgeMonitor.Infrastructure.Data;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Command> Commands => Set<Command>();
    public DbSet<TelemetryEntry> TelemetryEntries => Set<TelemetryEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Device configuration
        modelBuilder.Entity<Device>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasMaxLength(50);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Firmware).HasMaxLength(50);
            entity.Property(e => e.Location).HasMaxLength(200);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsRequired(false)
                .HasDefaultValue(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 });
            
            entity.Property(e => e.Capabilities)
                .HasConversion(
                    v => string.Join(',', v),
                    v => v.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList());

            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.Type);
        });

        // Command configuration
        modelBuilder.Entity<Command>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DeviceId).IsRequired().HasMaxLength(50);
            entity.Property(e => e.IdempotencyKey).IsRequired().HasMaxLength(100);
            entity.Property(e => e.CommandName).IsRequired().HasMaxLength(100);
            entity.Property(e => e.CorrelationId).HasMaxLength(100);

            entity.HasOne(e => e.Device)
                .WithMany(d => d.Commands)
                .HasForeignKey(e => e.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.CreatedAtUtc);
        });

        // TelemetryEntry configuration
        modelBuilder.Entity<TelemetryEntry>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DeviceId).IsRequired().HasMaxLength(50);
            entity.Property(e => e.MetricName).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Unit).HasMaxLength(50);

            entity.HasOne(e => e.Device)
                .WithMany(d => d.TelemetryEntries)
                .HasForeignKey(e => e.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.DeviceId, e.TimestampUtc });
        });
    }
}
