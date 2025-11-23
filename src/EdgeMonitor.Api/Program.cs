using EdgeMonitor.Api.Middleware;
using EdgeMonitor.Application.Behaviors;
using EdgeMonitor.Application.Commands;
using EdgeMonitor.Application.Interfaces;
using EdgeMonitor.Domain.Repositories;
using EdgeMonitor.Infrastructure.Caching;
using EdgeMonitor.Infrastructure.Chaos;
using EdgeMonitor.Infrastructure.Data;
using EdgeMonitor.Infrastructure.Repositories;
using EdgeMonitor.Infrastructure.Resilience;
using EdgeMonitor.Infrastructure.Workers;
using EdgeMonitor.SignalR.Hubs;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

// Configure Serilog
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
    .Enrich.FromLogContext()
    .WriteTo.Console(new CompactJsonFormatter())
    .WriteTo.File(
        new CompactJsonFormatter(),
        "logs/edgemonitor-.log",
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 7)
    .CreateLogger();

try
{
    Log.Information("Starting EdgeMonitor API");

var builder = WebApplication.CreateBuilder(args);

// Use Serilog
builder.Host.UseSerilog();

// Add OpenTelemetry
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddSource("EdgeMonitor.Application")
        .AddConsoleExporter());

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "EdgeMonitor API", Version = "v1" });
    c.AddSecurityDefinition("ApiKey", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Description = "API Key authentication. Enter your API key in the header.",
        Name = "X-Api-Key",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
        Scheme = "ApiKeyScheme"
    });
    c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Reference = new Microsoft.OpenApi.Models.OpenApiReference
                {
                    Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                    Id = "ApiKey"
                }
            },
            Array.Empty<string>()
        }
    });
});

// Add DbContext
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));

// Add Repositories
builder.Services.AddScoped<IDeviceRepository, DeviceRepository>();
builder.Services.AddScoped<ICommandRepository, CommandRepository>();

// Add Caching
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IDeviceCacheService, DeviceCacheService>();

// Add MediatR
builder.Services.AddMediatR(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(SendDeviceCommandHandler).Assembly);
});

// Add FluentValidation
builder.Services.AddValidatorsFromAssembly(typeof(SendDeviceCommandValidator).Assembly);

// Add MediatR Pipeline Behaviors
builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(PerformanceBehavior<,>));

// Add Chaos Monkey
var chaosSettings = ChaosSettings.FromEnvironment();
builder.Services.AddSingleton(Options.Create(chaosSettings));
builder.Services.AddSingleton<IChaosMonkey, ChaosMonkey>();

// Add Circuit Breaker
builder.Services.AddSingleton<CircuitBreakerFactory>();

// Add Command Channel and Worker
builder.Services.AddSingleton<ICommandChannelService, CommandChannelService>();
builder.Services.AddSingleton<ICommandQueue>(sp => sp.GetRequiredService<ICommandChannelService>());
builder.Services.AddHostedService<CommandProcessingWorker>();

// Add Telemetry Channel and Worker
builder.Services.AddSingleton<ITelemetryChannelService, TelemetryChannelService>();
builder.Services.AddHostedService<TelemetryIngestionWorker>();

// Add CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins("http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// Add SignalR
builder.Services.AddSignalR();

var app = builder.Build();

// Configure the HTTP request pipeline.

// Global exception handler (must be first)
app.UseGlobalExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    
    // Seed database (only if using a relational database provider)
    using var scope = app.Services.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    
    // Only migrate if using a relational database (not in-memory for tests)
    if (context.Database.IsRelational())
    {
        await context.Database.MigrateAsync();
        await DeviceSeeder.SeedAsync(context);
    }
    else
    {
        // For in-memory database (tests), just ensure created
        await context.Database.EnsureCreatedAsync();
    }
}

app.UseHttpsRedirection();

// Enable CORS
app.UseCors("AllowFrontend");

// API Key authentication (before authorization)
app.UseApiKeyAuth();

app.UseAuthorization();
app.MapControllers();

// Map SignalR hubs
app.MapHub<DeviceHub>("/devicehub");
app.MapHub<ControlHub>("/controlhub");

app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

// Make Program accessible for integration tests
public partial class Program { }
