using PrescriptionManagement.Api.Endpoints;
using PrescriptionManagement.Api.Middleware;
using PrescriptionManagement.Application.Abstractions;
using PrescriptionManagement.Infrastructure;
using PrescriptionManagement.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

if (args.Contains("--seed", StringComparer.OrdinalIgnoreCase))
{
    if (!app.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("Synthetic fixture seeding is permitted only in Development.");
    }

    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PrescriptionDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
    await DevDataSeeder.SeedAsync(db, hasher);
    Console.WriteLine("Seeded synthetic development fixtures into the configured database.");
    return;
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapPrescriptionApi();

app.Run();

// Expose the entry point to WebApplicationFactory for integration tests.
public partial class Program { }
