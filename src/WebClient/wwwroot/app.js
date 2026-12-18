const ENTITY_CONFIG = {
  students: {
    fields: [
      { key: "id", label: "id", defaultOn: false },
      { key: "studentCode", label: "studentCode", defaultOn: true },
      { key: "fullName", label: "fullName", defaultOn: true },
      { key: "email", label: "email", defaultOn: false },
      { key: "major", label: "major", defaultOn: true },
      { key: "cohortYear", label: "cohortYear", defaultOn: true },
      { key: "academicStatus", label: "academicStatus", defaultOn: true },
      {
        key: "enrollments { semester status course { courseCode title credits } }",
        label: "enrollments { ... course { ... } } (lồng nhau)",
        defaultOn: false
      }
    ],
    filters: [
      { name: "major", label: "Ngành học (major)", type: "text", placeholder: "VD: Kỹ thuật phần mềm" },
      {
        name: "academicStatus",
        label: "Trạng thái (academicStatus)",
        type: "select",
        options: ["", "ACTIVE", "ON_LEAVE", "GRADUATED"]
      },
      { name: "keyword", label: "Từ khóa (keyword)", type: "text", placeholder: "Tên, mã SV, email..." }
    ]
  },
  courses: {
    fields: [
      { key: "id", label: "id", defaultOn: false },
      { key: "courseCode", label: "courseCode", defaultOn: true },
      { key: "title", label: "title", defaultOn: true },
      { key: "credits", label: "credits", defaultOn: true },
      { key: "department", label: "department", defaultOn: true },
      { key: "instructor", label: "instructor", defaultOn: true },
      { key: "semesterOffered", label: "semesterOffered", defaultOn: true },
      { key: "maxCapacity", label: "maxCapacity", defaultOn: false },
      { key: "isActive", label: "isActive", defaultOn: false },
      {
        key: "enrollments { semester status student { studentCode fullName } }",
        label: "enrollments { ... student { ... } } (lồng nhau)",
        defaultOn: false
      }
    ],
    filters: [
      {
        name: "semester",
        label: "Học kỳ (semester)",
        type: "select",
        options: ["", "2025-2026-1", "2025-2026-2", "2026-2027-1"]
      },
      { name: "department", label: "Khoa / Bộ môn (department)", type: "text", placeholder: "VD: Công nghệ phần mềm" },
      { name: "keyword", label: "Từ khóa (keyword)", type: "text", placeholder: "Mã HP, tên học phần..." }
    ]
  },
  enrollments: {
    fields: [
      { key: "id", label: "id", defaultOn: true },
      { key: "courseCode", label: "courseCode", defaultOn: true },
      { key: "semester", label: "semester", defaultOn: true },
      { key: "status", label: "status", defaultOn: true },
      { key: "midtermScore", label: "midtermScore", defaultOn: true },
      { key: "finalScore", label: "finalScore", defaultOn: true },
      { key: "totalScore", label: "totalScore", defaultOn: true },
      { key: "letterGrade", label: "letterGrade", defaultOn: true },
      { key: "student { studentCode fullName major }", label: "student { ... } (StudentService)", defaultOn: true },
      { key: "course { title credits instructor }", label: "course { ... } (CourseService)", defaultOn: true }
    ],
    filters: [
      { name: "studentCode", label: "Mã SV (studentCode)", type: "text", placeholder: "VD: SV001" },
      { name: "courseCode", label: "Mã HP (courseCode)", type: "text", placeholder: "VD: IT4010" },
      {
        name: "semester",
        label: "Học kỳ (semester)",
        type: "select",
        options: ["", "2025-2026-1", "2025-2026-2", "2026-2027-1"]
      },
      {
        name: "status",
        label: "Trạng thái (status)",
        type: "select",
        options: ["", "ENROLLED", "COMPLETED", "DROPPED", "FAILED"]
      }
    ]
  }
};

let currentEntity = "students";
let filterValues = {};

