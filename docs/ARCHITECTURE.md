# Tài Liệu Kiến Trúc & Thiết Kế Hệ Thống (Đề tài 19)

Tài liệu này mô tả chi tiết kiến trúc phân tán, sơ đồ giao tiếp, hợp đồng dữ liệu và cơ chế chịu lỗi của hệ thống để tích hợp trực tiếp vào **Quyển báo cáo bài tập lớn**.

---

## 1. Sơ đồ kiến trúc phân tán (Container & Network)

![Kiến trúc tổng thể hệ thống StudyPortal GraphQL & gRPC](images/system-architecture.jpg)

```mermaid
flowchart LR
    Client["Web Client / GraphQL Client\n(Port 5000)"] -->|"HTTP POST /graphql\n(X-Correlation-Id)"| Gateway["GraphQlGateway\nASP.NET Core Minimal API + HotChocolate\n(Port 5080)"]
    Gateway -->|"gRPC HTTP/2 (Port 5001)\nx-correlation-id"| StudentSvc["StudentService\nASP.NET Core Minimal API + gRPC\n(gRPC: 5001, Health: 5101)"]
    Gateway -->|"gRPC HTTP/2 (Port 5002)\nx-correlation-id"| CourseSvc["CourseService\nASP.NET Core Minimal API + gRPC\n(gRPC: 5002, Health: 5102)"]
    StudentSvc -->|"EF Core / Npgsql"| StudentDB[("Student DB\nPostgreSQL 17")]
    CourseSvc -->|"EF Core / Npgsql"| CourseDB[("Course DB\nPostgreSQL 17")]
```

### Nguyên tắc tách biệt dữ liệu (Database-per-Service)
- **`StudentService`** sở hữu độc quyền `Student DB` (bảng `students` và `enrollments`). Mỗi bản ghi đăng ký chỉ lưu tham chiếu logic `course_id` và `course_code`, **không join trực tiếp** sang `Course DB`.
- **`CourseService`** sở hữu độc quyền `Course DB` (bảng `courses`).
- Mọi thao tác kết hợp thông tin sinh viên và thông tin học phần đều được thực hiện tại **`GraphQlGateway`** thông qua gRPC.

---

## 2. Luồng thực thi truy vấn lồng nhau & Tối ưu N+1 bằng DataLoader

```mermaid
sequenceDiagram
    autonumber
    participant C as WebClient / GraphQL Client
    participant G as GraphQlGateway (HotChocolate)
    participant S as StudentService (gRPC)
    participant K as CourseService (gRPC)

    C->>G: POST /graphql { students { studentCode fullName enrollments { semester course { title credits } } } }
    Note over G: CorrelationIdMiddleware gán X-Correlation-Id
    G->>S: gRPC GetStudents(fields: [id, studentCode, fullName])
    S-->>G: Danh sách 8 sinh viên (chỉ map trường được yêu cầu)
    G->>S: gRPC GetEnrollmentsByStudentIds([1..8]) (1 lần batch qua DataLoader)
    S-->>G: Danh sách enrollments của cả 8 sinh viên
    G->>K: gRPC GetCoursesByIds([1..8]) (1 lần batch qua CourseByIdDataLoader)
    K-->>G: Danh sách thông tin học phần
    G-->>C: JSON tổng hợp theo đúng cây field client yêu cầu
```

### Điểm nổi bật về GraphQL Field Selection & Batching
1. **Không gọi thừa service**: Nếu client chỉ truy vấn `students { studentCode fullName }` mà không yêu cầu `enrollments` hay `academicSummary`, `GraphQlGateway` chỉ gọi `StudentService.GetStudents` (kèm danh sách `fields` đã chọn) và **không phát sinh bất kỳ cuộc gọi gRPC nào tới `CourseService`**.
2. **Giải quyết bài toán N+1**: Thay vì lặp qua từng sinh viên hoặc từng lượt đăng ký để gọi `GetCourseById` nhiều lần, `CourseByIdDataLoader` và `EnrollmentsByStudentIdDataLoader` gom tất cả khóa trong cùng chu kỳ thực thi thành **một RPC batch duy nhất** (`GetCoursesByIds` / `GetEnrollmentsByStudentIds`).
3. **Field tổng hợp cũng được batch**: `Student.academicSummary` và `Course.enrollmentStats` dùng lại chính các DataLoader trên, nên `students { academicSummary { ... } }` với 8 sinh viên chỉ phát sinh 4 lời gọi gRPC (`GetStudents`, `GetStudentsByIds`, `GetEnrollmentsByStudentIds`, `GetCoursesByIds`) thay vì 25 lời gọi nếu tổng hợp riêng cho từng sinh viên.

