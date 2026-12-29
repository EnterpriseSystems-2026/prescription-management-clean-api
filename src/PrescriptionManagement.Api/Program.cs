using PrescriptionManagement.Api.Endpoints;
using PrescriptionManagement.Api.Middleware;
using PrescriptionManagement.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapPrescriptionApi();

app.Run();

// Expose the entry point to WebApplicationFactory for integration tests.
public partial class Program { }
