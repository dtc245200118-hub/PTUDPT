using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Logging;

namespace StudyPortal.Shared;

/// <summary>
/// Extracts incoming correlation ID metadata from gRPC requests and attaches it to the logging scope.
/// </summary>
public sealed class ServerCorrelationInterceptor(ILogger<ServerCorrelationInterceptor> logger) : Interceptor
{
    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request,
        ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation)
    {
        var correlationId = context.RequestHeaders.GetValue(CorrelationConstants.GrpcMetadataKey);
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString("N")[..12];
        }

        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["CorrelationId"] = correlationId,
            ["GrpcMethod"] = context.Method
        });

        logger.LogInformation("Handling gRPC call {GrpcMethod} [CorrelationId={CorrelationId}]", context.Method, correlationId);
        return await continuation(request, context);
    }
}
