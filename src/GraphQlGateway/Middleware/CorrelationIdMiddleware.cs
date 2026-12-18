using StudyPortal.Shared;

namespace GraphQlGateway.Middleware;

public sealed class CorrelationIdMiddleware(
    RequestDelegate next,
    ILogger<CorrelationIdMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, Services.ICorrelationAccessor correlationAccessor)
    {
        var correlationId = context.Request.Headers[CorrelationConstants.HttpHeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString("N")[..12];
        }

        correlationAccessor.Set(correlationId);
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationConstants.HttpHeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["CorrelationId"] = correlationId
        });

        await next(context);
    }
}
