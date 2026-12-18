using GraphQlGateway.GraphQL.Types;
using GraphQlGateway.Services;
using StudyPortal.Shared;
using Xunit;

namespace StudyPortal.Tests;

public sealed class UnitTests
{
    [Theory]
    [InlineData(9.0, 9.5, 9.3, 4.0, "A+", true)]
    [InlineData(8.5, 8.8, 8.68, 4.0, "A", true)]
    [InlineData(8.0, 8.2, 8.12, 3.5, "B+", true)]
    [InlineData(7.0, 7.5, 7.3, 3.0, "B", true)]
    [InlineData(5.5, 6.0, 5.8, 2.0, "C", true)]
    [InlineData(3.5, 3.0, 3.2, 0.0, "F", false)]
    public void GradeCalculator_ShouldComputeExpectedScoresAndGrades(
        double midterm,
        double final,
        double expectedTotal,
        double expectedGpa,
        string expectedLetter,
        bool expectedPassed)
    {
        var result = GradeCalculator.Compute(midterm, final);

        Assert.Equal(expectedTotal, result.TotalScore);
        Assert.Equal(expectedGpa, result.GradePoint);
        Assert.Equal(expectedLetter, result.LetterGrade);
        Assert.Equal(expectedPassed, result.Passed);
    }

    [Fact]
    public void GradeCalculator_ShouldThrow_WhenScoreOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GradeCalculator.Compute(10.5, 8.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => GradeCalculator.Compute(8.0, -0.5));
    }

    [Fact]
    public void AcademicAggregator_ShouldComputeWeightedGpaAndCreditsCorrectly()
    {
        var student = new Student
        {
            Id = 1,
            StudentCode = "SV001",
            FullName = "Nguyễn Minh Anh",
            Major = "Kỹ thuật phần mềm"
        };

        var courses = new Dictionary<int, Course>
        {
            [1] = new() { Id = 1, CourseCode = "IT4010", Title = "PTUDPT", Credits = 3, MaxCapacity = 40 },
            [2] = new() { Id = 2, CourseCode = "IT4150", Title = "ML", Credits = 4, MaxCapacity = 30 },
            [3] = new() { Id = 3, CourseCode = "IT3040", Title = "Web", Credits = 3, MaxCapacity = 45 }
        };

        var enrollments = new List<Enrollment>
        {
            new()
            {
                Id = 1, StudentId = 1, CourseId = 1, CourseCode = "IT4010", Semester = "2025-2026-2",
                Status = EnrollmentStatus.Completed, TotalScore = 9.0, GradePoint = 4.0, LetterGrade = "A+"
            },
            new()
            {
                Id = 2, StudentId = 1, CourseId = 2, CourseCode = "IT4150", Semester = "2025-2026-2",
                Status = EnrollmentStatus.Failed, TotalScore = 3.0, GradePoint = 0.0, LetterGrade = "F"
            },
            new()
            {
                Id = 3, StudentId = 1, CourseId = 3, CourseCode = "IT3040", Semester = "2025-2026-2",
                Status = EnrollmentStatus.Dropped
            }
        };

        var summary = AcademicAggregatorService.BuildStudentAcademicSummary(student, enrollments, courses, "2025-2026-2");

        // Dropped does not count toward registered credits; Failed counts toward registered & graded GPA, not earned
        Assert.Equal(7, summary.RegisteredCredits);
        Assert.Equal(3, summary.EarnedCredits);
        // Weighted GPA4 = (4.0*3 + 0.0*4) / 7 = 12 / 7 = 1.71
        Assert.Equal(1.71, summary.GpaScale4);
        // Weighted GPA10 = (9.0*3 + 3.0*4) / 7 = 39 / 7 = 5.57
        Assert.Equal(5.57, summary.GpaScale10);
        Assert.Equal("Cảnh báo học vụ", summary.AcademicStanding);
        Assert.Equal(3, summary.CourseDetails.Count);
    }

    [Fact]
    public void AcademicAggregator_ShouldComputeCourseStatsAndRemainingSeats()
    {
        var course = new Course { Id = 1, CourseCode = "IT4010", Title = "PTUDPT", Credits = 3, MaxCapacity = 40 };
        var enrollments = new List<Enrollment>
        {
            new() { Id = 1, CourseId = 1, Status = EnrollmentStatus.Completed, TotalScore = 8.5 },
            new() { Id = 2, CourseId = 1, Status = EnrollmentStatus.Enrolled },
            new() { Id = 3, CourseId = 1, Status = EnrollmentStatus.Dropped }
        };

        var stats = AcademicAggregatorService.BuildCourseEnrollmentStats(course, enrollments, "2025-2026-2");

        Assert.Equal(1, stats.EnrolledCount);
        Assert.Equal(1, stats.CompletedCount);
        Assert.Equal(1, stats.DroppedCount);
        Assert.Equal(38, stats.RemainingSeats);
        Assert.Equal(8.5, stats.AverageTotalScore);
    }
}
