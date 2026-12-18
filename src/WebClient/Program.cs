using StudyPortal.Shared;
using System.Net.Http.Headers;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

var gatewayUrl = builder.Configuration["Services:GraphQlGatewayUrl"]
    ?? throw new InvalidOperationException("Services:GraphQlGatewayUrl is not configured.");

builder.Services.AddHttpClient("GraphQlGateway", client =>
{
    client.BaseAddress = new Uri(gatewayUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(15);
});

builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHealthChecks("/health");

app.MapGet("/api/gateway-health", async (IHttpClientFactory httpClientFactory, CancellationToken ct) =>
{
    try
    {
        var client = httpClientFactory.CreateClient("GraphQlGateway");
        using var response = await client.GetAsync("health", ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        return Results.Content(body, "application/json; charset=utf-8", statusCode: (int)response.StatusCode);
    }
    catch (Exception ex)
    {
        return Results.Json(new
        {
            status = "Unreachable",
            error = ex.Message,
            checks = new { }
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapPost("/api/graphql", async (
    HttpContext context,
    IHttpClientFactory httpClientFactory,
    ILoggerFactory loggerFactory,
    CancellationToken ct) =>
{
    var logger = loggerFactory.CreateLogger("WebClient.GraphQlProxy");
    var correlationId = context.Request.Headers[CorrelationConstants.HttpHeaderName].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(correlationId))
    {
        correlationId = Guid.NewGuid().ToString("N")[..12];
    }

    using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
    var rawBody = await reader.ReadToEndAsync(ct);

    try
    {
        var client = httpClientFactory.CreateClient("GraphQlGateway");
        using var request = new HttpRequestMessage(HttpMethod.Post, "graphql")
        {
            Content = new StringContent(rawBody, Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.TryAddWithoutValidation(CorrelationConstants.HttpHeaderName, correlationId);

        using var response = await client.SendAsync(request, ct);
        var responseText = await response.Content.ReadAsStringAsync(ct);

        if (response.Headers.TryGetValues(CorrelationConstants.HttpHeaderName, out var returnedIds))
        {
            context.Response.Headers[CorrelationConstants.HttpHeaderName] = returnedIds.FirstOrDefault() ?? correlationId;
        }
        else
        {
            context.Response.Headers[CorrelationConstants.HttpHeaderName] = correlationId;
        }

        return Results.Content(
            responseText,
            "application/json; charset=utf-8",
            statusCode: (int)response.StatusCode);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Failed to reach GraphQlGateway [CorrelationId={CorrelationId}]", correlationId);
        context.Response.Headers[CorrelationConstants.HttpHeaderName] = correlationId;
        return Results.Json(new
        {
            errors = new[]
            {
                new
                {
                    message = "Cannot reach GraphQlGateway. Verify that GraphQlGateway is running.",
                    extensions = new
                    {
                        code = "GATEWAY_UNREACHABLE",
                        correlationId,
                        detail = ex.Message
                    }
                }
            }
        }, statusCode: StatusCodes.Status502BadGateway);
    }
});

app.Run();
