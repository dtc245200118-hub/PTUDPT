using Microsoft.Extensions.Diagnostics.HealthChecks;
using StudentService.Data;

namespace StudentService.Health;

public sealed class StudentDatabaseHealthCheck(StudentDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("Student DB connection succeeded.")
                : HealthCheckResult.Unhealthy("Student DB connection failed.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Student DB health check threw an exception.", ex);
        }
    }
}