function escapeHtml(str) {
  return String(str ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;");
}

async function executeGraphQL(query, variables = {}) {
  const correlationId = "web-" + Math.random().toString(16).slice(2, 10);
  const started = performance.now();

  const res = await fetch("/api/graphql", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      "X-Correlation-Id": correlationId
    },
    body: JSON.stringify({ query, variables })
  });

  const elapsedMs = Math.round(performance.now() - started);
  const returnedCorrId = res.headers.get("X-Correlation-Id") || correlationId;
  const payload = await res.json();
  return { payload, status: res.status, elapsedMs, correlationId: returnedCorrId };
}

async function refreshHealth() {
  const setPill = (id, label, state) => {
    const el = document.getElementById(id);
    el.textContent = label;
    el.className = "health-pill " + state;
  };

  try {
    const res = await fetch("/api/gateway-health");
    const data = await res.json();
    const gwStatus = data.status || "Unreachable";
    setPill("pill-gateway", `Gateway: ${gwStatus}`, gwStatus === "Healthy" ? "ok" : gwStatus === "Degraded" ? "degraded" : "down");

    const studentStatus = data.checks?.["student-service"]?.status || "Unknown";
    setPill("pill-student", `StudentService: ${studentStatus}`, studentStatus === "Healthy" ? "ok" : studentStatus === "Degraded" ? "degraded" : "down");

    const courseStatus = data.checks?.["course-service"]?.status || "Unknown";
    setPill("pill-course", `CourseService: ${courseStatus}`, courseStatus === "Healthy" ? "ok" : courseStatus === "Degraded" ? "degraded" : "down");
  } catch {
    setPill("pill-gateway", "Gateway: Unreachable", "down");
    setPill("pill-student", "StudentService: Unknown", "down");
    setPill("pill-course", "CourseService: Unknown", "down");
  }
}

function renderExplorerControls() {
  const cfg = ENTITY_CONFIG[currentEntity];
  const filtersBox = document.getElementById("explorer-filters");
  filtersBox.innerHTML = "";
  filterValues = {};

  for (const f of cfg.filters) {
    const label = document.createElement("label");
    label.textContent = f.label;
    let input;
    if (f.type === "select") {
      input = document.createElement("select");
      for (const opt of f.options) {
        const o = document.createElement("option");
        o.value = opt;
        o.textContent = opt || "-- Tất cả --";
        input.appendChild(o);
      }
    } else {
      input = document.createElement("input");
      input.type = "text";
      input.placeholder = f.placeholder || "";
    }
    input.addEventListener("input", () => {
      filterValues[f.name] = input.value.trim();
      updateExplorerQueryPreview();
    });
    label.appendChild(input);
    filtersBox.appendChild(label);
  }

  const fieldsBox = document.getElementById("explorer-fields");
  fieldsBox.innerHTML = "";
  for (const field of cfg.fields) {
    const label = document.createElement("label");
    label.className = "field-pill";
    const cb = document.createElement("input");
    cb.type = "checkbox";
    cb.checked = field.defaultOn;
    cb.dataset.fieldKey = field.key;
    cb.addEventListener("change", updateExplorerQueryPreview);
    label.appendChild(cb);
    label.appendChild(document.createTextNode(field.label));
    fieldsBox.appendChild(label);
  }

  updateExplorerQueryPreview();
}

function buildExplorerQuery() {
  const cfg = ENTITY_CONFIG[currentEntity];
  const checked = [...document.querySelectorAll("#explorer-fields input[type=checkbox]:checked")]
    .map(cb => cb.dataset.fieldKey);

  const selectedFields = checked.length > 0 ? checked : [cfg.fields[1].key];

  const args = [];
  for (const f of cfg.filters) {
    const val = filterValues[f.name];
    if (!val) continue;
    if (f.type === "select" && (f.name === "academicStatus" || f.name === "status")) {
      args.push(`${f.name}: ${val}`);
    } else {
      args.push(`${f.name}: ${JSON.stringify(val)}`);
    }
  }

  const argsPart = args.length > 0 ? `(${args.join(", ")})` : "";
  const indentedFields = selectedFields.map(f => `    ${f}`).join("\n");
  return `query ExplorerQuery {\n  ${currentEntity}${argsPart} {\n${indentedFields}\n  }\n}`;
}

