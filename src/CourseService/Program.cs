using CourseService.Data;
using CourseService.Health;
using CourseService.Services;
using Microsoft.EntityFrameworkCore;
using StudyPortal.Shared;

var builder = WebApplication.CreateBuilder(args);

var dbProvider = builder.Configuration["Database:Provider"] ?? "PostgreSQL";
var connectionString = builder.Configuration.GetConnectionString("CourseDb")
    ?? throw new InvalidOperationException("ConnectionStrings:CourseDb is not configured.");

builder.Services.AddDbContext<CourseDbContext>(options =>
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
    .AddCheck<CourseDatabaseHealthCheck>("course-db");
builder.Services.AddGrpcHealthChecks()
    .AddCheck<CourseDatabaseHealthCheck>("course-db");

var app = builder.Build();

await CourseDbSeeder.EnsureCreatedAndSeedAsync(app.Services, app.Logger);

app.MapGrpcService<CourseGrpcService>();
app.MapGrpcHealthChecksService();
app.MapGrpcReflectionService();

app.MapGet("/", () => Results.Ok(new
{
    service = "CourseService",
    protocol = "gRPC (HTTP/2)",
    databaseProvider = dbProvider,
    status = "running"
}));

app.MapHealthChecks("/health");

app.Run();