---

## 3. Luồng Mutation liên service (`enrollStudent`)

```mermaid
sequenceDiagram
    autonumber
    participant C as Client
    participant G as GraphQlGateway
    participant K as CourseService
    participant S as StudentService

    C->>G: mutation enrollStudent(studentCode, courseCode, semester)
    G->>K: gRPC GetCourseByCode(courseCode)
    K-->>G: Course (id, isActive, maxCapacity)
    par Kiểm tra song song
        G->>S: gRPC GetStudentByCode(studentCode)
    and
        G->>S: gRPC GetEnrollmentsByCourseIds([course.id], semester)
    end
    Note over G: Kiểm tra course.isActive và occupiedCount < maxCapacity
    G->>S: gRPC CreateEnrollment(studentCode, courseId, courseCode, semester)
    S-->>G: Enrollment mới tạo
    G-->>C: EnrollStudentPayload (enrollment, student, course, message)
```

---

## 4. Bảng ánh xạ lỗi gRPC → GraphQL Error

| gRPC `StatusCode` | GraphQL `extensions.code` | Retry tự động (Read) | Ý nghĩa xử lý |
|---|---|---|---|
| `NotFound` | `RESOURCE_NOT_FOUND` | Không | Không tìm thấy sinh viên, học phần hoặc lượt đăng ký |
| `AlreadyExists` | `DUPLICATE_RESOURCE` | Không | Trùng mã SV/email, trùng mã học phần hoặc đăng ký trùng môn trong kỳ |
| `InvalidArgument` | `VALIDATION_ERROR` | Không | Tham số đầu vào hoặc điểm (ngoài `[0, 10]`) không hợp lệ |
| `FailedPrecondition` | `BUSINESS_RULE_VIOLATION` | Không | Vi phạm quy tắc nghiệp vụ (lớp đầy, môn ngưng mở, SV đang bảo lưu, chấm điểm môn đã hủy) |
| `Unavailable` | `DOWNSTREAM_UNAVAILABLE` | Có (tối đa 2 lần) | Service nội bộ tạm thời dừng hoặc mất kết nối |
| `DeadlineExceeded` | `DOWNSTREAM_TIMEOUT` | Có (tối đa 2 lần) | Quá thời hạn timeout gRPC (`GrpcClient:TimeoutSeconds`) |
| Khác | `DOWNSTREAM_ERROR` | Không | Lỗi bất thường khác từ service nội bộ |

Mọi lỗi đều đi qua `GrpcErrorFilter` (`IErrorFilter`) để ẩn chi tiết stack trace nội bộ và đính kèm `service`, `grpcStatus`, `retryable` và `correlationId` trong `extensions`.

---

## 5. Xử lý khi một thành phần tạm dừng hoạt động (Partial Degradation & Recovery)

- Các trường liên kết chéo service như `Enrollment.course`, `Enrollment.student`, `Student.enrollments`, `Course.enrollments` được thiết kế **nullable** trong schema GraphQL.
- Khi `CourseService` tạm dừng:
  - Các truy vấn chỉ dùng dữ liệu `StudentService` vẫn trả về thành công 100%.
  - Truy vấn lồng nhau sang `course` vẫn trả về **Partial Data** cho phần `Student` và `Enrollment`, chỉ field `course` nhận giá trị `null` kèm lỗi `DOWNSTREAM_UNAVAILABLE` ở mảng `errors`.
  - Endpoint `GET /health` của `GraphQlGateway` chuyển sang trạng thái `Degraded` (HTTP 200 kèm chi tiết từng downstream) để giám sát dễ dàng.
  - Khi `CourseService` khởi động lại, Gateway tự nối lại kênh gRPC trong khoảng 1 giây (`GrpcClient:MaxReconnectBackoffMs`; mặc định của gRPC là giãn dần tới 120 giây) và các request kế tiếp hoạt động bình thường.
