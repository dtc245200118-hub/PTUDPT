using Grpc.Core;
using Grpc.Core.Interceptors;
using StudyPortal.Shared;

namespace GraphQlGateway.Services;

public sealed class CorrelationClientInterceptor(ICorrelationAccessor correlationAccessor) : Interceptor
{
    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        var headers = context.Options.Headers ?? new Metadata();
        if (headers.Get(CorrelationConstants.GrpcMetadataKey) is null)
        {
            headers.Add(CorrelationConstants.GrpcMetadataKey, correlationAccessor.CorrelationId);
        }

        var options = context.Options.WithHeaders(headers);
        var updatedContext = new ClientInterceptorContext<TRequest, TResponse>(
            context.Method,
            context.Host,
            options);

        return continuation(request, updatedContext);
    }
}