function updateExplorerQueryPreview() {
  document.getElementById("explorer-query-preview").textContent = buildExplorerQuery();
}

function renderDynamicTable(container, rows, errors) {
  let html = "";
  if (errors && errors.length > 0) {
    html += `<div class="error-banner"><strong>GraphQL Errors (${errors.length}):</strong><br/>` +
      errors.map(e => `• [${escapeHtml(e.extensions?.code || "ERROR")}] ${escapeHtml(e.message)} (path: ${escapeHtml((e.path || []).join("."))})`).join("<br/>") +
      `</div>`;
  }

  if (!rows || rows.length === 0) {
    container.innerHTML = html + `<p class="meta-text">Không có bản ghi nào phù hợp.</p>`;
    return;
  }

  const cols = Object.keys(rows[0]);
  html += `<table><thead><tr>${cols.map(c => `<th>${escapeHtml(c)}</th>`).join("")}</tr></thead><tbody>`;
  for (const row of rows) {
    html += "<tr>";
    for (const col of cols) {
      const val = row[col];
      if (val === null || val === undefined) {
        html += `<td><span class="meta-text">null</span></td>`;
      } else if (typeof val === "object") {
        html += `<td><pre class="code-block">${escapeHtml(JSON.stringify(val, null, 1))}</pre></td>`;
      } else if (col === "status" || col === "academicStatus") {
        html += `<td><span class="badge ${escapeHtml(val)}">${escapeHtml(val)}</span></td>`;
      } else {
        html += `<td>${escapeHtml(val)}</td>`;
      }
    }
    html += "</tr>";
  }
  html += "</tbody></table>";
  container.innerHTML = html;
}

async function runExplorerQuery() {
  const query = buildExplorerQuery();
  const { payload, elapsedMs, correlationId } = await executeGraphQL(query);
  document.getElementById("explorer-meta").textContent = `${elapsedMs} ms • CorrelationId: ${correlationId}`;
  document.getElementById("explorer-json").textContent = JSON.stringify(payload, null, 2);

  const rows = payload.data?.[currentEntity] || [];
  document.getElementById("explorer-count").textContent = `${rows.length} bản ghi`;
  renderDynamicTable(document.getElementById("explorer-table"), rows, payload.errors);
}

