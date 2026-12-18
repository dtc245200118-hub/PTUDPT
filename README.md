# Đề tài 19: Hệ Thống Tra Cứu Dữ Liệu Học Tập Bằng GraphQL Trên Kiến Trúc Nhiều Service

Hệ thống cổng tra cứu dữ liệu học tập sử dụng **GraphQL (HotChocolate)** làm lớp tổng hợp API (`POST /graphql`) giao tiếp với hai dịch vụ độc lập **Student Service** và **Course Service** thông qua **gRPC (HTTP/2)** trên nền tảng **.NET 10** và **ASP.NET Core Minimal API**.

---

## 1. Kiến trúc tổng thể

```
WebClient (Port 5000)
   │  HTTP POST /graphql (hoặc proxy /api/graphql)
   ▼
GraphQlGateway (Port 5080, ASP.NET Core Minimal API + HotChocolate)
   ├── gRPC (HTTP/2, Port 5001) ──▶ StudentService (gRPC + HTTP Health 5101) ──▶ Student DB (PostgreSQL / SQLite)
   └── gRPC (HTTP/2, Port 5002) ──▶ CourseService  (gRPC + HTTP Health 5102) ──▶ Course DB  (PostgreSQL / SQLite)
```

### Các thành phần trong hệ thống
- **`src/StudentService`**: Microservice quản lý `Students` và `Enrollments` (đăng ký học phần, điểm giữa kỳ, cuối kỳ, điểm tổng kết, GPA hệ 4, điểm chữ). Giao tiếp qua hợp đồng `protos/student.proto`.
- **`src/CourseService`**: Microservice quản lý danh mục `Courses` (mã học phần, tên, số tín chỉ, khoa/bộ môn, giảng viên, học kỳ mở lớp, sĩ số tối đa). Giao tiếp qua hợp đồng `protos/course.proto`.
- **`src/GraphQlGateway`**: Cổng GraphQL (`POST /graphql`) tổng hợp dữ liệu từ `StudentService` và `CourseService` qua gRPC:
  - Hỗ trợ **chọn chính xác các field cần lấy** (GraphQL field selection & truyền `fields` xuống gRPC `GetStudents`/`GetCourses`).
  - Hỗ trợ **truy vấn lồng nhau hai chiều** (`Student -> Enrollments -> Course` và `Course -> Enrollments -> Student`) bằng **DataLoader** (`BatchDataLoader` / `GroupedDataLoader`) tránh lỗi N+1 query qua gRPC.
  - Thực hiện **truy vấn tổng hợp liên service**: `studentAcademicSummary` và `semesterOverview`.
  - Hỗ trợ **Mutations** (`enrollStudent`, `updateEnrollmentGrade`, `updateEnrollmentStatus`, `createStudent`, `createCourse`, `updateCourseCapacity`).
  - **Ánh xạ lỗi gRPC sang lỗi GraphQL** (`RESOURCE_NOT_FOUND`, `DUPLICATE_RESOURCE`, `VALIDATION_ERROR`, `BUSINESS_RULE_VIOLATION`, `DOWNSTREAM_UNAVAILABLE`, `DOWNSTREAM_TIMEOUT`) kèm **Partial Data** khi một service tạm dừng.
  - **Correlation ID** (`X-Correlation-Id` HTTP header ↔ `x-correlation-id` gRPC metadata), **Structured Scope Logging**, **Retry ngắn cho tác vụ đọc** và **Health Checks** (`/health`).
- **`src/WebClient`**: Ứng dụng Web Portal (ASP.NET Core Minimal API + HTML/CSS/JS) giúp chọn field trực quan, xem truy vấn lồng nhau, chạy mutation và kiểm thử lỗi.
- **`src/StudyPortal.Shared`**: Hằng số `CorrelationConstants`, `ServerCorrelationInterceptor` và `GradeCalculator`.

---

## 2. Yêu cầu môi trường

### Cách 1: Chạy toàn bộ bằng Docker Compose (Khuyến nghị khi chấm bài / triển khai)
- Docker Desktop / Docker Engine + Docker Compose v2

### Cách 2: Chạy trực tiếp trên máy (Local Development)
- .NET SDK hỗ trợ `net10.0` (đã cài sẵn .NET 10 runtime)
- Không cần cài PostgreSQL riêng khi chạy ở môi trường `Development` vì đã cấu hình tự động dùng SQLite cục bộ (`local-db/*.db`).

---

## 3. Hướng dẫn cài đặt, build và khởi chạy

