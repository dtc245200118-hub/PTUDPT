# StudyPortal — Hệ thống tra cứu dữ liệu học tập bằng GraphQL

| Thông tin | |
|---|---|
| **Sinh viên thực hiện** | Nguyễn Hồng Phúc |
| **Mã sinh viên** | DTC245200118 |
| **Lớp** | CNTT K23A |
| **Học phần** | Phát triển ứng dụng phân tán |
| **Đề tài** | Đề tài 19 — Hệ thống tra cứu dữ liệu học tập bằng GraphQL |
| **Tên dự án** | StudyPortal |
| **Công nghệ** | C# • .NET 10 • ASP.NET Core Minimal API • HotChocolate (GraphQL) • gRPC • EF Core • PostgreSQL 17 • Docker Compose |

StudyPortal là cổng tra cứu dữ liệu học tập. Client gửi truy vấn GraphQL tới một endpoint duy nhất (`POST /graphql`), tự chọn các field cần lấy và có thể lấy sinh viên cùng các học phần liên quan trong một truy vấn lồng nhau. GraphQL API không có database riêng: nó lấy dữ liệu từ hai service độc lập là **Student Service** và **Course Service** qua **gRPC**, mỗi service có database riêng.

## 1. Kiến trúc hệ thống

![Kiến trúc tổng thể hệ thống StudyPortal](docs/images/system-architecture.png)

*Hình 1. Kiến trúc tổng thể. Số 1–6 là thứ tự xử lý một truy vấn lồng nhau. Mọi kết nối đều đồng bộ (yêu cầu – phản hồi); hệ thống không dùng hàng đợi thông điệp.*

| Thành phần | Cổng | Vai trò |
|---|---|---|
| [WebClient](src/WebClient) | HTTP `5000` | Web App: phục vụ giao diện và chuyển tiếp `POST /api/graphql` tới GraphQL API |
| [GraphQlGateway](src/GraphQlGateway) | HTTP `5080` | GraphQL API: nhận `POST /graphql`, gọi hai service qua gRPC, ghép kết quả, ánh xạ lỗi. Không có database |
| [StudentService](src/StudentService) | gRPC `5001` | Quản lý sinh viên, đăng ký học phần và điểm. Contract: [student.proto](protos/student.proto) |
| [CourseService](src/CourseService) | gRPC `5002` | Quản lý danh mục học phần. Contract: [course.proto](protos/course.proto) |
| Student DB, Course DB | chỉ trong Docker network | PostgreSQL 17, mỗi service một database riêng: bảng `students`, `enrollments` (Student DB) và `courses` (Course DB) |

Hai service không gọi nhau và không đọc database của nhau. Bản ghi đăng ký trong Student DB chỉ lưu `CourseId` và `CourseCode`; việc ghép thông tin học phần vào kết quả do Gateway thực hiện.