// TAB 2: NESTED & AGGREGATION
async function runNestedStudent() {
  const studentCode = document.getElementById("nested-student-code").value.trim() || "SV001";
  const semester = document.getElementById("nested-semester").value || null;
  const status = document.getElementById("nested-status").value || null;

  const query = `query NestedStudentDetail($studentCode: String!, $semester: String, $status: EnrollmentStatus) {
  student(studentCode: $studentCode) {
    studentCode
    fullName
    email
    major
    cohortYear
    academicStatus
    enrollments(semester: $semester, status: $status) {
      id
      semester
      status
      midtermScore
      finalScore
      totalScore
      letterGrade
      course {
        courseCode
        title
        credits
        department
        instructor
      }
    }
  }
}`;

  const variables = { studentCode, semester, status };
  document.getElementById("nested-query-preview").textContent = query + "\n\n// Variables:\n" + JSON.stringify(variables, null, 2);

  const { payload } = await executeGraphQL(query, variables);
  document.getElementById("nested-json").textContent = JSON.stringify(payload, null, 2);

  const visual = document.getElementById("nested-visual-result");
  const s = payload.data?.student;
  if (!s) {
    renderDynamicTable(visual, [], payload.errors);
    return;
  }

  let html = "";
  if (payload.errors?.length) {
    html += `<div class="error-banner">${payload.errors.map(e => escapeHtml(e.message)).join("<br/>")}</div>`;
  }
  html += `<div class="card">
    <h3>${escapeHtml(s.studentCode)} — ${escapeHtml(s.fullName)}</h3>
    <p class="meta-text">Ngành: ${escapeHtml(s.major)} • Khóa ${escapeHtml(s.cohortYear)} • Email: ${escapeHtml(s.email)} • Trạng thái: <span class="badge ${escapeHtml(s.academicStatus)}">${escapeHtml(s.academicStatus)}</span></p>
    <div class="table-wrap"><table>
      <thead><tr><th>ID</th><th>Mã HP</th><th>Tên học phần (CourseService)</th><th>TC</th><th>Học kỳ</th><th>Trạng thái</th><th>GK</th><th>CK</th><th>Tổng</th><th>Điểm chữ</th></tr></thead>
      <tbody>
        ${(s.enrollments || []).map(e => `<tr>
          <td>#${e.id}</td>
          <td>${escapeHtml(e.course?.courseCode || "-")}</td>
          <td>${escapeHtml(e.course?.title || "Không tải được từ CourseService")}</td>
          <td>${escapeHtml(e.course?.credits ?? "-")}</td>
          <td>${escapeHtml(e.semester)}</td>
          <td><span class="badge ${escapeHtml(e.status)}">${escapeHtml(e.status)}</span></td>
          <td>${e.midtermScore ?? "-"}</td>
          <td>${e.finalScore ?? "-"}</td>
          <td>${e.totalScore ?? "-"}</td>
          <td>${escapeHtml(e.letterGrade || "-")}</td>
        </tr>`).join("")}
      </tbody>
    </table></div>
  </div>`;
  visual.innerHTML = html;
}

async function runSummary() {
  const studentCode = document.getElementById("nested-student-code").value.trim() || "SV001";
  const semester = document.getElementById("nested-semester").value || null;

  const query = `query AcademicSummary($studentCode: String!, $semester: String) {
  studentAcademicSummary(studentCode: $studentCode, semester: $semester) {
    studentCode
    fullName
    major
    semesterFilter
    totalCourses
    completedCourses
    enrolledCourses
    registeredCredits
    earnedCredits
    gpaScale4
    gpaScale10
    academicStanding
    courseDetails {
      enrollmentId
      courseCode
      courseTitle
      credits
      department
      semester
      status
      totalScore
      gradePoint
      letterGrade
    }
  }
}`;

  const variables = { studentCode, semester };
  document.getElementById("nested-query-preview").textContent = query + "\n\n// Variables:\n" + JSON.stringify(variables, null, 2);

  const { payload } = await executeGraphQL(query, variables);
  document.getElementById("nested-json").textContent = JSON.stringify(payload, null, 2);

  const visual = document.getElementById("nested-visual-result");
  const sum = payload.data?.studentAcademicSummary;
  if (!sum) {
    renderDynamicTable(visual, [], payload.errors);
    return;
  }

  visual.innerHTML = `<div class="card">
    <h3>Bảng điểm tổng hợp (StudentService + CourseService): ${escapeHtml(sum.studentCode)} — ${escapeHtml(sum.fullName)}</h3>
    <div class="summary-grid">
      <div class="kpi-box"><div class="kpi-label">GPA (Hệ 4.0)</div><div class="kpi-value">${sum.gpaScale4}</div></div>
      <div class="kpi-box"><div class="kpi-label">Điểm TB (Hệ 10)</div><div class="kpi-value">${sum.gpaScale10}</div></div>
      <div class="kpi-box"><div class="kpi-label">Xếp loại</div><div class="kpi-value" style="font-size:16px">${escapeHtml(sum.academicStanding)}</div></div>
      <div class="kpi-box"><div class="kpi-label">Tín chỉ đạt / ĐK</div><div class="kpi-value">${sum.earnedCredits} / ${sum.registeredCredits}</div></div>
      <div class="kpi-box"><div class="kpi-label">Môn hoàn thành / Tổng</div><div class="kpi-value">${sum.completedCourses} / ${sum.totalCourses}</div></div>
    </div>
    <div class="table-wrap"><table>
      <thead><tr><th>ID</th><th>Mã HP</th><th>Tên học phần</th><th>Khoa/BM</th><th>Tín chỉ</th><th>Học kỳ</th><th>Trạng thái</th><th>Điểm tổng</th><th>Hệ 4</th><th>Điểm chữ</th></tr></thead>
      <tbody>
        ${sum.courseDetails.map(d => `<tr>
          <td>#${d.enrollmentId}</td>
          <td>${escapeHtml(d.courseCode)}</td>
          <td>${escapeHtml(d.courseTitle)}</td>
          <td>${escapeHtml(d.department)}</td>
          <td>${d.credits}</td>
          <td>${escapeHtml(d.semester)}</td>
          <td><span class="badge ${escapeHtml(d.status)}">${escapeHtml(d.status)}</span></td>
          <td>${d.totalScore ?? "-"}</td>
          <td>${d.gradePoint ?? "-"}</td>
          <td>${escapeHtml(d.letterGrade || "-")}</td>
        </tr>`).join("")}
      </tbody>
    </table></div>
  </div>`;
}

