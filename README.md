# StudyPortal — Cổng Tra Cứu Dữ Liệu Học Tập Bằng GraphQL Trên Kiến Trúc Nhiều Service

| Thông tin | |
|---|---|
| **Sinh viên thực hiện** | Nguyễn Hồng Phúc |
| **Mã sinh viên** | DTC245200118 |
| **Lớp** | CNTT K23A |
| **Học phần** | Phát triển ứng dụng phân tán |
| **Đề tài** | Đề tài 19 — Hệ thống tra cứu dữ liệu học tập bằng GraphQL |
| **Tên dự án** | StudyPortal |
| **Repository** | <https://github.com/dtc245200118-hub/PTUTPT> |
| **Công nghệ** | .NET 10 • C# • ASP.NET Core Minimal API • HotChocolate GraphQL • gRPC (HTTP/2) • EF Core • PostgreSQL 17 / SQLite • Docker Compose |

Hệ thống cổng tra cứu dữ liệu học tập cho phép client truy vấn linh hoạt bằng **GraphQL (`POST /graphql`)**, lựa chọn chính xác từng trường dữ liệu cần lấy, thực hiện truy vấn lồng nhau nhiều cấp và tổng hợp kết quả từ hai microservice độc lập (**Student Service** và **Course Service**) qua giao thức **gRPC**.

---

## Mục lục

