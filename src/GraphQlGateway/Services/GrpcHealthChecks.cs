using Grpc.Health.V1;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GraphQlGateway.Services;

public sealed class DownstreamGrpcHealthCheck(
    string serviceName,
    Health.HealthClient healthClient) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await healthClient.CheckAsync(
                new HealthCheckRequest { Service = string.Empty },
                deadline: DateTime.UtcNow.AddSeconds(2),
                cancellationToken: cancellationToken);

            return response.Status == HealthCheckResponse.Types.ServingStatus.Serving
                ? HealthCheckResult.Healthy($"{serviceName} gRPC is serving.")
                : HealthCheckResult.Degraded($"{serviceName} gRPC status is {response.Status}.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded($"{serviceName} is unreachable via gRPC.", ex);
        }
    }
}
