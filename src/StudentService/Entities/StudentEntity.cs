namespace StudentService.Entities;

public sealed class StudentEntity
{
    public int Id { get; set; }
    public required string StudentCode { get; set; }
    public required string FullName { get; set; }
    public required string Email { get; set; }
    public required string Major { get; set; }
    public int CohortYear { get; set; }
    public string AcademicStatus { get; set; } = "Active";

    public List<EnrollmentEntity> Enrollments { get; set; } = [];
}
