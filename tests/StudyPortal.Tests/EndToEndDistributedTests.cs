using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Xunit;

namespace StudyPortal.Tests;

public sealed class DistributedClusterFixture : IAsyncLifetime
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "studyportal-tests-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _repoRoot;
    private readonly string _buildConfig;

    private Process? _studentProcess;
    private Process? _courseProcess;
    private Process? _gatewayProcess;
    private Process? _webClientProcess;

    public int StudentGrpcPort { get; private set; }
    public int StudentHttpPort { get; private set; }
    public int CourseGrpcPort { get; private set; }
    public int CourseHttpPort { get; private set; }
    public int GatewayPort { get; private set; }
    public int WebClientPort { get; private set; }

    public HttpClient GatewayHttpClient { get; private set; } = null!;
    public HttpClient WebClientHttpClient { get; private set; } = null!;

    public DistributedClusterFixture()
    {
        // tests/StudyPortal.Tests/bin/<Config>/net10.0 -> repo root
        var baseDir = AppContext.BaseDirectory;
        var dirInfo = new DirectoryInfo(baseDir);
        _buildConfig = dirInfo.Parent?.Name ?? "Debug";
        _repoRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", ".."));
    }

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_tempRoot);

        var ports = AllocateFreePorts(6);
        StudentGrpcPort = ports[0];
        StudentHttpPort = ports[1];
        CourseGrpcPort = ports[2];
        CourseHttpPort = ports[3];
        GatewayPort = ports[4];
        WebClientPort = ports[5];

        _studentProcess = StartStudentService();
        _courseProcess = StartCourseService();

        await WaitForHealthAsync($"http://127.0.0.1:{StudentHttpPort}/health", "StudentService");
        await WaitForHealthAsync($"http://127.0.0.1:{CourseHttpPort}/health", "CourseService");

        _gatewayProcess = StartGateway();
        await WaitForHealthAsync($"http://127.0.0.1:{GatewayPort}/health", "GraphQlGateway");

        _webClientProcess = StartWebClient();
        await WaitForHealthAsync($"http://127.0.0.1:{WebClientPort}/health", "WebClient");

        GatewayHttpClient = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{GatewayPort}/") };
        WebClientHttpClient = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{WebClientPort}/") };
    }

    public async Task StopCourseServiceAsync()
    {
        if (_courseProcess is { HasExited: false })
        {
            _courseProcess.Kill(entireProcessTree: true);
            await _courseProcess.WaitForExitAsync();
        }
        _courseProcess?.Dispose();
        _courseProcess = null;
    }

    public async Task RestartCourseServiceAsync()
    {
        if (_courseProcess is { HasExited: false })
        {
            return;
        }
        _courseProcess = StartCourseService();
        await WaitForHealthAsync($"http://127.0.0.1:{CourseHttpPort}/health", "CourseService");
    }

    public async Task DisposeAsync()
    {
        GatewayHttpClient?.Dispose();
        WebClientHttpClient?.Dispose();

        await KillProcessAsync(_webClientProcess);
        await KillProcessAsync(_gatewayProcess);
        await KillProcessAsync(_courseProcess);
        await KillProcessAsync(_studentProcess);

        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of temp SQLite files
        }
    }

    private Process StartStudentService() => StartDotnetService(
        "StudentService",
        new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["Database__Provider"] = "Sqlite",
            ["ConnectionStrings__StudentDb"] = $"Data Source={Path.Combine(_tempRoot, "student.db")}",
            ["Kestrel__Endpoints__Grpc__Url"] = $"http://127.0.0.1:{StudentGrpcPort}",
            ["Kestrel__Endpoints__Grpc__Protocols"] = "Http2",
            ["Kestrel__Endpoints__Http__Url"] = $"http://127.0.0.1:{StudentHttpPort}",
            ["Kestrel__Endpoints__Http__Protocols"] = "Http1"
        });

    private Process StartCourseService() => StartDotnetService(
        "CourseService",
        new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["Database__Provider"] = "Sqlite",
            ["ConnectionStrings__CourseDb"] = $"Data Source={Path.Combine(_tempRoot, "course.db")}",
            ["Kestrel__Endpoints__Grpc__Url"] = $"http://127.0.0.1:{CourseGrpcPort}",
            ["Kestrel__Endpoints__Grpc__Protocols"] = "Http2",
            ["Kestrel__Endpoints__Http__Url"] = $"http://127.0.0.1:{CourseHttpPort}",
            ["Kestrel__Endpoints__Http__Protocols"] = "Http1"
        });

    private Process StartGateway() => StartDotnetService(
        "GraphQlGateway",
        new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["Services__StudentGrpcUrl"] = $"http://127.0.0.1:{StudentGrpcPort}",
            ["Services__CourseGrpcUrl"] = $"http://127.0.0.1:{CourseGrpcPort}",
            ["GrpcClient__TimeoutSeconds"] = "3",
            ["GrpcClient__MaxRetries"] = "1",
            ["GrpcClient__RetryBaseDelayMs"] = "50",
            ["Kestrel__Endpoints__Http__Url"] = $"http://127.0.0.1:{GatewayPort}",
            ["Kestrel__Endpoints__Http__Protocols"] = "Http1"
        });

    private Process StartWebClient() => StartDotnetService(
        "WebClient",
        new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["Services__GraphQlGatewayUrl"] = $"http://127.0.0.1:{GatewayPort}",
            ["Kestrel__Endpoints__Http__Url"] = $"http://127.0.0.1:{WebClientPort}",
            ["Kestrel__Endpoints__Http__Protocols"] = "Http1"
        });

    private Process StartDotnetService(string serviceName, Dictionary<string, string> env)
    {
        var projectDir = Path.Combine(_repoRoot, "src", serviceName);
        var dllPath = Path.Combine(projectDir, "bin", _buildConfig, "net10.0", $"{serviceName}.dll");
        if (!File.Exists(dllPath))
        {
            throw new FileNotFoundException($"Expected compiled service binary at {dllPath}");
        }

        var psi = new ProcessStartInfo("dotnet", $"\"{dllPath}\"")
        {
            WorkingDirectory = projectDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        foreach (var (k, v) in env)
        {
            psi.Environment[k] = v;
        }

        var proc = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {serviceName}");
        proc.OutputDataReceived += (_, _) => { };
        proc.ErrorDataReceived += (_, _) => { };
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        return proc;
    }

    private static async Task WaitForHealthAsync(string healthUrl, string serviceName)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var deadline = DateTime.UtcNow.AddSeconds(25);

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                var resp = await http.GetAsync(healthUrl);
                if (resp.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch
            {
                // Waiting for process startup
            }

            await Task.Delay(200);
        }

        throw new TimeoutException($"{serviceName} failed to report healthy at {healthUrl} within 25 seconds.");
    }

    private static async Task KillProcessAsync(Process? process)
    {
        if (process is null) return;
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
        catch
        {
            // Ignore shutdown races
        }
        finally
        {
            process.Dispose();
        }
    }

    private static int[] AllocateFreePorts(int count)
    {
        var listeners = new List<TcpListener>(count);
        try
        {
            for (var i = 0; i < count; i++)
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                listeners.Add(listener);
            }

            return listeners.Select(l => ((IPEndPoint)l.LocalEndpoint).Port).ToArray();
        }
        finally
        {
            foreach (var listener in listeners)
            {
                listener.Stop();
            }
        }
    }
}

