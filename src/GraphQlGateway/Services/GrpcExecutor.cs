using GraphQlGateway.GraphQL.Errors;
using Grpc.Core;

namespace GraphQlGateway.Services;

public sealed class GrpcClientOptions
{
    public int TimeoutSeconds { get; set; } = 4;
    public int MaxRetries { get; set; } = 2;
    public int RetryBaseDelayMs { get; set; } = 120;
    public int MaxReconnectBackoffMs { get; set; } = 1000;
}

public sealed class GrpcExecutor(
    IConfiguration configuration,
    ICorrelationAccessor correlationAccessor,
    ILogger<GrpcExecutor> logger)
{
    private readonly GrpcClientOptions _options =
        configuration.GetSection("GrpcClient").Get<GrpcClientOptions>() ?? new GrpcClientOptions();

    public async Task<T> ExecuteReadAsync<T>(
        string serviceName,
        string operationName,
        Func<CallOptions, Task<T>> action,
        CancellationToken cancellationToken)
    {
        var maxAttempts = Math.Max(1, _options.MaxRetries + 1);
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                var callOptions = CreateCallOptions(cancellationToken);
                return await action(callOptions);
            }
            catch (RpcException ex) when (IsTransient(ex.StatusCode) && attempt < maxAttempts)
            {
                var delayMs = _options.RetryBaseDelayMs * attempt;
                logger.LogWarning(
                    "Transient gRPC failure on {Service}.{Operation} (Status={Status}, Attempt={Attempt}/{MaxAttempts}, CorrelationId={CorrelationId}). Retrying in {DelayMs}ms...",
                    serviceName,
                    operationName,
                    ex.StatusCode,
                    attempt,
                    maxAttempts,
                    correlationAccessor.CorrelationId,
                    delayMs);

                await Task.Delay(delayMs, cancellationToken);
            }
            catch (RpcException ex)
            {
                throw MapRpcException(serviceName, ex);
            }
        }

        throw new GatewayException(
            "DOWNSTREAM_UNAVAILABLE",
            serviceName,
            nameof(StatusCode.Unavailable),
            $"{serviceName} is temporarily unavailable while executing {operationName}.",
            retryable: true);
    }

    public async Task<T> ExecuteWriteAsync<T>(
        string serviceName,
        string operationName,
        Func<CallOptions, Task<T>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var callOptions = CreateCallOptions(cancellationToken);
            return await action(callOptions);
        }
        catch (RpcException ex)
        {
            logger.LogWarning(
                "gRPC write failure on {Service}.{Operation} (Status={Status}, CorrelationId={CorrelationId}): {Detail}",
                serviceName,
                operationName,
                ex.StatusCode,
                correlationAccessor.CorrelationId,
                ex.Status.Detail);
            throw MapRpcException(serviceName, ex);
        }
    }

    private CallOptions CreateCallOptions(CancellationToken cancellationToken) =>
        new(
            deadline: DateTime.UtcNow.AddSeconds(Math.Max(1, _options.TimeoutSeconds)),
            cancellationToken: cancellationToken);

    private static bool IsTransient(StatusCode statusCode) =>
        statusCode is StatusCode.Unavailable or StatusCode.DeadlineExceeded or StatusCode.Aborted;

    public static GatewayException MapRpcException(string serviceName, RpcException ex)
    {
        var detail = string.IsNullOrWhiteSpace(ex.Status.Detail)
            ? ex.Message
            : ex.Status.Detail;

        return ex.StatusCode switch
        {
            StatusCode.NotFound => new GatewayException(
                "RESOURCE_NOT_FOUND",
                serviceName,
                ex.StatusCode.ToString(),
                detail,
                retryable: false,
                innerException: ex),

            StatusCode.AlreadyExists => new GatewayException(
                "DUPLICATE_RESOURCE",
                serviceName,
                ex.StatusCode.ToString(),
                detail,
                retryable: false,
                innerException: ex),

            StatusCode.InvalidArgument => new GatewayException(
                "VALIDATION_ERROR",
                serviceName,
                ex.StatusCode.ToString(),
                detail,
                retryable: false,
                innerException: ex),

            StatusCode.FailedPrecondition => new GatewayException(
                "BUSINESS_RULE_VIOLATION",
                serviceName,
                ex.StatusCode.ToString(),
                detail,
                retryable: false,
                innerException: ex),

            StatusCode.Unavailable => new GatewayException(
                "DOWNSTREAM_UNAVAILABLE",
                serviceName,
                ex.StatusCode.ToString(),
                $"{serviceName} is temporarily unavailable. Partial data may be returned where supported.",
                retryable: true,
                innerException: ex),

            StatusCode.DeadlineExceeded => new GatewayException(
                "DOWNSTREAM_TIMEOUT",
                serviceName,
                ex.StatusCode.ToString(),
                $"{serviceName} did not respond within the configured gRPC timeout.",
                retryable: true,
                innerException: ex),

            _ => new GatewayException(
                "DOWNSTREAM_ERROR",
                serviceName,
                ex.StatusCode.ToString(),
                $"{serviceName} returned an unexpected gRPC error ({ex.StatusCode}): {detail}",
                retryable: false,
                innerException: ex)
        };
    }
}
