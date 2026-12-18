using GraphQlGateway.GraphQL.Errors;
using GraphQlGateway.GraphQL.Types;
using StudyPortal.Grpc.Course;
using StudyPortal.Grpc.Student;

namespace GraphQlGateway.Services;

public sealed class AcademicAggregatorService(
    StudentGrpc.StudentGrpcClient studentClient,
    CourseGrpc.CourseGrpcClient courseClient,
    GrpcExecutor executor)
{
    public async Task<StudentAcademicSummary> GetStudentAcademicSummaryAsync(
        string studentCode,
        string? semester,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(studentCode))
        {
            throw new GatewayException(
                "VALIDATION_ERROR",
                "GraphQlGateway",
                "InvalidArgument",
                "studentCode is required.");
        }

        var normalizedCode = studentCode.Trim().ToUpperInvariant();
        var normalizedSemester = string.IsNullOrWhiteSpace(semester) ? null : semester.Trim();

        var studentReply = await executor.ExecuteReadAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.GetStudentByCodeAsync),
            opts => studentClient.GetStudentByCodeAsync(
                new GetStudentByCodeRequest { StudentCode = normalizedCode },
                opts).ResponseAsync,
            cancellationToken);

        var student = studentReply.Student.ToStudent();

        var enrollmentsReply = await executor.ExecuteReadAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.GetEnrollmentsByStudentIdsAsync),
            opts => studentClient.GetEnrollmentsByStudentIdsAsync(
                new GetEnrollmentsByStudentIdsRequest
                {
                    StudentIds = { student.Id },
                    Semester = normalizedSemester ?? string.Empty
                },
                opts).ResponseAsync,
            cancellationToken);

        var enrollments = enrollmentsReply.Enrollments.Select(e => e.ToEnrollment()).ToList();

        var courseMap = new Dictionary<int, Course>();
        var courseIds = enrollments.Select(e => e.CourseId).Distinct().ToList();
        if (courseIds.Count > 0)
        {
            var req = new GetCoursesByIdsRequest();
            req.Ids.AddRange(courseIds);

            var coursesReply = await executor.ExecuteReadAsync(
                "CourseService",
                nameof(CourseGrpc.CourseGrpcClient.GetCoursesByIdsAsync),
                opts => courseClient.GetCoursesByIdsAsync(req, opts).ResponseAsync,
                cancellationToken);

            courseMap = coursesReply.Courses.ToDictionary(c => c.Id, c => c.ToCourse());
        }

        return BuildStudentAcademicSummary(student, enrollments, courseMap, normalizedSemester);
    }

    public async Task<StudentAcademicSummary?> GetStudentAcademicSummaryOptionalAsync(
        string studentCode,
        string? semester,
        CancellationToken cancellationToken) =>
        await GetStudentAcademicSummaryAsync(studentCode, semester, cancellationToken);

    public async Task<CourseEnrollmentStats?> GetCourseEnrollmentStatsOptionalAsync(
        string courseCode,
        string? semester,
        CancellationToken cancellationToken) =>
        await GetCourseEnrollmentStatsAsync(courseCode, semester, cancellationToken);

    public async Task<CourseEnrollmentStats> GetCourseEnrollmentStatsAsync(
        string courseCode,
        string? semester,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(courseCode))
        {
            throw new GatewayException(
                "VALIDATION_ERROR",
                "GraphQlGateway",
                "InvalidArgument",
                "courseCode is required.");
        }

        var normalizedCode = courseCode.Trim().ToUpperInvariant();
        var normalizedSemester = string.IsNullOrWhiteSpace(semester) ? null : semester.Trim();

        var courseReply = await executor.ExecuteReadAsync(
            "CourseService",
            nameof(CourseGrpc.CourseGrpcClient.GetCourseByCodeAsync),
            opts => courseClient.GetCourseByCodeAsync(
                new GetCourseByCodeRequest { CourseCode = normalizedCode },
                opts).ResponseAsync,
            cancellationToken);

        var course = courseReply.Course.ToCourse();

        var enrollmentsReply = await executor.ExecuteReadAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.GetEnrollmentsByCourseIdsAsync),
            opts => studentClient.GetEnrollmentsByCourseIdsAsync(
                new GetEnrollmentsByCourseIdsRequest
                {
                    CourseIds = { course.Id },
                    Semester = normalizedSemester ?? string.Empty
                },
                opts).ResponseAsync,
            cancellationToken);

        var enrollments = enrollmentsReply.Enrollments.Select(e => e.ToEnrollment()).ToList();
        return BuildCourseEnrollmentStats(course, enrollments, normalizedSemester);
    }

    public async Task<SemesterOverview> GetSemesterOverviewAsync(
        string semester,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(semester))
        {
            throw new GatewayException(
                "VALIDATION_ERROR",
                "GraphQlGateway",
                "InvalidArgument",
                "semester is required.");
        }

        var normalizedSemester = semester.Trim();

        // Query both independent microservices concurrently via gRPC
        var enrollmentsTask = executor.ExecuteReadAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.GetEnrollmentsAsync),
            opts => studentClient.GetEnrollmentsAsync(
                new GetEnrollmentsRequest { Semester = normalizedSemester },
                opts).ResponseAsync,
            cancellationToken);

        var coursesTask = executor.ExecuteReadAsync(
            "CourseService",
            nameof(CourseGrpc.CourseGrpcClient.GetCoursesAsync),
            opts => courseClient.GetCoursesAsync(new GetCoursesRequest(), opts).ResponseAsync,
            cancellationToken);

        await Task.WhenAll(enrollmentsTask, coursesTask);

        var enrollments = enrollmentsTask.Result.Enrollments.Select(e => e.ToEnrollment()).ToList();
        var courses = coursesTask.Result.Courses.Select(c => c.ToCourse()).ToList();

        return BuildSemesterOverview(normalizedSemester, courses, enrollments);
    }

    public static StudentAcademicSummary BuildStudentAcademicSummary(
        Student student,
        IReadOnlyList<Enrollment> enrollments,
        IReadOnlyDictionary<int, Course> courseMap,
        string? semesterFilter)
    {
        var details = new List<TranscriptItem>(enrollments.Count);
        var registeredCredits = 0;
        var earnedCredits = 0;
        var gradedCredits = 0;
        var weightedSum4 = 0.0;
        var weightedSum10 = 0.0;

        foreach (var e in enrollments)
        {
            courseMap.TryGetValue(e.CourseId, out var course);
            var credits = course?.Credits ?? 0;

            if (e.Status != EnrollmentStatus.Dropped)
            {
                registeredCredits += credits;
            }

            if (e.Status == EnrollmentStatus.Completed)
            {
                earnedCredits += credits;
            }

            if (credits > 0 &&
                e.TotalScore.HasValue &&
                e.GradePoint.HasValue &&
                e.Status is EnrollmentStatus.Completed or EnrollmentStatus.Failed)
            {
                gradedCredits += credits;
                weightedSum4 += e.GradePoint.Value * credits;
                weightedSum10 += e.TotalScore.Value * credits;
            }

            details.Add(new TranscriptItem
            {
                EnrollmentId = e.Id,
                CourseCode = course?.CourseCode ?? e.CourseCode,
                CourseTitle = course?.Title ?? e.CourseCode,
                Credits = credits,
                Department = course?.Department ?? string.Empty,
                Semester = e.Semester,
                Status = e.Status,
                MidtermScore = e.MidtermScore,
                FinalScore = e.FinalScore,
                TotalScore = e.TotalScore,
                GradePoint = e.GradePoint,
                LetterGrade = e.LetterGrade
            });
        }

        var gpa4 = gradedCredits > 0 ? Math.Round(weightedSum4 / gradedCredits, 2) : 0.0;
        var gpa10 = gradedCredits > 0 ? Math.Round(weightedSum10 / gradedCredits, 2) : 0.0;

        var standing = gradedCredits == 0
            ? "Chưa có điểm tổng kết"
            : gpa4 switch
            {
                >= 3.6 => "Xuất sắc",
                >= 3.2 => "Giỏi",
                >= 2.5 => "Khá",
                >= 2.0 => "Trung bình",
                _ => "Cảnh báo học vụ"
            };

        return new StudentAcademicSummary
        {
            StudentCode = student.StudentCode,
            FullName = student.FullName,
            Major = student.Major,
            SemesterFilter = semesterFilter,
            TotalCourses = enrollments.Count,
            CompletedCourses = enrollments.Count(e => e.Status == EnrollmentStatus.Completed),
            EnrolledCourses = enrollments.Count(e => e.Status == EnrollmentStatus.Enrolled),
            DroppedCourses = enrollments.Count(e => e.Status == EnrollmentStatus.Dropped),
            FailedCourses = enrollments.Count(e => e.Status == EnrollmentStatus.Failed),
            RegisteredCredits = registeredCredits,
            EarnedCredits = earnedCredits,
            GpaScale4 = gpa4,
            GpaScale10 = gpa10,
            AcademicStanding = standing,
            CourseDetails = details
        };
    }

    public static CourseEnrollmentStats BuildCourseEnrollmentStats(
        Course course,
        IReadOnlyList<Enrollment> enrollments,
        string? semesterFilter)
    {
        var enrolledCount = enrollments.Count(e => e.Status == EnrollmentStatus.Enrolled);
        var completedCount = enrollments.Count(e => e.Status == EnrollmentStatus.Completed);
        var droppedCount = enrollments.Count(e => e.Status == EnrollmentStatus.Dropped);
        var failedCount = enrollments.Count(e => e.Status == EnrollmentStatus.Failed);

        var occupiedSeats = enrolledCount + completedCount + failedCount;
        var remainingSeats = Math.Max(0, course.MaxCapacity - occupiedSeats);

        var gradedScores = enrollments
            .Where(e => e.TotalScore.HasValue && e.Status is EnrollmentStatus.Completed or EnrollmentStatus.Failed)
            .Select(e => e.TotalScore!.Value)
            .ToList();

        double? averageScore = gradedScores.Count > 0
            ? Math.Round(gradedScores.Average(), 2)
            : null;

        return new CourseEnrollmentStats
        {
            CourseCode = course.CourseCode,
            Title = course.Title,
            Credits = course.Credits,
            MaxCapacity = course.MaxCapacity,
            SemesterFilter = semesterFilter,
            EnrolledCount = enrolledCount,
            CompletedCount = completedCount,
            DroppedCount = droppedCount,
            FailedCount = failedCount,
            RemainingSeats = remainingSeats,
            AverageTotalScore = averageScore
        };
    }

    public static SemesterOverview BuildSemesterOverview(
        string semester,
        IReadOnlyList<Course> courses,
        IReadOnlyList<Enrollment> enrollments)
    {
        var enrollmentsByCourse = enrollments
            .GroupBy(e => e.CourseId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Enrollment>)g.ToList());

        var breakdowns = new List<CourseEnrollmentStats>();
        foreach (var course in courses)
        {
            if (enrollmentsByCourse.TryGetValue(course.Id, out var courseEnrollments) && courseEnrollments.Count > 0)
            {
                breakdowns.Add(BuildCourseEnrollmentStats(course, courseEnrollments, semester));
            }
        }

        var graded = enrollments
            .Where(e => e.TotalScore.HasValue && e.Status is EnrollmentStatus.Completed or EnrollmentStatus.Failed)
            .ToList();

        double? avgScore = graded.Count > 0
            ? Math.Round(graded.Average(e => e.TotalScore!.Value), 2)
            : null;

        double? passRate = graded.Count > 0
            ? Math.Round(graded.Count(e => e.Status == EnrollmentStatus.Completed) * 100.0 / graded.Count, 2)
            : null;

        return new SemesterOverview
        {
            Semester = semester,
            TotalEnrollments = enrollments.Count,
            DistinctStudents = enrollments.Select(e => e.StudentId).Distinct().Count(),
            DistinctCourses = enrollments.Select(e => e.CourseId).Distinct().Count(),
            AverageScore = avgScore,
            PassRatePercent = passRate,
            CourseBreakdowns = breakdowns
        };
    }
}
