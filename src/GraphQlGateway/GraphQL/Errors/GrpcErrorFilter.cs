using GraphQlGateway.Services;
using Grpc.Core;
using HotChocolate;

namespace GraphQlGateway.GraphQL.Errors;

public sealed class GrpcErrorFilter(
    ICorrelationAccessor correlationAccessor,
    ILogger<GrpcErrorFilter> logger) : IErrorFilter
{
    public IError OnError(IError error)
    {
        var correlationId = correlationAccessor.CorrelationId;

        if (error.Exception is GatewayException gatewayEx)
        {
            logger.LogWarning(
                "Mapped downstream error [Code={Code}, Service={Service}, GrpcStatus={GrpcStatus}, CorrelationId={CorrelationId}]: {Message}",
                gatewayEx.ErrorCode,
                gatewayEx.ServiceName,
                gatewayEx.GrpcStatus,
                correlationId,
                gatewayEx.Message);

            return ErrorBuilder.FromError(error)
                .SetMessage(gatewayEx.Message)
                .SetCode(gatewayEx.ErrorCode)
                .SetExtension("service", gatewayEx.ServiceName)
                .SetExtension("grpcStatus", gatewayEx.GrpcStatus)
                .SetExtension("retryable", gatewayEx.Retryable)
                .SetExtension("correlationId", correlationId)
                .Build();
        }

        if (error.Exception is RpcException rpcEx)
        {
            var mapped = GrpcExecutor.MapRpcException("DownstreamService", rpcEx);
            return ErrorBuilder.FromError(error)
                .SetMessage(mapped.Message)
                .SetCode(mapped.ErrorCode)
                .SetExtension("service", mapped.ServiceName)
                .SetExtension("grpcStatus", mapped.GrpcStatus)
                .SetExtension("retryable", mapped.Retryable)
                .SetExtension("correlationId", correlationId)
                .Build();
        }

        if (error.Exception is not null)
        {
            logger.LogError(
                error.Exception,
                "Unhandled GraphQL error [CorrelationId={CorrelationId}]: {Message}",
                correlationId,
                error.Exception.Message);

            return ErrorBuilder.FromError(error)
                .SetMessage(error.Exception.Message)
                .SetCode(error.Code ?? "INTERNAL_GATEWAY_ERROR")
                .SetExtension("correlationId", correlationId)
                .Build();
        }

        return ErrorBuilder.FromError(error)
            .SetExtension("correlationId", correlationId)
            .Build();
    }
}
