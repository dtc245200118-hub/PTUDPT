namespace CourseService.Entities;

public sealed class CourseEntity
{
    public int Id { get; set; }
    public required string CourseCode { get; set; }
    public required string Title { get; set; }
    public int Credits { get; set; }
    public required string Department { get; set; }
    public required string Instructor { get; set; }
    public required string SemesterOffered { get; set; }
    public int MaxCapacity { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}
