using CourseService.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CourseService.Health;

public sealed class CourseDatabaseHealthCheck(CourseDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("Course DB connection succeeded.")
                : HealthCheckResult.Unhealthy("Course DB connection failed.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Course DB health check threw an exception.", ex);
        }
    }
}
