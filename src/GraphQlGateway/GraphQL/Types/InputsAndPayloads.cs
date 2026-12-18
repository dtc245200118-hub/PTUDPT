using HotChocolate;

namespace GraphQlGateway.GraphQL.Types;

public sealed record EnrollStudentInput(
    [property: GraphQLDescription("Mã sinh viên, ví dụ SV001")] string StudentCode,
    [property: GraphQLDescription("Mã học phần, ví dụ IT4010")] string CourseCode,
    [property: GraphQLDescription("Học kỳ đăng ký, ví dụ 2025-2026-2")] string Semester);

public sealed record UpdateEnrollmentGradeInput(
    [property: GraphQLDescription("ID bản ghi đăng ký học phần")] int EnrollmentId,
    [property: GraphQLDescription("Điểm giữa kỳ (0 - 10, trọng số 40%)")] double MidtermScore,
    [property: GraphQLDescription("Điểm cuối kỳ (0 - 10, trọng số 60%)")] double FinalScore);

public sealed record UpdateEnrollmentStatusInput(
    [property: GraphQLDescription("ID bản ghi đăng ký học phần")] int EnrollmentId,
    [property: GraphQLDescription("Trạng thái mới của lượt đăng ký")] EnrollmentStatus Status);

public sealed record CreateStudentInput(
    string StudentCode,
    string FullName,
    string Email,
    string Major,
    int CohortYear,
    StudentAcademicStatus AcademicStatus = StudentAcademicStatus.Active);

public sealed record CreateCourseInput(
    string CourseCode,
    string Title,
    int Credits,
    string Department,
    string Instructor,
    string SemesterOffered,
    int MaxCapacity,
    string Description = "",
    bool IsActive = true);

public sealed record UpdateCourseCapacityInput(
    string CourseCode,
    int MaxCapacity);

public sealed record EnrollStudentPayload(
    Enrollment Enrollment,
    Student Student,
    Course Course,
    string Message);

public sealed record UpdateEnrollmentPayload(
    Enrollment Enrollment,
    string Message);

public sealed record StudentPayload(
    Student Student,
    string Message);

public sealed record CoursePayload(
    Course Course,
    string Message);
