using System.Text.Json.Serialization;
using CoffeeCodex.Application;
using CoffeeCodex.API.Authentication;
using CoffeeCodex.Infrastructure;
using CoffeeCodex.Infrastructure.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment())
{
    // Local-only values such as secrets. Ignored by git and Docker.
    builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
    builder.Configuration.AddEnvironmentVariables();
}

var corsPolicyName = builder.Configuration["Cors:PolicyName"]
    ?? throw new InvalidOperationException("Missing configuration value 'Cors:PolicyName'.");
var corsAllowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .GetChildren()
    .Select(section => section.Value)
    .Where(value => !string.IsNullOrWhiteSpace(value))
    .Cast<string>()
    .ToArray();
if (corsAllowedOrigins.Length == 0)
{
    throw new InvalidOperationException("At least one CORS origin must be configured in 'Cors:AllowedOrigins'.");
}

var openTelemetryServiceName = builder.Configuration["OpenTelemetry:ServiceName"]
    ?? throw new InvalidOperationException("Missing configuration value 'OpenTelemetry:ServiceName'.");

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Name = "Authorization",
            Description = "Provide an Auth0 access token using the Authorization: Bearer <token> header.",
        };

        return Task.CompletedTask;
    });
    options.AddOperationTransformer((operation, context, _) =>
    {
        if (!context.Description.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>().Any())
        {
            return Task.CompletedTask;
        }

        operation.Security ??= [];
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", context.Document, externalResource: null)] = [],
        });

        return Task.CompletedTask;
    });
});
builder.Services.AddCors(options =>
{
    options.AddPolicy(corsPolicyName, policy =>
    {
        policy.WithOrigins(corsAllowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
builder.Services.AddOutputCache(options =>
{
    // Enough for a few hundred pictures.
    options.SizeLimit = 24 * 1024 * 1024;
    options.AddPolicy(
        CoffeeCodex.API.Sharing.ShareController.PictureCache,
        policy => policy.Expire(TimeSpan.FromHours(1)).SetVaryByQuery([]));
});
builder.Services.AddHealthChecks();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<CoffeeCodex.API.Profiles.SignedInMember>();
builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices(builder.Configuration);
builder.Services.AddSingleton<IValidateOptions<Auth0Settings>, Auth0SettingsValidation>();
builder.Services.AddOptions<Auth0Settings>()
    .BindConfiguration(Auth0Settings.SectionName)
    .ValidateOnStart();
builder.Services.AddAuth0ApiAuthentication();
builder.Services.AddRoleAuthorization();
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(openTelemetryServiceName))
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation());

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

await app.Services.InitializeStorageAsync();

// For example "import-places", which loads cafes and stops. The README lists them all.
if (await app.Services.RunCommandAsync(args) is { } outcome)
{
    Console.WriteLine(outcome);
    return;
}

app.UseCors(corsPolicyName);
app.UseAuthentication();
app.UseAuthorization();
app.UseOutputCache();
app.MapControllers();
app.MapHealthChecks("/health");
app.MapGet("/version", () => new { Version = typeof(Program).Assembly.GetName().Version?.ToString(3) });

app.Run();

public partial class Program;