async function runSemesterOverview() {
  const semester = document.getElementById("nested-semester").value || "2025-2026-2";
  const query = `query SemesterOverview($semester: String!) {
  semesterOverview(semester: $semester) {
    semester
    totalEnrollments
    distinctStudents
    distinctCourses
    averageScore
    passRatePercent
    courseBreakdowns {
      courseCode
      title
      credits
      maxCapacity
      enrolledCount
      completedCount
      droppedCount
      failedCount
      remainingSeats
      averageTotalScore
    }
  }
}`;

  const variables = { semester };
  document.getElementById("nested-query-preview").textContent = query + "\n\n// Variables:\n" + JSON.stringify(variables, null, 2);

  const { payload } = await executeGraphQL(query, variables);
  document.getElementById("nested-json").textContent = JSON.stringify(payload, null, 2);

  const visual = document.getElementById("nested-visual-result");
  const ov = payload.data?.semesterOverview;
  if (!ov) {
    renderDynamicTable(visual, [], payload.errors);
    return;
  }

  visual.innerHTML = `<div class="card">
    <h3>Tổng quan học kỳ ${escapeHtml(ov.semester)} (Tổng hợp 2 Services)</h3>
    <div class="summary-grid">
      <div class="kpi-box"><div class="kpi-label">Tổng lượt đăng ký</div><div class="kpi-value">${ov.totalEnrollments}</div></div>
      <div class="kpi-box"><div class="kpi-label">Số sinh viên</div><div class="kpi-value">${ov.distinctStudents}</div></div>
      <div class="kpi-box"><div class="kpi-label">Số học phần</div><div class="kpi-value">${ov.distinctCourses}</div></div>
      <div class="kpi-box"><div class="kpi-label">Điểm TB toàn kỳ</div><div class="kpi-value">${ov.averageScore ?? "-"}</div></div>
      <div class="kpi-box"><div class="kpi-label">Tỷ lệ đạt</div><div class="kpi-value">${ov.passRatePercent !== null ? ov.passRatePercent + "%" : "-"}</div></div>
    </div>
    <div class="table-wrap"><table>
      <thead><tr><th>Mã HP</th><th>Tên học phần</th><th>TC</th><th>Sĩ số max</th><th>Đang học</th><th>Hoàn thành</th><th>Hủy</th><th>Trượt</th><th>Chỗ trống</th><th>Điểm TB</th></tr></thead>
      <tbody>
        ${ov.courseBreakdowns.map(c => `<tr>
          <td>${escapeHtml(c.courseCode)}</td>
          <td>${escapeHtml(c.title)}</td>
          <td>${c.credits}</td>
          <td>${c.maxCapacity}</td>
          <td>${c.enrolledCount}</td>
          <td>${c.completedCount}</td>
          <td>${c.droppedCount}</td>
          <td>${c.failedCount}</td>
          <td>${c.remainingSeats}</td>
          <td>${c.averageTotalScore ?? "-"}</td>
        </tr>`).join("")}
      </tbody>
    </table></div>
  </div>`;
}

