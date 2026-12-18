using HotChocolate;

namespace GraphQlGateway.GraphQL.Types;

[GraphQLDescription("Bảng điểm tổng hợp của sinh viên kết hợp dữ liệu từ Student Service và Course Service")]
public sealed class StudentAcademicSummary
{
    public string StudentCode { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Major { get; init; } = string.Empty;
    public string? SemesterFilter { get; init; }
    public int TotalCourses { get; init; }
    public int CompletedCourses { get; init; }
    public int EnrolledCourses { get; init; }
    public int DroppedCourses { get; init; }
    public int FailedCourses { get; init; }
    public int RegisteredCredits { get; init; }
    public int EarnedCredits { get; init; }
    public double GpaScale4 { get; init; }
    public double GpaScale10 { get; init; }
    public string AcademicStanding { get; init; } = string.Empty;
    public IReadOnlyList<TranscriptItem> CourseDetails { get; init; } = [];
}

[GraphQLDescription("Chi tiết một học phần trong bảng điểm tổng hợp")]
public sealed class TranscriptItem
{
    public int EnrollmentId { get; init; }
    public string CourseCode { get; init; } = string.Empty;
    public string CourseTitle { get; init; } = string.Empty;
    public int Credits { get; init; }
    public string Department { get; init; } = string.Empty;
    public string Semester { get; init; } = string.Empty;
    public EnrollmentStatus Status { get; init; }
    public double? MidtermScore { get; init; }
    public double? FinalScore { get; init; }
    public double? TotalScore { get; init; }
    public double? GradePoint { get; init; }
    public string? LetterGrade { get; init; }
}

[GraphQLDescription("Thống kê đăng ký và kết quả học tập của một học phần")]
public sealed class CourseEnrollmentStats
{
    public string CourseCode { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public int Credits { get; init; }
    public int MaxCapacity { get; init; }
    public string? SemesterFilter { get; init; }
    public int EnrolledCount { get; init; }
    public int CompletedCount { get; init; }
    public int DroppedCount { get; init; }
    public int FailedCount { get; init; }
    public int RemainingSeats { get; init; }
    public double? AverageTotalScore { get; init; }
}

[GraphQLDescription("Báo cáo tổng quan toàn học kỳ tổng hợp dữ liệu từ Student Service và Course Service")]
public sealed class SemesterOverview
{
    public string Semester { get; init; } = string.Empty;
    public int TotalEnrollments { get; init; }
    public int DistinctStudents { get; init; }
    public int DistinctCourses { get; init; }
    public double? AverageScore { get; init; }
    public double? PassRatePercent { get; init; }
    public IReadOnlyList<CourseEnrollmentStats> CourseBreakdowns { get; init; } = [];
}
