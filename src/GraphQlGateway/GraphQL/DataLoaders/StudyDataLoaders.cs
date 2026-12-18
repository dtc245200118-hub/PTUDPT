using GraphQlGateway.GraphQL.Types;
using GraphQlGateway.Services;
using GreenDonut;
using StudyPortal.Grpc.Course;
using StudyPortal.Grpc.Student;

namespace GraphQlGateway.GraphQL.DataLoaders;

public sealed record StudentEnrollmentFilterKey(
    int StudentId,
    string? Semester,
    string? CourseCode,
    string? Status);

public sealed record CourseEnrollmentFilterKey(
    int CourseId,
    string? Semester,
    string? Status);

public sealed class CourseByIdDataLoader(
    IBatchScheduler batchScheduler,
    DataLoaderOptions options,
    CourseGrpc.CourseGrpcClient courseClient,
    GrpcExecutor executor)
    : BatchDataLoader<int, Course>(batchScheduler, options)
{
    protected override async Task<IReadOnlyDictionary<int, Course>> LoadBatchAsync(
        IReadOnlyList<int> keys,
        CancellationToken cancellationToken)
    {
        var req = new GetCoursesByIdsRequest();
        req.Ids.AddRange(keys.Distinct());

        var reply = await executor.ExecuteReadAsync(
            "CourseService",
            nameof(CourseGrpc.CourseGrpcClient.GetCoursesByIdsAsync),
            opts => courseClient.GetCoursesByIdsAsync(req, opts).ResponseAsync,
            cancellationToken);

        return reply.Courses.ToDictionary(c => c.Id, c => c.ToCourse());
    }
}

public sealed class StudentByIdDataLoader(
    IBatchScheduler batchScheduler,
    DataLoaderOptions options,
    StudentGrpc.StudentGrpcClient studentClient,
    GrpcExecutor executor)
    : BatchDataLoader<int, Student>(batchScheduler, options)
{
    protected override async Task<IReadOnlyDictionary<int, Student>> LoadBatchAsync(
        IReadOnlyList<int> keys,
        CancellationToken cancellationToken)
    {
        var req = new GetStudentsByIdsRequest();
        req.Ids.AddRange(keys.Distinct());

        var reply = await executor.ExecuteReadAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.GetStudentsByIdsAsync),
            opts => studentClient.GetStudentsByIdsAsync(req, opts).ResponseAsync,
            cancellationToken);

        return reply.Students.ToDictionary(s => s.Id, s => s.ToStudent());
    }
}

public sealed class EnrollmentsByStudentIdDataLoader(
    IBatchScheduler batchScheduler,
    DataLoaderOptions options,
    StudentGrpc.StudentGrpcClient studentClient,
    GrpcExecutor executor)
    : GroupedDataLoader<StudentEnrollmentFilterKey, Enrollment>(batchScheduler, options)
{
    protected override async Task<ILookup<StudentEnrollmentFilterKey, Enrollment>> LoadGroupedBatchAsync(
        IReadOnlyList<StudentEnrollmentFilterKey> keys,
        CancellationToken cancellationToken)
    {
        var pairs = new List<(StudentEnrollmentFilterKey Key, Enrollment Value)>();

        foreach (var filterGroup in keys.GroupBy(k => (k.Semester, k.CourseCode, k.Status)))
        {
            var req = new GetEnrollmentsByStudentIdsRequest
            {
                Semester = filterGroup.Key.Semester ?? string.Empty,
                CourseCode = filterGroup.Key.CourseCode ?? string.Empty,
                Status = filterGroup.Key.Status ?? string.Empty
            };
            req.StudentIds.AddRange(filterGroup.Select(k => k.StudentId).Distinct());

            var reply = await executor.ExecuteReadAsync(
                "StudentService",
                nameof(StudentGrpc.StudentGrpcClient.GetEnrollmentsByStudentIdsAsync),
                opts => studentClient.GetEnrollmentsByStudentIdsAsync(req, opts).ResponseAsync,
                cancellationToken);

            var keyLookup = filterGroup.ToDictionary(k => k.StudentId);
            foreach (var item in reply.Enrollments)
            {
                if (keyLookup.TryGetValue(item.StudentId, out var matchedKey))
                {
                    pairs.Add((matchedKey, item.ToEnrollment()));
                }
            }
        }

        return pairs.ToLookup(p => p.Key, p => p.Value);
    }
}

public sealed class EnrollmentsByCourseIdDataLoader(
    IBatchScheduler batchScheduler,
    DataLoaderOptions options,
    StudentGrpc.StudentGrpcClient studentClient,
    GrpcExecutor executor)
    : GroupedDataLoader<CourseEnrollmentFilterKey, Enrollment>(batchScheduler, options)
{
    protected override async Task<ILookup<CourseEnrollmentFilterKey, Enrollment>> LoadGroupedBatchAsync(
        IReadOnlyList<CourseEnrollmentFilterKey> keys,
        CancellationToken cancellationToken)
    {
        var pairs = new List<(CourseEnrollmentFilterKey Key, Enrollment Value)>();

        foreach (var filterGroup in keys.GroupBy(k => (k.Semester, k.Status)))
        {
            var req = new GetEnrollmentsByCourseIdsRequest
            {
                Semester = filterGroup.Key.Semester ?? string.Empty,
                Status = filterGroup.Key.Status ?? string.Empty
            };
            req.CourseIds.AddRange(filterGroup.Select(k => k.CourseId).Distinct());

            var reply = await executor.ExecuteReadAsync(
                "StudentService",
                nameof(StudentGrpc.StudentGrpcClient.GetEnrollmentsByCourseIdsAsync),
                opts => studentClient.GetEnrollmentsByCourseIdsAsync(req, opts).ResponseAsync,
                cancellationToken);

            var keyLookup = filterGroup.ToDictionary(k => k.CourseId);
            foreach (var item in reply.Enrollments)
            {
                if (keyLookup.TryGetValue(item.CourseId, out var matchedKey))
                {
                    pairs.Add((matchedKey, item.ToEnrollment()));
                }
            }
        }

        return pairs.ToLookup(p => p.Key, p => p.Value);
    }
}