// TAB 3: MUTATIONS
async function runMutation(query, variables) {
  document.getElementById("mutation-query-preview").textContent = query + "\n\n// Variables:\n" + JSON.stringify(variables, null, 2);
  const { payload, elapsedMs, correlationId } = await executeGraphQL(query, variables);
  document.getElementById("mutation-meta").textContent = `${elapsedMs} ms • CorrelationId: ${correlationId}`;
  document.getElementById("mutation-json").textContent = JSON.stringify(payload, null, 2);
}

// TAB 4: PLAYGROUND
const PRESETS = {
  notFound: {
    query: `query TestNotFoundError {
  student(studentCode: "SV999") {
    studentCode
    fullName
  }
}`,
    vars: "{}"
  },
  validation: {
    query: `mutation TestValidationError {
  updateEnrollmentGrade(input: {
    enrollmentId: 1
    midtermScore: 12.5
    finalScore: 8.0
  }) {
    message
    enrollment {
      id
      totalScore
    }
  }
}`,
    vars: "{}"
  },
  partial: {
    query: `query TestPartialDegradation {
  students {
    studentCode
    fullName
    enrollments {
      semester
      status
      course {
        courseCode
        title
        credits
      }
    }
  }
}`,
    vars: "{}"
  },
  courseNested: {
    query: `query CourseWithEnrolledStudents {
  course(courseCode: "IT4010") {
    courseCode
    title
    credits
    instructor
    enrollments(semester: "2025-2026-2") {
      id
      status
      totalScore
      student {
        studentCode
        fullName
        major
      }
    }
  }
}`,
    vars: "{}"
  },
  aggregate: {
    query: `query CrossServiceAcademicSummary {
  studentAcademicSummary(studentCode: "SV001") {
    studentCode
    fullName
    major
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
}`,
    vars: "{}"
  }
};

async function runPlayground() {
  const query = document.getElementById("playground-query").value;
  let vars = {};
  try {
    vars = JSON.parse(document.getElementById("playground-vars").value || "{}");
  } catch (e) {
    document.getElementById("playground-json").textContent = "Variables JSON không hợp lệ: " + e.message;
    return;
  }

  const { payload, elapsedMs, correlationId } = await executeGraphQL(query, vars);
  document.getElementById("playground-meta").textContent = `${elapsedMs} ms • CorrelationId: ${correlationId}`;
  document.getElementById("playground-json").textContent = JSON.stringify(payload, null, 2);
}

// INIT EVENTS
document.querySelectorAll(".tab").forEach(btn => {
  btn.addEventListener("click", () => {
    document.querySelectorAll(".tab").forEach(b => b.classList.remove("active"));
    document.querySelectorAll(".tab-panel").forEach(p => p.classList.remove("active"));
    btn.classList.add("active");
    document.getElementById("tab-" + btn.dataset.tab).classList.add("active");
  });
});

document.querySelectorAll(".chip").forEach(chip => {
  chip.addEventListener("click", () => {
    document.querySelectorAll(".chip").forEach(c => c.classList.remove("active"));
    chip.classList.add("active");
    currentEntity = chip.dataset.entity;
    renderExplorerControls();
    runExplorerQuery();
  });
});

document.getElementById("btn-select-all-fields").addEventListener("click", () => {
  document.querySelectorAll("#explorer-fields input[type=checkbox]").forEach(cb => cb.checked = true);
  updateExplorerQueryPreview();
});