### A. Chạy toàn bộ hệ thống với Docker Compose (PostgreSQL độc lập cho mỗi service)

1. Tạo file `.env` từ mẫu (tùy chọn):
   ```bash
   cp .env.example .env
   ```
2. Build và khởi chạy toàn bộ 6 container (`student-db`, `course-db`, `student-service`, `course-service`, `graphql-gateway`, `web-client`):
   ```bash
   docker compose up --build -d
   ```
3. Kiểm tra trạng thái các container:
   ```bash
   docker compose ps
   ```
4. Truy cập các giao diện & endpoint:
   - **Web Client Portal**: `http://localhost:5000`
   - **GraphQL API & IDE (`POST /graphql`)**: `http://localhost:5080/graphql`
   - **Gateway Health Check**: `http://localhost:5080/health`

5. Dừng hệ thống:
   ```bash
   docker compose down
   ```

### B. Chạy trực tiếp từng service trên máy (Local Development)

Mở 4 terminal riêng biệt tại thư mục gốc của repository:

1. **Terminal 1 - Student Service** (gRPC `:5001`, HTTP health `:5101`):
   ```powershell
   dotnet run --project src/StudentService --launch-profile http
   ```
   Hoặc:
   ```powershell
   $env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/StudentService
   ```

2. **Terminal 2 - Course Service** (gRPC `:5002`, HTTP health `:5102`):
   ```powershell
   $env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/CourseService
   ```

3. **Terminal 3 - GraphQL Gateway** (HTTP `:5080`, endpoint `POST /graphql`):
   ```powershell
   $env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/GraphQlGateway
   ```

4. **Terminal 4 - Web Client** (HTTP `:5000`):
   ```powershell
   $env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/WebClient
   ```

---

## 4. Chạy bộ kiểm thử tự động (Unit + Integration End-to-End)

Bộ kiểm thử `tests/StudyPortal.Tests` khởi chạy cả 4 service thật (`StudentService`, `CourseService`, `GraphQlGateway`, `WebClient`), chạy truy vấn GraphQL qua HTTP `POST /graphql`, kiểm thử chọn trường, lồng nhau, tổng hợp 2 service, mutation, ánh xạ lỗi và kịch bản dừng `CourseService` rồi khởi động lại:

```bash
dotnet test StudyPortal.sln --verbosity normal
```

---

## 5. Các truy vấn & mutation GraphQL minh họa (dùng trên `POST /graphql`)

### 5.1. Chọn chính xác các trường cần lấy (Field Selection)
```graphql
query {
  students(academicStatus: ACTIVE) {
    studentCode
    fullName
  }
}
```

### 5.2. Truy vấn lồng nhau Student → Enrollments → Course (kèm bộ lọc)
```graphql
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

### 5.3. Lọc danh sách học phần theo học kỳ & truy vấn lồng nhau ngược về Student
```graphql
query {
  courses(semester: "2025-2026-2") {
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

### 5.4. Truy vấn tổng hợp dữ liệu từ cả hai service (`StudentService` + `CourseService`)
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

### 5.5. Mutation đăng ký học phần & cập nhật điểm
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

---

## 6. Minh họa xử lý lỗi & khả năng chịu lỗi (Fault Tolerance)

1. **Ánh xạ lỗi nghiệp vụ từ gRPC sang GraphQL**:
   - Truy vấn `student(studentCode: "SV999")` → `StudentService` trả gRPC `NotFound` → Gateway ánh xạ thành GraphQL error `RESOURCE_NOT_FOUND` kèm `service`, `grpcStatus`, `correlationId`.
   - Nhập điểm `12.5` → gRPC `InvalidArgument` → `VALIDATION_ERROR`.
   - Đăng ký trùng học phần đã học trong kỳ → gRPC `AlreadyExists` → `DUPLICATE_RESOURCE`.

2. **Thử nghiệm một service tạm dừng hoạt động (Docker Compose)**:
   ```bash
   docker compose stop course-service
   ```
   - Truy vấn `students { studentCode fullName }` vẫn hoạt động bình thường (`200 OK`, không lỗi).
   - Truy vấn lồng nhau `student(studentCode: "SV001") { fullName enrollments { semester course { title } } }` vẫn trả về **Partial Data** (`fullName` và `enrollments` từ `StudentService`), đồng thời `course` là `null` và mảng `errors` chứa lỗi `DOWNSTREAM_UNAVAILABLE` (`service: "CourseService"`).
   - Khi bật lại service:
     ```bash
     docker compose start course-service
     ```
     Hệ thống tự phục hồi ngay lập tức ở request tiếp theo.