1. [Kiến trúc tổng thể](#1-kiến-trúc-tổng-thể)
2. [Đối chiếu yêu cầu đề tài](#2-đối-chiếu-yêu-cầu-đề-tài)
3. [Cơ chế kỹ thuật nổi bật](#3-cơ-chế-kỹ-thuật-nổi-bật)
4. [Cấu trúc mã nguồn](#4-cấu-trúc-mã-nguồn)
5. [Hướng dẫn cài đặt và khởi chạy](#5-hướng-dẫn-cài-đặt-và-khởi-chạy)
6. [Cấu hình môi trường](#6-cấu-hình-môi-trường)
7. [Chạy kiểm thử tự động](#7-chạy-kiểm-thử-tự-động)
8. [Mẫu truy vấn & Mutation GraphQL](#8-mẫu-truy-vấn--mutation-graphql)
9. [Kiểm thử chịu lỗi (Fault Tolerance)](#9-kiểm-thử-chịu-lỗi-fault-tolerance)
10. [Vận hành nhanh và xử lý sự cố](#10-vận-hành-nhanh-và-xử-lý-sự-cố)

---

## 1. Kiến trúc tổng thể

![Kiến trúc tổng thể hệ thống StudyPortal GraphQL & gRPC](docs/images/system-architecture.jpg)

> *Chi tiết luồng sequence diagram và thiết kế nội bộ được trình bày thêm tại [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).*

### Các service trong hệ thống (`docker-compose.yml`)

| Thành phần | Container | Giao thức & Cổng | Cơ sở dữ liệu | Vai trò chính |
|---|---|---|---|---|
| **WebClient** | `studyportal-web-client` | HTTP `:5000` | — | Giao diện Web Portal tương tác (chọn field, truy vấn lồng nhau, mutation, kiểm thử lỗi), proxy `/api/graphql` → Gateway |
| **GraphQlGateway** | `studyportal-graphql-gateway` | HTTP `:5080` (`POST /graphql`, `GET /health`) | — | API Gateway GraphQL (HotChocolate), gọi gRPC xuống 2 service, DataLoader batching, tổng hợp GPA/thống kê, ánh xạ lỗi |
| **StudentService** | `studyportal-student-service` | gRPC `:5001` (HTTP/2), HTTP `:5101` (`/health`) | `student-db` (PostgreSQL 17 / SQLite) | Quản lý sinh viên (`Students`) và đăng ký/điểm số (`Enrollments`) theo hợp đồng `protos/student.proto` |
| **CourseService** | `studyportal-course-service` | gRPC `:5002` (HTTP/2), HTTP `:5102` (`/health`) | `course-db` (PostgreSQL 17 / SQLite) | Quản lý danh mục học phần (`Courses`) theo hợp đồng `protos/course.proto` |

---

## 2. Đối chiếu yêu cầu đề tài

| Yêu cầu Đề tài 19 | Giải pháp triển khai trong hệ thống |
|---|---|
| 1. Tra cứu danh sách sinh viên và học phần | Query `students(...)`, `courses(...)`, `student(...)`, `course(...)`, `enrollments(...)` |
| 2. Truy vấn một sinh viên cùng học phần lồng nhau | `student(...) { enrollments { ... course { ... } } }` và chiều ngược `course(...) { enrollments { student { ... } } }` |
| 3. Client lựa chọn chính xác field cần trả về | HotChocolate selection + `FieldSelectionHelper` truyền danh sách `fields` xuống gRPC; bỏ qua gọi service nếu không chọn field lồng nhau |
| 4. Lọc theo học kỳ, học phần hoặc trạng thái | Tham số lọc `semester`, `courseCode`, `status` trên `enrollments`, `Student.enrollments`, `Course.enrollments`; lọc `major`, `academicStatus`, `department`, `keyword` |
| 5. GraphQL API gọi Student & Course Service qua gRPC | Kênh gRPC HTTP/2 qua `Grpc.AspNetCore` & `GrpcClientFactory` trên network `studyportal-net` |
| 6. Ít nhất một mutation cập nhật dữ liệu | 6 mutations: `enrollStudent` (liên service), `updateEnrollmentGrade`, `updateEnrollmentStatus`, `createStudent`, `createCourse`, `updateCourseCapacity` |
| 7. Xử lý lỗi service nội bộ & ánh xạ sang GraphQL | `GrpcExecutor` + `GrpcErrorFilter` ánh xạ `RpcException` thành lỗi GraphQL có cấu trúc kèm `correlationId` & hỗ trợ Partial Data |
| 8. Truy vấn tổng hợp dữ liệu từ cả hai service | `studentAcademicSummary` (tính GPA hệ 4/10, tín chỉ đạt từ điểm ở StudentService + tín chỉ ở CourseService) và `semesterOverview` |

---

## 3. Cơ chế kỹ thuật nổi bật

- **Phòng tránh N+1 Query qua gRPC**: Sử dụng 4 DataLoader (`CourseByIdDataLoader`, `StudentByIdDataLoader`, `EnrollmentsByStudentIdDataLoader`, `EnrollmentsByCourseIdDataLoader`) gom các khóa truy vấn trong cùng chu kỳ thực thi thành một lời gọi gRPC batch (`GetCoursesByIds`, `GetStudentsByIds`, `GetEnrollmentsByStudentIds`, `GetEnrollmentsByCourseIds`). Hai field tổng hợp `Student.academicSummary` và `Course.enrollmentStats` cũng đi qua các DataLoader này: `students { academicSummary { ... } }` với 8 sinh viên chỉ tốn 4 lời gọi gRPC thay vì 25.
- **Tối ưu gọi service theo Field Selection**: Khi client chỉ yêu cầu `students { studentCode fullName }`, `GraphQlGateway` chỉ gọi `StudentService.GetStudents` (với danh sách trường đã chọn) và **không phát sinh cuộc gọi gRPC nào tới `CourseService`**.
- **Truy vết phân tán (Correlation ID)**: `CorrelationIdMiddleware` tạo/nhận header `X-Correlation-Id`, gắn vào logging scope và truyền qua metadata `x-correlation-id` của gRPC sang `ServerCorrelationInterceptor` tại các service downstream.
- **Chịu lỗi & Phục hồi**: `GrpcExecutor` áp dụng timeout cấu hình (`GrpcClient:TimeoutSeconds`) và retry ngắn cho tác vụ đọc khi gặp lỗi tạm thời (`Unavailable`, `DeadlineExceeded`). Kênh gRPC được giới hạn thời gian chờ nối lại (`GrpcClient:MaxReconnectBackoffMs`, mặc định 1 giây thay cho mức tối đa 120 giây của gRPC) để Gateway nối lại nhanh sau khi service nội bộ chạy lại. Các trường liên kết chéo được khai báo nullable để giữ nguyên dữ liệu hợp lệ (**Partial Data**) khi một service dừng.

---

## 4. Cấu trúc mã nguồn

```text
├── docker-compose.yml              # Khởi chạy 6 container (2 DB + 2 gRPC service + Gateway + WebClient)
├── .env.example                    # Mẫu biến môi trường cho Docker Compose
├── StudyPortal.sln                 # Solution .NET 10
├── Directory.Build.props           # Cấu hình chung (net10.0, Nullable, ImplicitUsings)
├── protos/
│   ├── student.proto               # Hợp đồng gRPC của StudentService
│   └── course.proto                # Hợp đồng gRPC của CourseService
├── src/
│   ├── StudyPortal.Shared/         # CorrelationConstants, ServerCorrelationInterceptor, GradeCalculator
│   ├── StudentService/             # gRPC Service + EF Core (StudentDbContext, StudentDbSeeder) + Dockerfile
│   ├── CourseService/              # gRPC Service + EF Core (CourseDbContext, CourseDbSeeder) + Dockerfile
│   ├── GraphQlGateway/             # Minimal API + HotChocolate GraphQL + DataLoaders + ErrorFilter + Dockerfile
│   └── WebClient/                  # Minimal API + Web Portal UI (HTML/CSS/JS) + Dockerfile
├── tests/
│   └── StudyPortal.Tests/          # 9 Unit tests + 7 Integration tests khởi chạy đủ 4 service thật
└── docs/
    ├── ARCHITECTURE.md             # Tài liệu thiết kế chi tiết & sơ đồ Mermaid cho báo cáo
    └── images/
        └── system-architecture.jpg # Hình ảnh sơ đồ kiến trúc tổng thể
```

---

## 5. Hướng dẫn cài đặt và khởi chạy

### Cách 1: Chạy toàn bộ hệ thống bằng Docker Compose (Khuyến nghị)

**Yêu cầu:** Docker Desktop hoặc Docker Engine + Docker Compose v2.

1. Tạo file `.env` từ mẫu (tùy chọn nếu muốn đổi cổng hoặc mật khẩu DB):
   ```bash
   cp .env.example .env
   ```
2. Build image và khởi chạy toàn bộ 6 container:
   ```bash
   docker compose up --build -d
   ```
3. Kiểm tra trạng thái healthy của các service:
   ```bash
   docker compose ps
   ```
4. Truy cập các điểm vào:
   - **Web Client Portal**: `http://localhost:5000`
   - **GraphQL Endpoint & IDE (`POST /graphql`)**: `http://localhost:5080/graphql`
   - **Gateway Health Check**: `http://localhost:5080/health`
5. Dừng hệ thống:
   ```bash
   docker compose down
   ```
   *(Thêm `-v` nếu muốn xóa dữ liệu volume PostgreSQL để seed lại từ đầu.)*

---

### Cách 2: Chạy trực tiếp trên máy (Local Development, dùng SQLite tự động)

**Yêu cầu:** .NET SDK hỗ trợ `net10.0`. Ở môi trường `Development`, `StudentService` và `CourseService` tự động dùng SQLite (`local-db/*.db`) và seed sẵn **8 sinh viên**, **8 học phần**, **24 lượt đăng ký**, không cần cài PostgreSQL.

Mở **4 terminal** tại thư mục gốc repository và chạy lần lượt:

**PowerShell (Windows):**
```powershell
# Terminal 1 - Student Service (gRPC :5001, Health :5101)
$env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/StudentService

# Terminal 2 - Course Service (gRPC :5002, Health :5102)
$env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/CourseService

# Terminal 3 - GraphQL Gateway (HTTP :5080)
$env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/GraphQlGateway

# Terminal 4 - Web Client (HTTP :5000)
$env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/WebClient
```

**Bash (Linux / macOS):**
```bash
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/StudentService
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/CourseService
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/GraphQlGateway
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/WebClient
```

---

## 6. Cấu hình môi trường

Toàn bộ URL, cổng, chuỗi kết nối DB và tham số retry đều được tách khỏi mã nguồn thông qua `appsettings*.json` và biến môi trường:

| Biến môi trường | Giá trị mặc định (Docker) | Mô tả |
|---|---|---|
| `Database__Provider` | `PostgreSQL` (`Sqlite` ở Dev) | Chọn provider EF Core cho `StudentService` / `CourseService` |
| `ConnectionStrings__StudentDb` | `Host=student-db;Port=5432;...` | Chuỗi kết nối database của `StudentService` |
| `ConnectionStrings__CourseDb` | `Host=course-db;Port=5432;...` | Chuỗi kết nối database của `CourseService` |
| `Services__StudentGrpcUrl` | `http://student-service:5001` | Địa chỉ gRPC của `StudentService` cho `GraphQlGateway` |
| `Services__CourseGrpcUrl` | `http://course-service:5002` | Địa chỉ gRPC của `CourseService` cho `GraphQlGateway` |
| `Services__GraphQlGatewayUrl` | `http://graphql-gateway:5080` | Địa chỉ `GraphQlGateway` cho `WebClient` |
| `GrpcClient__TimeoutSeconds` | `4` | Timeout mỗi lời gọi gRPC từ Gateway |
| `GrpcClient__MaxRetries` | `2` | Số lần retry tối đa với lỗi tạm thời khi đọc dữ liệu |
| `GrpcClient__MaxReconnectBackoffMs` | `1000` | Thời gian chờ tối đa giữa các lần Gateway thử nối lại kênh gRPC tới service đang dừng |
| `GraphQL__EnableIntrospection` | `true` | Cho phép GraphQL IDE và công cụ client đọc schema; đặt `false` để khóa lại (HotChocolate mặc định tắt khi không ở `Development`) |

---

## 7. Chạy kiểm thử tự động

```bash
dotnet test StudyPortal.sln --verbosity normal
```

Bộ test trong `tests/StudyPortal.Tests` bao gồm:
- **9 Unit Tests**: kiểm tra quy đổi điểm (`GradeCalculator`) và logic tính GPA/tín chỉ/thống kê sĩ số (`AcademicAggregatorService`).
- **7 Integration Tests (End-to-End)**: tự động cấp phát cổng động, khởi chạy cả 4 binary (`StudentService`, `CourseService`, `GraphQlGateway`, `WebClient`), kiểm chứng chọn field, truy vấn lồng nhau 2 chiều, bộ lọc, tổng hợp liên service (kể cả field tổng hợp trên danh sách), mutations, ánh xạ lỗi gRPC, và dừng/khởi động lại `CourseService` để kiểm chứng cơ chế chịu lỗi.

---

## 8. Mẫu truy vấn & Mutation GraphQL

Gửi request tới `POST http://localhost:5080/graphql` (hoặc thử trực tiếp trên Web Portal tại `http://localhost:5000`).

<details>
<summary><strong>1. Chọn chính xác trường cần lấy (Field Selection)</strong></summary>

```graphql
query {
  students(academicStatus: ACTIVE) {
    studentCode
    fullName
  }
}
```

</details>

<details>
<summary><strong>2. Truy vấn lồng nhau 2 chiều kèm bộ lọc</strong></summary>

```graphql
# Chiều 1: Student -> Enrollments -> Course
query {
  student(studentCode: "SV001") {
    studentCode
    fullName
    major
    enrollments(semester: "2025-2026-1", status: COMPLETED) {
      semester
      status
      totalScore
      letterGrade
      course {
        courseCode
        title
        credits
        instructor
      }
    }
  }
}
```

```graphql
# Chiều 2: Course -> Enrollments -> Student
query {
  course(courseCode: "IT4010") {
    courseCode
    title
    credits
    enrollments(semester: "2025-2026-2") {
      status
      student {
        studentCode
        fullName
      }
    }
  }
}
```

</details>

<details>
<summary><strong>3. Truy vấn tổng hợp từ cả Student Service & Course Service</strong></summary>

```graphql
query {
  studentAcademicSummary(studentCode: "SV001") {
    studentCode
    fullName
    registeredCredits
    earnedCredits
    gpaScale4
    gpaScale10
    academicStanding
    courseDetails {
      courseCode
      courseTitle
      credits
      semester
      status
      totalScore
      letterGrade
    }
  }
}
```

```graphql
query {
  semesterOverview(semester: "2025-2026-2") {
    semester
    totalEnrollments
    distinctStudents
    distinctCourses
    averageScore
    passRatePercent
    courseBreakdowns {
      courseCode
      title
      maxCapacity
      remainingSeats
    }
  }
}
```

</details>

<details>
<summary><strong>4. Mutations (Đăng ký học phần & Cập nhật điểm)</strong></summary>

```graphql
mutation {
  enrollStudent(input: {
    studentCode: "SV002"
    courseCode: "IT4210"
    semester: "2026-2027-1"
  }) {
    message
    enrollment { id courseCode semester status }
    student { studentCode fullName }
    course { courseCode title credits }
  }
}
```

```graphql
mutation {
  updateEnrollmentGrade(input: {
    enrollmentId: 4
    midtermScore: 8.5
    finalScore: 9.0
  }) {
    message
    enrollment {
      id
      status
      totalScore
      gradePoint
      letterGrade
    }
  }
}
```

</details>

---

## 9. Kiểm thử chịu lỗi (Fault Tolerance)

### Bảng ánh xạ lỗi gRPC → GraphQL

| gRPC `StatusCode` | GraphQL `extensions.code` | Tình huống minh họa |
|---|---|---|
| `NotFound` | `RESOURCE_NOT_FOUND` | Truy vấn `student(studentCode: "SV999")` |
| `AlreadyExists` | `DUPLICATE_RESOURCE` | Đăng ký trùng môn học đã có trong kỳ |
| `InvalidArgument` | `VALIDATION_ERROR` | Nhập điểm nằm ngoài khoảng `[0, 10]` |
| `FailedPrecondition` | `BUSINESS_RULE_VIOLATION` | Lớp đã đủ sĩ số, môn ngừng mở hoặc SV bảo lưu |
| `Unavailable` | `DOWNSTREAM_UNAVAILABLE` | Service nội bộ tạm dừng hoạt động |
| `DeadlineExceeded` | `DOWNSTREAM_TIMEOUT` | Vượt quá thời gian chờ gRPC |

### Kịch bản thử nghiệm khi một service dừng

1. Dừng `CourseService`:
   ```bash
   docker compose stop course-service
   ```
2. Quan sát hoạt động hệ thống:
   - `GET http://localhost:5080/health` chuyển sang `"Degraded"` nhưng Gateway vẫn phục vụ bình thường.
   - Truy vấn `students { studentCode fullName }` vẫn thành công `100%` (không cần `CourseService`).
   - Truy vấn lồng nhau `student(studentCode: "SV001") { fullName enrollments { semester course { title } } }` trả về **Partial Data** (`student` và `enrollments` vẫn đầy đủ, chỉ `course` là `null`) kèm mảng `errors` có `code: "DOWNSTREAM_UNAVAILABLE"`, `service: "CourseService"`, `correlationId`.
3. Khởi động lại `CourseService`:
   ```bash
   docker compose start course-service
   ```
   Gateway tự nối lại trong khoảng 1 giây sau khi `CourseService` sẵn sàng (cấu hình bằng `GrpcClient__MaxReconnectBackoffMs`), không cần khởi động lại bất kỳ container nào khác.

---

## 10. Vận hành nhanh và xử lý sự cố

Dùng khi hệ thống đã được build một lần trên máy (ví dụ trước buổi trình bày). Image đã có sẵn nên các lệnh dưới đây không cần Internet.

| Việc cần làm | Lệnh / thao tác |
|---|---|
| Khởi động lại hệ thống đã build | `docker compose up -d` |
| Kiểm tra cả 6 container `healthy` | `docker compose ps` |
| Kiểm tra Gateway và hai service nội bộ | mở `http://localhost:5080/health`, kết quả mong đợi `"status":"Healthy"` |
| Đưa dữ liệu về trạng thái seed ban đầu | `docker compose down -v` rồi `docker compose up -d` |
| Theo dõi log của một request theo `CorrelationId` | `docker compose logs -f graphql-gateway student-service course-service` |
| Cổng `5000` hoặc `5080` đang bị chương trình khác dùng | đổi `WEB_CLIENT_PORT` / `GRAPHQL_GATEWAY_PORT` trong `.env` rồi `docker compose up -d` |

- **Tự chạy lại cùng Docker**: các container dùng `restart: unless-stopped`, nên khi Docker Desktop khởi động lại, cả 6 container tự bật và phục vụ được ngay mà không cần gõ lệnh (miễn là trước đó chưa `docker compose down`).
- **Không phụ thuộc thứ tự khởi động**: `StudentService` và `CourseService` tự thử lại kết nối database, Gateway tự nối lại gRPC. Khi cả 6 container bật cùng lúc, kể cả khi database lên sau các service 35 giây, hệ thống hoạt động đầy đủ chỉ vài giây sau khi database sẵn sàng.
- **Không cần mạng khi chạy**: Web Portal và GraphQL IDE không tải tài nguyên nào từ Internet.
