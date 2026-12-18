using Microsoft.EntityFrameworkCore;
using StudentService.Entities;
using StudyPortal.Shared;

namespace StudentService.Data;

public static class StudentDbSeeder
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
                var db = scope.ServiceProvider.GetRequiredService<StudentDbContext>();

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

                if (await db.Students.AnyAsync(cancellationToken))
                {
                    logger.LogInformation("Student database already initialized with existing data.");
                    return;
                }

                var students = CreateSeedStudents();
                await db.Students.AddRangeAsync(students, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);

                var enrollments = CreateSeedEnrollments(students);
                await db.Enrollments.AddRangeAsync(enrollments, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);

                logger.LogInformation(
                    "Seeded {StudentCount} students and {EnrollmentCount} enrollments into Student DB.",
                    students.Count,
                    enrollments.Count);
                return;
            }
            catch (Exception ex) when (attempt < maxRetries)
            {
                logger.LogWarning(
                    ex,
                    "Failed to initialize Student DB on attempt {Attempt}/{MaxRetries}. Retrying in 2s...",
                    attempt,
                    maxRetries);
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
    }

    private static List<StudentEntity> CreateSeedStudents() =>
    [
        new()
        {
            StudentCode = "SV001",
            FullName = "Nguyễn Minh Anh",
            Email = "anh.nm23001@ictu.edu.vn",
            Major = "Kỹ thuật phần mềm",
            CohortYear = 2023,
            AcademicStatus = "Active"
        },
        new()
        {
            StudentCode = "SV002",
            FullName = "Trần Quốc Bảo",
            Email = "bao.tq23002@ictu.edu.vn",
            Major = "Khoa học máy tính",
            CohortYear = 2023,
            AcademicStatus = "Active"
        },
        new()
        {
            StudentCode = "SV003",
            FullName = "Lê Thị Hương Giang",
            Email = "giang.lth23003@ictu.edu.vn",
            Major = "Hệ thống thông tin",
            CohortYear = 2023,
            AcademicStatus = "Active"
        },
        new()
        {
            StudentCode = "SV004",
            FullName = "Phạm Đức Huy",
            Email = "huy.pd24004@ictu.edu.vn",
            Major = "Kỹ thuật phần mềm",
            CohortYear = 2024,
            AcademicStatus = "Active"
        },
        new()
        {
            StudentCode = "SV005",
            FullName = "Hoàng Lan Phương",
            Email = "phuong.hl24005@ictu.edu.vn",
            Major = "Trí tuệ nhân tạo",
            CohortYear = 2024,
            AcademicStatus = "Active"
        },
        new()
        {
            StudentCode = "SV006",
            FullName = "Vũ Thành Long",
            Email = "long.vt22006@ictu.edu.vn",
            Major = "An toàn thông tin",
            CohortYear = 2022,
            AcademicStatus = "Active"
        },
        new()
        {
            StudentCode = "SV007",
            FullName = "Đặng Thu Trang",
            Email = "trang.dt22007@ictu.edu.vn",
            Major = "Hệ thống thông tin",
            CohortYear = 2022,
            AcademicStatus = "OnLeave"
        },
        new()
        {
            StudentCode = "SV008",
            FullName = "Bùi Quang Khải",
            Email = "khai.bq21008@ictu.edu.vn",
            Major = "Khoa học máy tính",
            CohortYear = 2021,
            AcademicStatus = "Graduated"
        }
    ];

    private static List<EnrollmentEntity> CreateSeedEnrollments(List<StudentEntity> students)
    {
        var byCode = students.ToDictionary(s => s.StudentCode);
        var baseDate = new DateTime(2025, 9, 5, 8, 0, 0, DateTimeKind.Utc);

        static EnrollmentEntity Graded(
            StudentEntity student,
            int courseId,
            string courseCode,
            string semester,
            double midterm,
            double final,
            DateTime enrolledAt)
        {
            var (total, gpa, letter, passed) = GradeCalculator.Compute(midterm, final);
            return new EnrollmentEntity
            {
                StudentId = student.Id,
                CourseId = courseId,
                CourseCode = courseCode,
                Semester = semester,
                Status = passed ? "Completed" : "Failed",
                MidtermScore = midterm,
                FinalScore = final,
                TotalScore = total,
                GradePoint = gpa,
                LetterGrade = letter,
                EnrolledAt = enrolledAt
            };
        }

        static EnrollmentEntity Active(
            StudentEntity student,
            int courseId,
            string courseCode,
            string semester,
            string status,
            DateTime enrolledAt) =>
            new()
            {
                StudentId = student.Id,
                CourseId = courseId,
                CourseCode = courseCode,
                Semester = semester,
                Status = status,
                EnrolledAt = enrolledAt
            };

        return
        [
            // SV001 - Nguyễn Minh Anh
            Graded(byCode["SV001"], 3, "IT3080", "2025-2026-1", 8.5, 9.0, baseDate),
            Graded(byCode["SV001"], 6, "IT3040", "2025-2026-1", 9.0, 9.2, baseDate.AddDays(1)),
            Graded(byCode["SV001"], 1, "IT4010", "2025-2026-2", 8.5, 8.8, baseDate.AddMonths(4)),
            Active(byCode["SV001"], 2, "IT4020", "2025-2026-2", "Enrolled", baseDate.AddMonths(4).AddDays(2)),
            Active(byCode["SV001"], 7, "IT4210", "2026-2027-1", "Enrolled", baseDate.AddMonths(11)),

            // SV002 - Trần Quốc Bảo
            Graded(byCode["SV002"], 3, "IT3080", "2025-2026-1", 7.5, 8.0, baseDate),
            Graded(byCode["SV002"], 4, "IT3120", "2025-2026-1", 6.5, 7.0, baseDate.AddDays(2)),
            Active(byCode["SV002"], 1, "IT4010", "2025-2026-2", "Enrolled", baseDate.AddMonths(4)),
            Graded(byCode["SV002"], 5, "IT4150", "2025-2026-2", 8.0, 8.5, baseDate.AddMonths(4).AddDays(1)),

            // SV003 - Lê Thị Hương Giang
            Graded(byCode["SV003"], 3, "IT3080", "2025-2026-1", 9.0, 8.5, baseDate),
            Graded(byCode["SV003"], 6, "IT3040", "2025-2026-1", 7.0, 7.5, baseDate.AddDays(1)),
            Active(byCode["SV003"], 1, "IT4010", "2025-2026-2", "Dropped", baseDate.AddMonths(4)),
            Active(byCode["SV003"], 2, "IT4020", "2025-2026-2", "Enrolled", baseDate.AddMonths(4).AddDays(3)),

            // SV004 - Phạm Đức Huy
            Graded(byCode["SV004"], 6, "IT3040", "2025-2026-1", 3.5, 3.0, baseDate),
            Active(byCode["SV004"], 1, "IT4010", "2025-2026-2", "Enrolled", baseDate.AddMonths(4)),
            Active(byCode["SV004"], 5, "IT4150", "2025-2026-2", "Enrolled", baseDate.AddMonths(4).AddDays(2)),

            // SV005 - Hoàng Lan Phương
            Graded(byCode["SV005"], 4, "IT3120", "2025-2026-1", 8.0, 8.5, baseDate),
            Graded(byCode["SV005"], 5, "IT4150", "2025-2026-2", 9.2, 9.5, baseDate.AddMonths(4)),

            // SV006 - Vũ Thành Long
            Graded(byCode["SV006"], 4, "IT3120", "2025-2026-1", 8.5, 8.0, baseDate),
            Active(byCode["SV006"], 7, "IT4210", "2026-2027-1", "Enrolled", baseDate.AddMonths(11)),

            // SV007 - Đặng Thu Trang
            Graded(byCode["SV007"], 3, "IT3080", "2025-2026-1", 6.0, 6.5, baseDate),
            Active(byCode["SV007"], 2, "IT4020", "2025-2026-2", "Dropped", baseDate.AddMonths(4)),

            // SV008 - Bùi Quang Khải
            Graded(byCode["SV008"], 1, "IT4010", "2025-2026-2", 9.0, 9.4, baseDate.AddMonths(4)),
            Graded(byCode["SV008"], 8, "IT4990", "2026-2027-1", 9.5, 9.6, baseDate.AddMonths(10))
        ];
    }
}
