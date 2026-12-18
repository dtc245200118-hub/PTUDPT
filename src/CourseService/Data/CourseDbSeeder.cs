using CourseService.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourseService.Data;

public static class CourseDbSeeder
{
    public static async Task EnsureCreatedAndSeedAsync(
        IServiceProvider services,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        const int maxRetries = 8;
        for (var attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                await using var scope = services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CourseDbContext>();

                var connectionString = db.Database.GetConnectionString();
                if (db.Database.IsSqlite() && !string.IsNullOrWhiteSpace(connectionString))
                {
                    var builder = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString);
                    var dir = Path.GetDirectoryName(builder.DataSource);
                    if (!string.IsNullOrWhiteSpace(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                }

                await db.Database.EnsureCreatedAsync(cancellationToken);

                if (await db.Courses.AnyAsync(cancellationToken))
                {
                    logger.LogInformation("Course database already initialized with existing data.");
                    return;
                }

                var courses = CreateSeedCourses();
                await db.Courses.AddRangeAsync(courses, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);

                logger.LogInformation("Seeded {CourseCount} courses into Course DB.", courses.Count);
                return;
            }
            catch (Exception ex) when (attempt < maxRetries)
            {
                logger.LogWarning(
                    ex,
                    "Failed to initialize Course DB on attempt {Attempt}/{MaxRetries}. Retrying in 2s...",
                    attempt,
                    maxRetries);
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
    }

    private static List<CourseEntity> CreateSeedCourses() =>
    [
        new()
        {
            CourseCode = "IT4010",
            Title = "Phát triển ứng dụng phân tán",
            Credits = 3,
            Department = "Công nghệ phần mềm",
            Instructor = "TS. Nguyễn Văn Hùng",
            SemesterOffered = "2025-2026-2",
            MaxCapacity = 40,
            Description = "Thiết kế và xây dựng hệ thống phân tán sử dụng REST, gRPC, GraphQL, hàng đợi thông điệp và container.",
            IsActive = true
        },
        new()
        {
            CourseCode = "IT4020",
            Title = "Kiến trúc hướng dịch vụ và Microservices",
            Credits = 3,
            Department = "Công nghệ phần mềm",
            Instructor = "PGS.TS. Trần Thị Mai",
            SemesterOffered = "2025-2026-2",
            MaxCapacity = 35,
            Description = "Nguyên lý thiết kế microservices, API Gateway, service discovery, resilience và quan sát hệ thống.",
            IsActive = true
        },
        new()
        {
            CourseCode = "IT3080",
            Title = "Cơ sở dữ liệu phân tán",
            Credits = 3,
            Department = "Hệ thống thông tin",
            Instructor = "TS. Lê Hoàng Nam",
            SemesterOffered = "2025-2026-1",
            MaxCapacity = 45,
            Description = "Phân mảnh dữ liệu, nhân bản, giao dịch phân tán 2PC, định lý CAP và đồng bộ hóa dữ liệu.",
            IsActive = true
        },
        new()
        {
            CourseCode = "IT3120",
            Title = "Mạng máy tính nâng cao",
            Credits = 3,
            Department = "Mạng và An toàn",
            Instructor = "TS. Phạm Tuấn Anh",
            SemesterOffered = "2025-2026-1",
            MaxCapacity = 50,
            Description = "Giao thức tầng truyền tải, HTTP/2, HTTP/3, định tuyến động và bảo mật lưu lượng mạng.",
            IsActive = true
        },
        new()
        {
            CourseCode = "IT4150",
            Title = "Học máy và Khai phá dữ liệu",
            Credits = 4,
            Department = "Khoa học dữ liệu",
            Instructor = "PGS.TS. Đỗ Minh Tuấn",
            SemesterOffered = "2025-2026-2",
            MaxCapacity = 30,
            Description = "Các thuật toán học có giám sát, không giám sát, đánh giá mô hình và ứng dụng thực tiễn.",
            IsActive = true
        },
        new()
        {
            CourseCode = "IT3040",
            Title = "Lập trình Web hiện đại",
            Credits = 3,
            Department = "Công nghệ phần mềm",
            Instructor = "ThS. Vũ Ngọc Ánh",
            SemesterOffered = "2025-2026-1",
            MaxCapacity = 45,
            Description = "Kiến trúc SPA, Web API với ASP.NET Core, GraphQL client, bảo mật web và tối ưu hiệu năng.",
            IsActive = true
        },
        new()
        {
            CourseCode = "IT4210",
            Title = "Điện toán đám mây",
            Credits = 3,
            Department = "Mạng và An toàn",
            Instructor = "TS. Hoàng Gia Bảo",
            SemesterOffered = "2026-2027-1",
            MaxCapacity = 35,
            Description = "Ảo hóa, Docker, Kubernetes, CI/CD và thiết kế ứng dụng cloud-native.",
            IsActive = true
        },
        new()
        {
            CourseCode = "IT4990",
            Title = "Khóa luận tốt nghiệp",
            Credits = 6,
            Department = "Công nghệ phần mềm",
            Instructor = "Hội đồng Khoa CNTT",
            SemesterOffered = "2026-2027-1",
            MaxCapacity = 20,
            Description = "Đề tài nghiên cứu và phát triển hệ thống phần mềm hoàn chỉnh cuối khóa.",
            IsActive = true
        }
    ];
}