[CollectionDefinition("DistributedCluster", DisableParallelization = true)]
public sealed class DistributedClusterCollection : ICollectionFixture<DistributedClusterFixture>;

[Collection("DistributedCluster")]
public sealed class EndToEndDistributedTests(DistributedClusterFixture cluster)
{
    private async Task<(JsonElement Root, string CorrelationId)> PostGraphQlAsync(
        HttpClient client,
        string path,
        string query,
        object? variables = null,
        string? correlationId = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { query, variables })
        };
        if (!string.IsNullOrWhiteSpace(correlationId))
        {
            req.Headers.Add("X-Correlation-Id", correlationId);
        }

        using var resp = await client.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(text);
        var returnedCorr = resp.Headers.TryGetValues("X-Correlation-Id", out var vals)
            ? vals.FirstOrDefault() ?? string.Empty
            : string.Empty;
        return (doc.RootElement.Clone(), returnedCorr);
    }

    [Fact]
    public async Task QueryStudentsAndCourses_WithExactFieldSelection_ShouldReturnOnlyRequestedFields()
    {
        var (studentsRoot, corrId) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            query {
              students(academicStatus: ACTIVE) {
                studentCode
                fullName
              }
            }
            """,
            correlationId: "test-corr-01");

        Assert.Equal("test-corr-01", corrId);
        Assert.False(studentsRoot.TryGetProperty("errors", out _));
        var students = studentsRoot.GetProperty("data").GetProperty("students");
        Assert.True(students.GetArrayLength() >= 6);

        var first = students[0];
        var props = first.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray();
        Assert.Equal(["fullName", "studentCode"], props);

        var (coursesRoot, _) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            query {
              courses(semester: "2025-2026-2") {
                courseCode
                title
                credits
              }
            }
            """);

        Assert.False(coursesRoot.TryGetProperty("errors", out _));
        var courses = coursesRoot.GetProperty("data").GetProperty("courses");
        Assert.Equal(3, courses.GetArrayLength());
    }

    [Fact]
    public async Task NestedQueries_BothDirections_ShouldResolveViaGrpcAndSupportFilters()
    {
        var (studentRoot, _) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            query {
              student(studentCode: "SV001") {
                studentCode
                fullName
                enrollments(semester: "2025-2026-1", status: COMPLETED) {
                  semester
                  status
                  totalScore
                  course {
                    courseCode
                    title
                    credits
                  }
                }
              }
            }
            """);

        Assert.False(studentRoot.TryGetProperty("errors", out _));
        var sv001 = studentRoot.GetProperty("data").GetProperty("student");
        Assert.Equal("SV001", sv001.GetProperty("studentCode").GetString());
        var enrollments = sv001.GetProperty("enrollments");
        Assert.Equal(2, enrollments.GetArrayLength());
        Assert.All(enrollments.EnumerateArray(), e =>
        {
            Assert.Equal("2025-2026-1", e.GetProperty("semester").GetString());
            Assert.Equal("COMPLETED", e.GetProperty("status").GetString());
            Assert.True(e.GetProperty("course").GetProperty("credits").GetInt32() > 0);
        });

        var (courseRoot, _) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            query {
              course(courseCode: "IT4010") {
                courseCode
                title
                enrollments(semester: "2025-2026-2") {
                  status
                  student {
                    studentCode
                    fullName
                  }
                }
              }
            }
            """);

        Assert.False(courseRoot.TryGetProperty("errors", out _));
        var course = courseRoot.GetProperty("data").GetProperty("course");
        Assert.Equal("IT4010", course.GetProperty("courseCode").GetString());
        Assert.True(course.GetProperty("enrollments").GetArrayLength() >= 3);
    }

    [Fact]
    public async Task CrossServiceAggregationQueries_ShouldCombineStudentAndCourseData()
    {
        var (summaryRoot, _) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            query {
              studentAcademicSummary(studentCode: "SV001") {
                studentCode
                fullName
                registeredCredits
                earnedCredits
                gpaScale4
                gpaScale10
                academicStanding
                courseDetails {
                  courseCode
                  courseTitle
                  credits
                }
              }
              semesterOverview(semester: "2025-2026-2") {
                semester
                totalEnrollments
                distinctStudents
                distinctCourses
                courseBreakdowns {
                  courseCode
                  maxCapacity
                  remainingSeats
                }
              }
            }
            """);

        Assert.False(summaryRoot.TryGetProperty("errors", out _));
        var summary = summaryRoot.GetProperty("data").GetProperty("studentAcademicSummary");
        Assert.Equal("SV001", summary.GetProperty("studentCode").GetString());
        Assert.True(summary.GetProperty("earnedCredits").GetInt32() >= 9);
        Assert.True(summary.GetProperty("gpaScale4").GetDouble() > 3.5);
        Assert.Equal("Xuất sắc", summary.GetProperty("academicStanding").GetString());

        var overview = summaryRoot.GetProperty("data").GetProperty("semesterOverview");
        Assert.Equal("2025-2026-2", overview.GetProperty("semester").GetString());
        Assert.True(overview.GetProperty("totalEnrollments").GetInt32() >= 7);
    }

    [Fact]
    public async Task Mutations_AndGrpcErrorMapping_ShouldWorkEndToEnd()
    {
        // 1. Cross-service enrollStudent mutation
        var (enrollRoot, _) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            mutation {
              enrollStudent(input: { studentCode: "SV005", courseCode: "IT4210", semester: "2026-2027-1" }) {
                message
                enrollment { id courseCode semester status }
                student { studentCode }
                course { courseCode credits }
              }
            }
            """);

        Assert.False(enrollRoot.TryGetProperty("errors", out _));
        var enrollData = enrollRoot.GetProperty("data").GetProperty("enrollStudent");
        var enrollmentId = enrollData.GetProperty("enrollment").GetProperty("id").GetInt32();
        Assert.Equal("IT4210", enrollData.GetProperty("course").GetProperty("courseCode").GetString());

        // 2. Duplicate enrollStudent -> DUPLICATE_RESOURCE
        var (dupRoot, _) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            mutation {
              enrollStudent(input: { studentCode: "SV005", courseCode: "IT4210", semester: "2026-2027-1" }) {
                message
              }
            }
            """);
        var dupCode = dupRoot.GetProperty("errors")[0].GetProperty("extensions").GetProperty("code").GetString();
        Assert.Equal("DUPLICATE_RESOURCE", dupCode);

        // 3. Update grade -> Completed + GPA computed
        var (gradeRoot, _) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            mutation($id: Int!) {
              updateEnrollmentGrade(input: { enrollmentId: $id, midtermScore: 8.5, finalScore: 9.0 }) {
                enrollment { status totalScore gradePoint letterGrade }
              }
            }
            """,
            new { id = enrollmentId });

        Assert.False(gradeRoot.TryGetProperty("errors", out _));
        var graded = gradeRoot.GetProperty("data").GetProperty("updateEnrollmentGrade").GetProperty("enrollment");
        Assert.Equal("COMPLETED", graded.GetProperty("status").GetString());
        Assert.Equal(8.8, graded.GetProperty("totalScore").GetDouble());
        Assert.Equal("A", graded.GetProperty("letterGrade").GetString());

        // 4. NotFound mapping -> RESOURCE_NOT_FOUND
        var (notFoundRoot, _) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            query {
              student(studentCode: "SV999") {
                studentCode
              }
            }
            """);
        var nfExt = notFoundRoot.GetProperty("errors")[0].GetProperty("extensions");
        Assert.Equal("RESOURCE_NOT_FOUND", nfExt.GetProperty("code").GetString());
        Assert.Equal("StudentService", nfExt.GetProperty("service").GetString());

        // 5. Validation error mapping -> VALIDATION_ERROR
        var (valRoot, _) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            mutation($id: Int!) {
              updateEnrollmentGrade(input: { enrollmentId: $id, midtermScore: 15.0, finalScore: 9.0 }) {
                message
              }
            }
            """,
            new { id = enrollmentId });
        Assert.Equal("VALIDATION_ERROR", valRoot.GetProperty("errors")[0].GetProperty("extensions").GetProperty("code").GetString());
    }

    [Fact]
    public async Task AggregationFieldsOnLists_ShouldResolveForEveryItemWithoutSelectingParentFields()
    {
        // Parent chỉ chọn mã; field tổng hợp vẫn phải có đủ dữ liệu của cả hai service.
        var (root, _) = await PostGraphQlAsync(
            cluster.GatewayHttpClient,
            "graphql",
            """
            query {
              students {
                studentCode
                academicSummary { fullName major registeredCredits }
              }
              courses {
                courseCode
                enrollmentStats { title maxCapacity remainingSeats }
              }
              enrollments(studentCode: "SV001", semester: "2025-2026-1") {
                enrolledAt
              }
            }
            """);

        Assert.False(root.TryGetProperty("errors", out _));
        var data = root.GetProperty("data");

        var students = data.GetProperty("students");
        Assert.True(students.GetArrayLength() >= 8);
        Assert.All(students.EnumerateArray(), s =>
        {
            var summary = s.GetProperty("academicSummary");
            Assert.False(string.IsNullOrWhiteSpace(summary.GetProperty("fullName").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(summary.GetProperty("major").GetString()));
        });

        var sv001 = students.EnumerateArray()
            .First(s => s.GetProperty("studentCode").GetString() == "SV001")
            .GetProperty("academicSummary");
        Assert.Equal("Nguyễn Minh Anh", sv001.GetProperty("fullName").GetString());
        Assert.True(sv001.GetProperty("registeredCredits").GetInt32() >= 15);

        var courses = data.GetProperty("courses");
        Assert.True(courses.GetArrayLength() >= 8);
        Assert.All(courses.EnumerateArray(), c =>
        {
            var stats = c.GetProperty("enrollmentStats");
            Assert.False(string.IsNullOrWhiteSpace(stats.GetProperty("title").GetString()));
            Assert.True(stats.GetProperty("maxCapacity").GetInt32() > 0);
        });

        // Thời điểm đăng ký được lưu theo UTC và phải trả về đúng UTC trên mọi loại database.
        Assert.All(data.GetProperty("enrollments").EnumerateArray(), e =>
            Assert.EndsWith("Z", e.GetProperty("enrolledAt").GetString()));
    }

    [Fact]
    public async Task WebClient_ShouldServePortalAndProxyGraphQlRequests()
    {
        var html = await cluster.WebClientHttpClient.GetStringAsync("/");
        Assert.Contains("Cổng Tra Cứu Dữ Liệu Học Tập", html);

        var (proxyRoot, corrId) = await PostGraphQlAsync(
            cluster.WebClientHttpClient,
            "api/graphql",
            """
            query {
              courses {
                courseCode
                title
              }
            }
            """,
            correlationId: "web-proxy-test");

        Assert.Equal("web-proxy-test", corrId);
        Assert.False(proxyRoot.TryGetProperty("errors", out _));
        Assert.Equal(8, proxyRoot.GetProperty("data").GetProperty("courses").GetArrayLength());
    }

    [Fact]
    public async Task FaultTolerance_WhenCourseServiceStops_StudentQueriesKeepWorkingAndNestedCourseMapsErrorAndRecovers()
    {
        await cluster.StopCourseServiceAsync();
        try
        {
            // 1. Gateway health degrades gracefully without crashing
            var healthResp = await cluster.GatewayHttpClient.GetAsync("health");
            Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);
            var healthJson = await healthResp.Content.ReadAsStringAsync();
            Assert.Contains("Degraded", healthJson);

            // 2. Pure StudentService query continues operating normally
            var (studentsRoot, _) = await PostGraphQlAsync(
                cluster.GatewayHttpClient,
                "graphql",
                """
                query {
                  students {
                    studentCode
                    fullName
                  }
                }
                """);
            Assert.False(studentsRoot.TryGetProperty("errors", out _));
            Assert.True(studentsRoot.GetProperty("data").GetProperty("students").GetArrayLength() >= 8);

            // 3. Nested query returns partial data (student + enrollments) + DOWNSTREAM_UNAVAILABLE on course
            var (partialRoot, _) = await PostGraphQlAsync(
                cluster.GatewayHttpClient,
                "graphql",
                """
                query {
                  student(studentCode: "SV001") {
                    studentCode
                    fullName
                    enrollments(semester: "2025-2026-1") {
                      semester
                      status
                      course {
                        title
                      }
                    }
                  }
                }
                """);

            var student = partialRoot.GetProperty("data").GetProperty("student");
            Assert.Equal("SV001", student.GetProperty("studentCode").GetString());
            var enrollments = student.GetProperty("enrollments");
            Assert.Equal(2, enrollments.GetArrayLength());
            Assert.Equal(JsonValueKind.Null, enrollments[0].GetProperty("course").ValueKind);

            var errors = partialRoot.GetProperty("errors");
            Assert.True(errors.GetArrayLength() >= 1);
            var ext = errors[0].GetProperty("extensions");
            Assert.Equal("DOWNSTREAM_UNAVAILABLE", ext.GetProperty("code").GetString());
            Assert.Equal("CourseService", ext.GetProperty("service").GetString());
        }
        finally
        {
            // 4. Restart CourseService and verify automatic recovery
            await cluster.RestartCourseServiceAsync();
        }

        // Gateway thử nối lại kênh gRPC theo chu kỳ GrpcClient:MaxReconnectBackoffMs (1 giây),
        // nên truy vấn có thể còn lỗi trong khoảnh khắc đầu; phải phục hồi trong vài giây.
        JsonElement recoveredRoot;
        var recoveryDeadline = DateTime.UtcNow.AddSeconds(5);
        while (true)
        {
            (recoveredRoot, _) = await PostGraphQlAsync(
                cluster.GatewayHttpClient,
                "graphql",
                """
                query {
                  student(studentCode: "SV001") {
                    studentCode
                    enrollments(semester: "2025-2026-1") {
                      course {
                        courseCode
                        title
                      }
                    }
                  }
                }
                """);

            if (!recoveredRoot.TryGetProperty("errors", out _) || DateTime.UtcNow >= recoveryDeadline)
            {
                break;
            }

            await Task.Delay(200);
        }

        Assert.False(recoveredRoot.TryGetProperty("errors", out _));
        var recoveredCourse = recoveredRoot
            .GetProperty("data")
            .GetProperty("student")
            .GetProperty("enrollments")[0]
            .GetProperty("course");
        Assert.False(string.IsNullOrWhiteSpace(recoveredCourse.GetProperty("title").GetString()));
    }
}
