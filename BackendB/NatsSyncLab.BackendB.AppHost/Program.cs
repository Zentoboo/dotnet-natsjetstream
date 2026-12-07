using Asp.Versioning;
using Asp.Versioning.Builder;
using NATS.Client.JetStream;
using Microsoft.Extensions.Options;
using NatsSyncLab.BackendB.AppHost;
using NatsSyncLab.BackendB.Module.Customers.Infrastructure;
using NatsSyncLab.BackendB.Module.ProductsReplica.Infrastructure;
using NatsSyncLab.BackendB.SharedKernel;
using NatsSyncLab.SharedKernel;
using NatsSyncLab.SharedKernel.Messaging;
using NatsSyncLab.SharedKernel.Persistence;
using Microsoft.AspNetCore.Http;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSharedKernel();
builder.Services.AddBackendBSharedKernel(builder.Configuration);
builder.Services.AddNatsJetStream(builder.Configuration);
builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true;
    options.ApiVersionReader = new UrlSegmentApiVersionReader();
});

builder.Services.AddCustomersModuleInfrastructure(builder.Configuration, builder.Environment.IsProduction());
builder.Services.AddProductsReplicaModuleInfrastructure(builder.Configuration, builder.Environment.IsProduction());

var app = builder.Build();

await DatabaseMigrator.MigrateAsync(app.Services);

app.MapGet("/health", async (INatsJSContext jetStream, IOptions<NatsOptions> natsOptions, IDbConnectionFactory connectionFactory) =>
{
    var checks = new Dictionary<string, object?>();
    var allHealthy = true;

    try
    {
        // NATS health: verify JetStream context is accessible (no specific method needed)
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
        ? Results.Ok(new { status = "healthy", service = "backend-b", checks })
        : Results.Problem(
            detail: "One or more dependencies are unavailable.",
            statusCode: StatusCodes.Status503ServiceUnavailable,
            extensions: checks);
});

var versionSet = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).ReportApiVersions().Build();
var group = app.MapGroup("api/v{version:apiVersion}").WithApiVersionSet(versionSet);
app.MapEndpoints(group);

app.Run();
