namespace StudyPortal.Shared;

/// <summary>
/// Shared university grading scale conversion (10-point weighted score to 4-point GPA and letter grade).
/// </summary>
public static class GradeCalculator
{
    public static (double TotalScore, double GradePoint, string LetterGrade, bool Passed) Compute(
        double midtermScore,
        double finalScore)
    {
        if (midtermScore is < 0 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(midtermScore), "Midterm score must be between 0 and 10.");
        }

        if (finalScore is < 0 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(finalScore), "Final score must be between 0 and 10.");
        }

        var total = Math.Round(midtermScore * 0.4 + finalScore * 0.6, 2, MidpointRounding.AwayFromZero);
        var (gpa, letter) = total switch
        {
            >= 9.0 => (4.0, "A+"),
            >= 8.5 => (4.0, "A"),
            >= 8.0 => (3.5, "B+"),
            >= 7.0 => (3.0, "B"),
            >= 6.5 => (2.5, "C+"),
            >= 5.5 => (2.0, "C"),
            >= 5.0 => (1.5, "D+"),
            >= 4.0 => (1.0, "D"),
            _ => (0.0, "F")
        };

        return (total, gpa, letter, total >= 4.0);
    }
}