document.getElementById("btn-select-minimal-fields").addEventListener("click", () => {
  const cbs = [...document.querySelectorAll("#explorer-fields input[type=checkbox]")];
  cbs.forEach((cb, i) => cb.checked = i === 1 || i === 2);
  updateExplorerQueryPreview();
});

document.getElementById("btn-run-explorer").addEventListener("click", runExplorerQuery);
document.getElementById("btn-open-in-playground").addEventListener("click", () => {
  document.getElementById("playground-query").value = buildExplorerQuery();
  document.getElementById("playground-vars").value = "{}";
  document.querySelector('.tab[data-tab="playground"]').click();
  runPlayground();
});

document.getElementById("btn-refresh-health").addEventListener("click", refreshHealth);
document.getElementById("btn-run-nested-student").addEventListener("click", runNestedStudent);
document.getElementById("btn-run-summary").addEventListener("click", runSummary);
document.getElementById("btn-run-semester-overview").addEventListener("click", runSemesterOverview);

document.getElementById("form-enroll").addEventListener("submit", async (e) => {
  e.preventDefault();
  const fd = new FormData(e.target);
  await runMutation(`mutation EnrollStudent($input: EnrollStudentInput!) {
  enrollStudent(input: $input) {
    message
    enrollment { id courseCode semester status enrolledAt }
    student { studentCode fullName }
    course { courseCode title credits }
  }
}`, {
    input: {
      studentCode: fd.get("studentCode"),
      courseCode: fd.get("courseCode"),
      semester: fd.get("semester")
    }
  });
});

document.getElementById("form-grade").addEventListener("submit", async (e) => {
  e.preventDefault();
  const fd = new FormData(e.target);
  await runMutation(`mutation UpdateGrade($input: UpdateEnrollmentGradeInput!) {
  updateEnrollmentGrade(input: $input) {
    message
    enrollment { id courseCode semester status midtermScore finalScore totalScore gradePoint letterGrade }
  }
}`, {
    input: {
      enrollmentId: Number(fd.get("enrollmentId")),
      midtermScore: Number(fd.get("midtermScore")),
      finalScore: Number(fd.get("finalScore"))
    }
  });
});

document.getElementById("form-status").addEventListener("submit", async (e) => {
  e.preventDefault();
  const fd = new FormData(e.target);
  await runMutation(`mutation UpdateStatus($input: UpdateEnrollmentStatusInput!) {
  updateEnrollmentStatus(input: $input) {
    message
    enrollment { id courseCode semester status }
  }
}`, {
    input: {
      enrollmentId: Number(fd.get("enrollmentId")),
      status: fd.get("status").toUpperCase()
    }
  });
});

document.getElementById("form-create-student").addEventListener("submit", async (e) => {
  e.preventDefault();
  const fd = new FormData(e.target);
  await runMutation(`mutation CreateStudent($input: CreateStudentInput!) {
  createStudent(input: $input) {
    message
    student { id studentCode fullName email major cohortYear academicStatus }
  }
}`, {
    input: {
      studentCode: fd.get("studentCode"),
      fullName: fd.get("fullName"),
      email: fd.get("email"),
      major: fd.get("major"),
      cohortYear: Number(fd.get("cohortYear"))
    }
  });
});

document.querySelectorAll("[data-preset]").forEach(btn => {
  btn.addEventListener("click", () => {
    const p = PRESETS[btn.dataset.preset];
    document.getElementById("playground-query").value = p.query;
    document.getElementById("playground-vars").value = p.vars;
    runPlayground();
  });
});

document.getElementById("btn-run-playground").addEventListener("click", runPlayground);
document.getElementById("playground-query").addEventListener("keydown", (e) => {
  if ((e.ctrlKey || e.metaKey) && e.key === "Enter") {
    runPlayground();
  }
});

// Boot
renderExplorerControls();
document.getElementById("playground-query").value = PRESETS.aggregate.query;
refreshHealth();
runExplorerQuery();
