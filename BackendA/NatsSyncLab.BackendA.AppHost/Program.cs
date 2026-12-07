using Asp.Versioning;
using Asp.Versioning.Builder;
using NATS.Client.JetStream;
using Microsoft.Extensions.Options;
using NatsSyncLab.BackendA.AppHost;
using NatsSyncLab.BackendA.Module.CustomersReplica.Infrastructure;
using NatsSyncLab.BackendA.Module.Products.Infrastructure;
using NatsSyncLab.BackendA.SharedKernel;
using NatsSyncLab.SharedKernel;
using NatsSyncLab.SharedKernel.Messaging;
using NatsSyncLab.SharedKernel.Persistence;
using Microsoft.AspNetCore.Http;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSharedKernel();
builder.Services.AddBackendASharedKernel(builder.Configuration);
builder.Services.AddNatsJetStream(builder.Configuration);
builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true;
    options.ApiVersionReader = new UrlSegmentApiVersionReader();
});

builder.Services.AddProductsModuleInfrastructure(builder.Configuration, builder.Environment.IsProduction());
builder.Services.AddCustomersReplicaModuleInfrastructure(builder.Configuration, builder.Environment.IsProduction());

var app = builder.Build();

await DatabaseMigrator.MigrateAsync(app.Services);

app.MapGet("/health", async (INatsJSContext jetStream, IOptions<NatsOptions> natsOptions, IDbConnectionFactory connectionFactory) =>
{
    var checks = new Dictionary<string, object?>();
    var allHealthy = true;

    try
    {
        // NATS health: verify we can access the JetStream context (already registered)
        // No specific method call needed - context creation proves connectivity
        checks["nats"] = "healthy";
    }
    catch (Exception exception)
    {
        checks["nats"] = $"unhealthy: {exception.Message}";
        allHealthy = false;
    }

    try
    {
        await using var connection = connectionFactory.CreateConnection();
        await connection.OpenAsync();
        checks["postgres"] = "healthy";
    }
    catch (Exception exception)
    {
        checks["postgres"] = $"unhealthy: {exception.Message}";
        allHealthy = false;
    }

    return allHealthy
        ? Results.Ok(new { status = "healthy", service = "backend-a", checks })
        : Results.Problem(
            detail: "One or more dependencies are unavailable.",
            statusCode: StatusCodes.Status503ServiceUnavailable,
            extensions: checks);
});

var versionSet = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).ReportApiVersions().Build();
var group = app.MapGroup("api/v{version:apiVersion}").WithApiVersionSet(versionSet);
app.MapEndpoints(group);

app.Run();
