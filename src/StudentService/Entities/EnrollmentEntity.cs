namespace StudentService.Entities;

public sealed class EnrollmentEntity
{
    public int Id { get; set; }
    public int StudentId { get; set; }
    public int CourseId { get; set; }
    public required string CourseCode { get; set; }
    public required string Semester { get; set; }
    public string Status { get; set; } = "Enrolled";
    public double? MidtermScore { get; set; }
    public double? FinalScore { get; set; }
    public double? TotalScore { get; set; }
    public double? GradePoint { get; set; }
    public string? LetterGrade { get; set; }
    public DateTime EnrolledAt { get; set; } = DateTime.UtcNow;

    public StudentEntity? Student { get; set; }
}
