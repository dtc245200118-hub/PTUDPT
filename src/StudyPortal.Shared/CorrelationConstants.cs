namespace StudyPortal.Shared;

/// <summary>
/// Shared header and gRPC metadata names for distributed tracing across services.
/// </summary>
public static class CorrelationConstants
{
    public const string HttpHeaderName = "X-Correlation-Id";
    public const string GrpcMetadataKey = "x-correlation-id";
}