Ví dụ, truy vấn `students { fullName enrollments { semester course { title } } }` với 8 sinh viên mẫu chỉ tốn **3 lời gọi gRPC**: `GetStudents` và `GetEnrollmentsByStudentIds` tới StudentService, `GetCoursesByIds` tới CourseService. DataLoader gom khóa của mọi sinh viên và mọi lượt đăng ký vào một lời gọi, thay vì gọi riêng cho từng cái. Sơ đồ tuần tự chi tiết nằm trong [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## 2. Chạy hệ thống

Yêu cầu: Docker Desktop, hoặc Docker Engine kèm Docker Compose v2.

```bash
git clone https://github.com/dtc245200118-hub/PTUTPT.git
cd PTUTPT
docker compose up --build -d
docker compose ps          # sẵn sàng khi cả 6 container ở trạng thái healthy
```

| Địa chỉ | Nội dung |
|---|---|
| <http://localhost:5000> | Web Portal (client của hệ thống) |
| <http://localhost:5080/graphql> | GraphQL endpoint (`POST`) và GraphQL IDE (mở bằng trình duyệt) |
| <http://localhost:5080/health> | Trạng thái của Gateway và hai service |

Lần chạy đầu, hai service tự tạo bảng và nạp dữ liệu mẫu: 8 sinh viên (`SV001`–`SV008`), 8 học phần và 24 lượt đăng ký thuộc ba học kỳ `2025-2026-1`, `2025-2026-2`, `2026-2027-1`.

Các lệnh vận hành thường dùng:

```bash
docker compose up -d       # chạy lại hệ thống đã build (không cần Internet)
docker compose logs -f graphql-gateway student-service course-service   # xem log, lần theo một request bằng CorrelationId
docker compose down        # dừng hệ thống, giữ dữ liệu
docker compose down -v     # dừng và xóa dữ liệu; lần `up -d` sau sẽ nạp lại dữ liệu mẫu
```

Cấu hình tách khỏi mã nguồn: địa chỉ service, chuỗi kết nối và tham số gRPC nằm trong `appsettings*.json`, được ghi đè bằng biến môi trường trong [docker-compose.yml](docker-compose.yml). Muốn đổi cổng hoặc tài khoản database, sao chép [.env.example](.env.example) thành `.env`, sửa giá trị rồi chạy `docker compose up -d`. Các container đặt `restart: unless-stopped` nên tự chạy lại khi Docker khởi động lại.

<details>
<summary><strong>Chạy trực tiếp không dùng Docker</strong></summary>

Cần .NET SDK build được `net10.0`. Ở môi trường `Development`, hai service dùng SQLite nên không cần cài PostgreSQL. Mở 4 terminal PowerShell tại thư mục gốc của repository, mỗi terminal chạy một lệnh:

```powershell
$env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/StudentService   # gRPC 5001
$env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/CourseService    # gRPC 5002
$env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/GraphQlGateway   # HTTP 5080
$env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/WebClient        # HTTP 5000
```

Với Bash, viết `ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/StudentService`, tương tự cho ba ứng dụng còn lại.

</details>

**Kiểm thử tự động:** `dotnet test StudyPortal.sln` chạy 16 ca trong [tests/StudyPortal.Tests](tests/StudyPortal.Tests): 9 ca đơn vị (quy đổi điểm, GPA, tín chỉ, thống kê sĩ số) và 7 ca đầu-cuối khởi chạy cả 4 ứng dụng thật với SQLite tạm rồi gọi qua HTTP, gồm cả kịch bản dừng rồi khởi động lại CourseService.

## 3. GraphQL API và truy vấn mẫu

Toàn bộ API nằm ở `POST /graphql`. Schema đầy đủ, xuất từ hệ thống đang chạy, nằm trong [docs/schema.graphql](docs/schema.graphql). Ba kiểu chính là `Student`, `Enrollment` (dữ liệu của StudentService) và `Course` (dữ liệu của CourseService); chúng lồng vào nhau qua `Student.enrollments`, `Enrollment.course`, `Course.enrollments`, `Enrollment.student`.

| Query | Tham số lọc | Dữ liệu lấy từ |
|---|---|---|
| `students` | `major`, `academicStatus`, `keyword` | StudentService |
| `student` | `studentCode` hoặc `id` | StudentService |
| `courses` | `semester`, `department`, `keyword`, `isActive` | CourseService |
| `course` | `courseCode` hoặc `id` | CourseService |
| `enrollments` | `studentCode`, `courseCode`, `semester`, `status` | StudentService |
| `studentAcademicSummary` | `studentCode`, `semester` | Cả hai service |
| `semesterOverview` | `semester` | Cả hai service |

**Mutation:** `enrollStudent` (đăng ký học phần: kiểm tra học phần ở CourseService rồi ghi ở StudentService), `updateEnrollmentGrade` (nhập điểm giữa kỳ, cuối kỳ; tự tính điểm tổng kết, điểm chữ và trạng thái), `updateEnrollmentStatus`, `createStudent`, `createCourse`, `updateCourseCapacity`.

Có thể thử ở tab **Playground** trên Web Portal, ở GraphQL IDE (<http://localhost:5080/graphql>), hoặc bằng dòng lệnh:

```bash
curl -X POST http://localhost:5080/graphql -H "Content-Type: application/json" \
  -d '{"query":"{ students { studentCode fullName } }"}'
```

**1. Tra cứu danh sách, chọn field và lọc**

```graphql
query {
  students(academicStatus: ACTIVE) { studentCode fullName }
  courses(semester: "2025-2026-2") { courseCode title credits }
}
```

Kết quả chỉ chứa đúng các field đã chọn; mỗi service nhận đúng một lời gọi gRPC.

**2. Một sinh viên cùng các học phần liên quan (truy vấn lồng nhau)**

```graphql
query {
  student(studentCode: "SV001") {
    fullName
    enrollments(semester: "2025-2026-1", status: COMPLETED) {
      totalScore
      letterGrade
      course { courseCode title credits }
    }
  }
}
```

`student` và `enrollments` đến từ StudentService, `course` đến từ CourseService. Chiều ngược lại cũng dùng được: `course { enrollments { student } }`.

**3. Tổng hợp dữ liệu từ cả hai service**

```graphql
query {
  studentAcademicSummary(studentCode: "SV001") {
    fullName registeredCredits earnedCredits gpaScale4 academicStanding
  }
  semesterOverview(semester: "2025-2026-2") {
    totalEnrollments averageScore passRatePercent
    courseBreakdowns { courseCode title maxCapacity remainingSeats }
  }
}
```

Điểm và trạng thái đăng ký lấy từ StudentService; số tín chỉ, tên học phần và sĩ số tối đa lấy từ CourseService. Gateway tính GPA theo trọng số tín chỉ và số chỗ còn lại của từng học phần.

**4. Mutation: đăng ký học phần**

```graphql
mutation {
  enrollStudent(input: { studentCode: "SV002", courseCode: "IT4210", semester: "2026-2027-1" }) {
    message
    enrollment { id courseCode semester status }
    course { title credits }
  }
}
```

Gửi lại mutation này lần thứ hai sẽ nhận lỗi `DUPLICATE_RESOURCE` (mục 4).

## 4. Xử lý lỗi và khả năng chịu lỗi

Gateway chuyển mã trạng thái gRPC của service nội bộ thành lỗi GraphQL có `extensions.code`:

| Trạng thái gRPC | `extensions.code` | Ví dụ |
|---|---|---|
| `NotFound` | `RESOURCE_NOT_FOUND` | `student(studentCode: "SV999")` |
| `AlreadyExists` | `DUPLICATE_RESOURCE` | Đăng ký lại học phần đã đăng ký trong cùng học kỳ |
| `InvalidArgument` | `VALIDATION_ERROR` | Nhập điểm ngoài khoảng 0–10 |
| `FailedPrecondition` | `BUSINESS_RULE_VIOLATION` | Lớp đã đủ sĩ số; sinh viên đang bảo lưu |
| `Unavailable` | `DOWNSTREAM_UNAVAILABLE` | Service nội bộ đang dừng |
| `DeadlineExceeded` | `DOWNSTREAM_TIMEOUT` | Service không trả lời trong thời gian chờ |
| Mã khác | `DOWNSTREAM_ERROR` | Lỗi không lường trước từ service |

Mỗi lỗi kèm `service`, `grpcStatus`, `retryable` và `correlationId` để tra log. Lời gọi đọc gặp `Unavailable` hoặc `DeadlineExceeded` được thử lại trước khi báo lỗi; lời gọi ghi không thử lại.

**Khi một service dừng** (`docker compose stop course-service`):

- `GET /health` của Gateway báo `Degraded`, Gateway vẫn phục vụ.
- Truy vấn chỉ cần StudentService, ví dụ `students { studentCode fullName }`, vẫn thành công.
- Truy vấn lồng nhau trả **dữ liệu từng phần**: phần của StudentService vẫn đủ, field `course` là `null`, và mảng `errors` có phần tử như sau (đã bỏ trường `locations`):

```json
{
  "message": "CourseService is temporarily unavailable. Partial data may be returned where supported.",
  "path": ["student", "enrollments", 0, "course"],
  "extensions": {
    "code": "DOWNSTREAM_UNAVAILABLE",
    "service": "CourseService",
    "grpcStatus": "Unavailable",
    "retryable": true,
    "correlationId": "down-1"
  }
}
```

Chạy lại bằng `docker compose start course-service`: Gateway tự nối lại trong khoảng 1 giây sau khi CourseService sẵn sàng, không cần khởi động lại container nào khác.

## 5. Đối chiếu yêu cầu đề tài

| # | Yêu cầu của đề 19 | Cách hệ thống đáp ứng | Mã nguồn |
|---|---|---|---|
| 1 | Tra cứu danh sách sinh viên và học phần | Query `students`, `courses` | [StudyQuery.cs](src/GraphQlGateway/GraphQL/Queries/StudyQuery.cs) |
| 2 | Một sinh viên cùng học phần liên quan bằng truy vấn lồng nhau | `student { enrollments { course } }` và chiều ngược `course { enrollments { student } }` | [DomainModels.cs](src/GraphQlGateway/GraphQL/Types/DomainModels.cs) |
| 3 | Client chọn field cần trả về | Kết quả chỉ chứa field có trong truy vấn. Với `students` và `courses`, Gateway còn gửi danh sách field đã chọn xuống service. Field lồng nhau không được chọn thì không phát sinh lời gọi gRPC | [FieldSelectionHelper.cs](src/GraphQlGateway/GraphQL/FieldSelectionHelper.cs) |
| 4 | Lọc theo học kỳ, học phần hoặc trạng thái | Tham số `semester`, `courseCode`, `status` trên `enrollments` (cả khi lồng trong `Student`, `Course`); `academicStatus` trên `students`; `semester`, `isActive` trên `courses` | [StudyQuery.cs](src/GraphQlGateway/GraphQL/Queries/StudyQuery.cs) |
| 5 | GraphQL API gọi hai service qua gRPC | Gateway là gRPC client của hai contract `student.proto` và `course.proto` | [protos/](protos/), [GrpcExecutor.cs](src/GraphQlGateway/Services/GrpcExecutor.cs) |
| 6 | Ít nhất một mutation cập nhật dữ liệu | 6 mutation (mục 3) | [StudyMutation.cs](src/GraphQlGateway/GraphQL/Mutations/StudyMutation.cs) |
| 7 | Ánh xạ lỗi service nội bộ thành lỗi GraphQL | Mỗi mã trạng thái gRPC thành một `extensions.code` (mục 4) | [GrpcExecutor.cs](src/GraphQlGateway/Services/GrpcExecutor.cs), [GrpcErrorFilter.cs](src/GraphQlGateway/GraphQL/Errors/GrpcErrorFilter.cs) |
| 8 | Ít nhất một truy vấn tổng hợp dữ liệu từ cả hai service | `studentAcademicSummary`, `semesterOverview` | [AcademicAggregatorService.cs](src/GraphQlGateway/Services/AcademicAggregatorService.cs) |

**API tối thiểu:** endpoint `POST /graphql`; schema có các type `Student`, `Course`, `Enrollment`, 7 query và 6 mutation; `StudentService` và `CourseService` là hai container riêng, mỗi service có database riêng và contract gRPC trong [protos/](protos/).

**Yêu cầu kỹ thuật chung của học phần:**

- **Công nghệ:** C#, .NET 10, ASP.NET Core Minimal API (cả 4 ứng dụng nhắm `net10.0`); client là Web App; PostgreSQL 17 khi chạy Docker, SQLite khi chạy trực tiếp và khi kiểm thử.
- **Docker:** mỗi ứng dụng .NET có Dockerfile riêng (`src/*/Dockerfile`); `docker-compose.yml` khởi chạy cả 6 container; các container gọi nhau bằng service name trên network `studyportal-net`, ví dụ `http://student-service:5001`.
- **Cấu hình** tách khỏi mã nguồn: `appsettings*.json` và biến môi trường (mục 2).
- **Logging:** mỗi request mang một `X-Correlation-Id`, được truyền qua gRPC và ghi trong log của Gateway và hai service.
- **Chịu lỗi:** trả dữ liệu từng phần khi một service dừng và tự nối lại khi service chạy lại (mục 4).
- **Mở rộng đã làm:** retry cho lời gọi đọc, Correlation ID, health check.
