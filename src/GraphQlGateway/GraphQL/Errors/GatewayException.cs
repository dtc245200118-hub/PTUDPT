namespace GraphQlGateway.GraphQL.Errors;

public sealed class GatewayException(
    string errorCode,
    string serviceName,
    string grpcStatus,
    string message,
    bool retryable = false,
    Exception? innerException = null) : Exception(message, innerException)
{
    public string ErrorCode { get; } = errorCode;
    public string ServiceName { get; } = serviceName;
    public string GrpcStatus { get; } = grpcStatus;
    public bool Retryable { get; } = retryable;
}
