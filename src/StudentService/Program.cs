using Microsoft.EntityFrameworkCore;
using StudentService.Data;
using StudentService.Health;
using StudentService.Services;
using StudyPortal.Shared;

var builder = WebApplication.CreateBuilder(args);

var dbProvider = builder.Configuration["Database:Provider"] ?? "PostgreSQL";
var connectionString = builder.Configuration.GetConnectionString("StudentDb")
    ?? throw new InvalidOperationException("ConnectionStrings:StudentDb is not configured.");

builder.Services.AddDbContext<StudentDbContext>(options =>
{
    if (string.Equals(dbProvider, "Sqlite", StringComparison.OrdinalIgnoreCase))
    {
        options.UseSqlite(connectionString);
    }
    else
    {
        options.UseNpgsql(connectionString);
    }
});

builder.Services.AddSingleton<ServerCorrelationInterceptor>();
builder.Services.AddGrpc(options =>
{
    options.Interceptors.Add<ServerCorrelationInterceptor>();
});
builder.Services.AddGrpcReflection();
builder.Services.AddHealthChecks()
    .AddCheck<StudentDatabaseHealthCheck>("student-db");
builder.Services.AddGrpcHealthChecks()
    .AddCheck<StudentDatabaseHealthCheck>("student-db");

var app = builder.Build();

await StudentDbSeeder.EnsureCreatedAndSeedAsync(app.Services, app.Logger);

app.MapGrpcService<StudentGrpcService>();
app.MapGrpcHealthChecksService();
app.MapGrpcReflectionService();

app.MapGet("/", () => Results.Ok(new
{
    service = "StudentService",
    protocol = "gRPC (HTTP/2)",
    databaseProvider = dbProvider,
    status = "running"
}));

app.MapHealthChecks("/health");

app.Run();
