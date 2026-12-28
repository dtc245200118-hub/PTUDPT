using GraphQlGateway.GraphQL.DataLoaders;
using GraphQlGateway.GraphQL.Errors;
using GraphQlGateway.GraphQL.Mutations;
using GraphQlGateway.GraphQL.Queries;
using GraphQlGateway.GraphQL.Types;
using GraphQlGateway.Middleware;
using GraphQlGateway.Services;
using Grpc.Health.V1;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StudyPortal.Grpc.Course;
using StudyPortal.Grpc.Student;
using System.Text.Json;

AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

var builder = WebApplication.CreateBuilder(args);

var studentGrpcUrl = builder.Configuration["Services:StudentGrpcUrl"]
    ?? throw new InvalidOperationException("Services:StudentGrpcUrl is not configured.");
var courseGrpcUrl = builder.Configuration["Services:CourseGrpcUrl"]
    ?? throw new InvalidOperationException("Services:CourseGrpcUrl is not configured.");

// HotChocolate tự tắt introspection khi không chạy ở môi trường Development (ví dụ trong Docker),
// khiến GraphQL IDE và các công cụ client không đọc được schema. Bật/tắt qua cấu hình.
var enableIntrospection = builder.Configuration.GetValue("GraphQL:EnableIntrospection", true);

// Mặc định kênh gRPC giãn dần thời gian chờ nối lại (tối đa 120 giây) khi service nội bộ dừng lâu,
// nên sau khi service chạy lại Gateway vẫn báo lỗi thêm một lúc. Giới hạn lại để nối lại nhanh.
var grpcClientOptions = builder.Configuration.GetSection("GrpcClient").Get<GrpcClientOptions>() ?? new GrpcClientOptions();
var reconnectBackoff = TimeSpan.FromMilliseconds(Math.Max(100, grpcClientOptions.MaxReconnectBackoffMs));
void ConfigureReconnect(GrpcChannelOptions channel)
{
    channel.InitialReconnectBackoff = reconnectBackoff;
    channel.MaxReconnectBackoff = reconnectBackoff;
}

builder.Services.AddSingleton<ICorrelationAccessor, CorrelationAccessor>();
builder.Services.AddTransient<CorrelationClientInterceptor>();
builder.Services.AddScoped<GrpcExecutor>();
builder.Services.AddScoped<AcademicAggregatorService>();

builder.Services.AddGrpcClient<StudentGrpc.StudentGrpcClient>(o =>
{
    o.Address = new Uri(studentGrpcUrl);
}).ConfigureChannel(ConfigureReconnect).AddInterceptor<CorrelationClientInterceptor>();

builder.Services.AddGrpcClient<CourseGrpc.CourseGrpcClient>(o =>
{
    o.Address = new Uri(courseGrpcUrl);
}).ConfigureChannel(ConfigureReconnect).AddInterceptor<CorrelationClientInterceptor>();

builder.Services.AddGrpcClient<Health.HealthClient>("StudentHealth", o =>
{
    o.Address = new Uri(studentGrpcUrl);
}).ConfigureChannel(ConfigureReconnect);

builder.Services.AddGrpcClient<Health.HealthClient>("CourseHealth", o =>
{
    o.Address = new Uri(courseGrpcUrl);
}).ConfigureChannel(ConfigureReconnect);

builder.Services.AddHealthChecks()
    .Add(new HealthCheckRegistration(
        "student-service",
        sp =>
        {
            var factory = sp.GetRequiredService<Grpc.Net.ClientFactory.GrpcClientFactory>();
            var client = factory.CreateClient<Health.HealthClient>("StudentHealth");
            return new DownstreamGrpcHealthCheck("StudentService", client);
        },
        failureStatus: HealthStatus.Degraded,
        tags: null))
    .Add(new HealthCheckRegistration(
        "course-service",
        sp =>
        {
            var factory = sp.GetRequiredService<Grpc.Net.ClientFactory.GrpcClientFactory>();
            var client = factory.CreateClient<Health.HealthClient>("CourseHealth");
            return new DownstreamGrpcHealthCheck("CourseService", client);
        },
        failureStatus: HealthStatus.Degraded,
        tags: null));

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

builder.Services
    .AddGraphQLServer()
    .AddQueryType<StudyQuery>()
    .AddMutationType<StudyMutation>()
    .AddType<Student>()
    .AddType<Course>()
    .AddType<Enrollment>()
    .AddDataLoader<CourseByIdDataLoader>()
    .AddDataLoader<StudentByIdDataLoader>()
    .AddDataLoader<EnrollmentsByStudentIdDataLoader>()
    .AddDataLoader<EnrollmentsByCourseIdDataLoader>()
    .AddErrorFilter<GrpcErrorFilter>()
    .DisableIntrospection(!enableIntrospection)
    .ModifyRequestOptions(opt => opt.IncludeExceptionDetails = false);

var app = builder.Build();

app.UseCors();
app.UseMiddleware<CorrelationIdMiddleware>();

app.MapGet("/", () => Results.Ok(new
{
    service = "GraphQlGateway",
    graphqlEndpoint = "/graphql",
    healthEndpoint = "/health",
    studentGrpcUrl,
    courseGrpcUrl
}));

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResultStatusCodes =
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status200OK,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
    },
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(
                kvp => kvp.Key,
                kvp => new
                {
                    status = kvp.Value.Status.ToString(),
                    description = kvp.Value.Description
                })
        };
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
});

app.MapGraphQL("/graphql");

app.Run();
