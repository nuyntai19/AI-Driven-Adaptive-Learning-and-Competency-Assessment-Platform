> Amendment KNOWLEDGE-GRADE-CLASS-SCOPE (22/10/2026), approved contract: [plan](docs/plans/KNOWLEDGE-GRADE-CLASS-SCOPE-FIX-PLAN-2026-10-22.md). Graph và node picker hỗ trợ gradeLevel/graphVersionId/curriculumId/classId/academicYear/history; server resolve lại phạm vi, trả resolvedScope/provenance và externalPrerequisites riêng. Giáo trình create/assign/update nhận graphVersionId; PATCH nhận nodeIds/classIds tùy chọn để đổi khối và sửa cấu trúc nguyên tử. GradeLevel bắt buộc khi create/update. CurriculumDto trả graphVersionId và applicationClasses theo quyền; list nhận classId/academicYear/history. Xung đột phạm vi trả HTTP 409 ACADEMIC_SCOPE_CONFLICT, ProblemDetails.scopeConflict {message,invalidNodeIds,invalidClassIds}. Thư viện trống không fallback toàn môn.

# EduTwin — API Contracts

> Activity filters update 2026-11-22: `GET /activity/filter-options` dùng cùng quyền `ActivityRead` và cùng truy vấn tenant/role/lớp/ownership như `/activity`. Trả `{ data: [{ source, action }], meta: { timestamp, traceId } }`, chỉ gồm các cặp nguồn/loại hoạt động đã tồn tại trong phạm vi tài khoản được xem, không chứa nội dung hoặc mã bản ghi. Danh sách độc lập trang và khoảng ngày đang lọc; giao diện lọc tiếp theo nguồn đã chọn, không liệt kê toàn bộ danh mục của các vai trò khác. Làm mới nhật ký tải lại cả các lựa chọn này; không thay đổi dữ liệu hoặc quyền xem lịch sử.

> Student QA fix 2026-10-20: `/activity` chấp nhận thêm source `Assessment` cho `AttemptSubmitted`, `AssignmentSubmitted`, `AIAnalysisCompleted`, lần lượt lấy thời gian thật từ Attempt.CreatedAt, Progress.CompletedAt và ReasoningAnalysis.CreatedAt. Student chỉ thấy dữ liệu của mình; teacher chỉ thấy bài thuộc lớp phụ trách; manager/platform không thấy source này. `TeacherReview` tiếp tục dành cho quyết định duyệt/điều chỉnh của giáo viên. Không trả đáp án, lập luận, feedback AI hoặc ảnh nháp trong nhật ký.

> Amendment PLATFORM-OPS-OBS-01 (11/10/2026), người dùng phê duyệt triển khai: [SPEC vận hành Admin](docs/plans/PLATFORM-OPERATIONS-IMPLEMENTATION-SPEC-2026-10-11.md). Cho phép ba API GET/root-only, ba quyền non-delegable, metadata ledger AI và snapshot/alert vận hành như SPEC. Stage I không còn deferred trong phạm vi này; Stage H vẫn deferred. Ledger là metadata vận hành, ngoại lệ được duyệt đối với cấm bảng log AI, không chứa nội dung học thuật. Không purge/AI retry/billing mutation và không commit/push. Trạng thái COMPLETED-v1 trong phạm vi SPEC; [báo cáo kiểm chứng](docs/verification/PLATFORM-OPERATIONS-REPORT-2026-10-11.md) ghi kết quả, rollout và các giới hạn chưa triển khai. Không coi roadmap observability rộng hơn hoặc tải 1.000 người đồng thời đã nghiệm thu.

> UX amendment 2026-10-11: ActivityDto thêm `targetLabel: string | null` từ tên đối tượng đã được scope, chỉ phục vụ hiển thị; không thay `sourceId/targetId`, filter, quyền hoặc link guard. Manager/Platform không được enrich từ assignment/attempt hoặc title sự kiện học thuật. Dọn box chuông là watermark center/user cục bộ trình duyệt, không API delete/hide mới, không schema mới.

> API notification lifecycle/ack/reply/filter amendment: [Completion SPEC](docs/plans/NOTIFICATIONS-COMPLETION-SPEC.md), 2026-10-10. Route cũ/ownership không đổi. Bổ sung được duyệt 2026-10-11: preview/send/reply/retract có thể trả 400 `NOTIFICATION_CONTENT_RESTRICTED` khi văn bản có dấu hiệu nhạy cảm; không trả văn bản khớp, không tự sửa nội dung. Bộ lọc heuristic và giới hạn theo kênh được khóa trong Completion SPEC.

> Amendment 2026-10-10: [NF-01 API](docs/plans/NOTIFICATIONS-NF01-SPEC.md) khóa inbox/summary/read snapshot; [NF-03a API](docs/plans/NOTIFICATIONS-NF03-SEND-SPEC.md) bổ sung compose-options/preview/send/own-sent và relay explicit đúng ma trận tác nhân. Chưa có thu hồi/đính chính/ack/reply hoặc sự kiện tự động NF-02.

> Phiên bản: 2.1-draft
> Trạng thái: COURSE REBASELINE — API v1 hiện hữu + target contract RBAC/Evidence chưa cutover
> Base URL: /api/v1
> Media type: application/json; charset=utf-8
> Chủ sở hữu: Backend + Frontend integration owners; thay đổi cần nhóm phê duyệt

## 1. Nguyên tắc contract

- API dùng REST-oriented contract, không trả EF Entity.
- Mọi ID được serialize thành JSON string, kể cả BIGINT, để tránh mất độ chính xác trong JavaScript.
- Client không gửi centerId. Tenant lấy từ JWT/ITenantContext.
- Timestamp dùng ISO 8601 UTC, ví dụ 2026-07-15T08:30:45.123456Z.
- Decimal được trả dưới dạng JSON number.
- Field không có giá trị dùng null; không thay null bằng chuỗi rỗng.
- Request unknown field phải bị từ chối tại contract nhạy cảm như AI output/override.
- API version chỉ thay khi có breaking change được phê duyệt.
- rowVersion được serialize thành string và bắt buộc khi update aggregate có concurrency.
- authorizationVersion trong JSON và auth_version claim cùng ánh xạ tới users.auth_version; API không có version authorization thứ hai.
- rowVersion và authorizationVersion có vai trò khác nhau: rowVersion chống lost update cho aggregate; authorizationVersion làm mất hiệu lực token/cache quyền cũ và không được dùng làm concurrency token từ client.

## 2. Authentication transport

- Access Token trả trong response body và gửi qua Authorization: Bearer {token}.
- Refresh Token chỉ gửi bằng cookie HttpOnly tên edutwin_refresh.
- Cookie Production-like: HttpOnly, SameSite=Lax, Secure=true.
- Local HTTP Development có thể Secure=false bằng configuration.
- Frontend không lưu Refresh Token trong localStorage/sessionStorage.
- Access Token chỉ giữ trong memory/Zustand; khi reload dùng refresh endpoint.
- Axios interceptor chỉ refresh một lần cho một chuỗi request 401.

## 3. Response envelope

### 3.1. Thành công — single resource

~~~json
{
  "data": {},
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

### 3.2. Thành công — collection

~~~json
{
  "data": [],
  "meta": {
    "page": 1,
    "pageSize": 20,
    "totalItems": 0,
    "totalPages": 0,
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

### 3.3. Lỗi — Problem Details

~~~json
{
  "type": "https://edutwin.local/problems/validation",
  "title": "Dữ liệu không hợp lệ",
  "status": 400,
  "detail": "Một hoặc nhiều trường không hợp lệ.",
  "instance": "/api/v1/questions",
  "traceId": "00-abcd-1234-01",
  "errorCode": "VALIDATION_FAILED",
  "errors": {
    "questionText": ["Nội dung câu hỏi là bắt buộc."]
  }
}
~~~

## 4. HTTP status chuẩn

| Status | Dùng khi |
|---:|---|
| 200 | Query/update thành công |
| 201 | Tạo resource thành công |
| 202 | Attempt + AI Job đã được nhận |
| 204 | Soft delete/logout/remove membership thành công |
| 400 | Validation hoặc request malformed |
| 401 | Chưa xác thực/token hết hạn |
| 403 | Đã xác thực nhưng thiếu permission hoặc resource scope |
| 404 | Không tồn tại hoặc resource thuộc tenant khác |
| 409 | Concurrency, duplicate, DAG cycle, invalid state transition |
| 422 | Request hợp lệ về cú pháp nhưng không thể xử lý nghiệp vụ |
| 500 | Lỗi server không dự kiến |
| 503 | Dependency tạm thời unavailable; không dùng cho AI fallback đã xử lý |

## 5. Error code chuẩn

| errorCode | HTTP | Ý nghĩa |
|---|---:|---|
| VALIDATION_FAILED | 400 | Field validation |
| AUTH_INVALID_CREDENTIALS | 401 | Sai Center/username/password |
| AUTH_TOKEN_EXPIRED | 401 | Access Token hết hạn |
| AUTH_REFRESH_INVALID | 401 | Refresh Token invalid/revoked |
| AUTH_USER_DISABLED | 403 | User/Center bị khóa |
| AUTH_PERMISSION_REQUIRED | 403 | Thiếu effective permission bắt buộc |
| AUTH_PRIVILEGE_ESCALATION | 403 | Cố cấp role/permission vượt quyền actor |
| ROLE_ACCOUNT_TYPE_MISMATCH | 400 | Role, permission hoặc user không tương thích account type |
| AUTHORIZATION_VERSION_STALE | 401 | Token được phát trước thay đổi authorization |
| FORBIDDEN_RESOURCE | 403 | Có permission chung nhưng không có resource scope/ownership |
| RESOURCE_NOT_FOUND | 404 | Không tồn tại hoặc cross-tenant |
| CONCURRENCY_CONFLICT | 409 | rowVersion cũ |
| DUPLICATE_RESOURCE | 409 | Vi phạm unique business key |
| DUPLICATE_SUBMISSION | 409 | clientSubmissionId trùng nhưng payload khác |
| DAG_CYCLE_DETECTED | 409 | Edge/hierarchy tạo cycle |
| INVALID_STATE_TRANSITION | 409 | Publish/close/process sai trạng thái |
| ASSIGNMENT_NOT_AVAILABLE | 422 | Student không phải target hoặc bài đã đóng |
| QUESTION_REASONING_REQUIRED | 422 | Thiếu reasoningText |
| AI_JOB_NOT_TERMINAL | 422 | Feedback chưa sẵn sàng |
| OVERRIDE_REPLAY_FAILED | 500 | Transaction replay rollback |
| LAST_TENANT_ADMIN | 409 | Thao tác làm Center không còn tenant administrator |
| ROLE_IN_USE | 409 | Không thể archive role còn assignment active |
| UPLOAD_TOKEN_ALREADY_USED | 409 | Token tải ảnh nháp đã được sử dụng bởi một bài nộp khác (race condition trên CSDL unique constraint ux_attempt_attachments_center_id_upload_nonce) |

## 6. Pagination/filter/sort

Query chung:

- page: mặc định 1.
- pageSize: mặc định 20, tối đa 100.
- search: tối đa 200 ký tự.
- sortBy: allow-list theo endpoint.
- sortDirection: asc hoặc desc.

Collection rỗng trả data: [], không trả 404.

## 7. Enum contract

| Enum | Giá trị |
|---|---|
| AccountType | Student, Teacher, CenterManager, PlatformAdmin |
| RoleName | Student, Teacher, CenterManager, PlatformAdmin |
| RoleStatus | Active, Archived |
| PermissionStatus | Active, Deprecated |
| EvidenceSourceType | AI, RuleFallback, TeacherOverride |
| EvidenceTrustLevel | Trusted, Reduced, ReviewOnly |
| EvidenceDecisionMode | AIWeighted, DeterministicOnly, HumanConfirmed |
| UserStatus | Active, Locked, Disabled |
| ClassStatus | Active, Archived |
| NodeType | Subject, Chapter, Topic, Skill, Concept |
| RelationType | PrerequisiteOf, RelatedTo, PartOf, CausesErrorIn |
| QuestionType | MultipleChoice, ShortAnswer, Essay |
| QuestionAnswerEvaluationMode | TextExact, NumericRational, Coordinate2D, Manual |
| QuestionStatus | Draft, Active, Archived |
| AssignmentStatus | Draft, Published, Closed, Archived |
| ProgressStatus | NotStarted, InProgress, Completed, Overdue |
| AttemptStatus | PendingAnalysis, Processing, Completed, NeedsTeacherReview, AnalysisFailed |
| AIJobStatus | Pending, Processing, Completed, FallbackCompleted, FailedTerminal |
| ErrorType | None, Knowledge, Skill, Reasoning, Behavior, Presentation, Unknown |
| RecommendationStatus | Active, Accepted, Dismissed, Superseded |
| LearningPathStrategy | LinearFallback, OpportunityGap |

# Authentication

## 8. POST /auth/login

Quyền: Anonymous.

Request:

~~~json
{
  "centerCode": "EDU-A",
  "username": "manager.a",
  "password": "development-password"
}
~~~

Response 200:

~~~json
{
  "data": {
    "accessToken": "jwt",
    "tokenType": "Bearer",
    "expiresInSeconds": 900,
    "user": {
      "userId": "4bd79f57-55bb-4f08-a69b-47ee532343f1",
      "centerId": "06182f25-c428-4865-833f-80f8ca297c11",
      "centerName": "EduTwin Center A",
      "username": "manager.a",
      "displayName": "Quản lý Trung tâm A",
      "accountType": "CenterManager",
      "role": "CenterManager",
      "roles": [
        {
          "roleId": "171bdf0d-bd77-4956-b575-449742199a2d",
          "roleCode": "TENANT_ADMIN",
          "roleName": "Quản trị trung tâm",
          "accountType": "CenterManager"
        }
      ],
      "permissions": [
        "authorization.roles.manage_permissions",
        "authorization.user_roles.assign",
        "organization.students.read"
      ],
      "authorizationVersion": 1
    }
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

Side effect: Set-Cookie edutwin_refresh.

Compatibility: field role được giữ tạm trong migration window và phản ánh accountType, không phải effective authorization. Frontend mới phải dùng permissions; field role sẽ bị xóa trong API major version sau khi cutover được phê duyệt.

## 9. POST /auth/refresh

Quyền: có refresh cookie hợp lệ.

Request body: không có.

Response 200: cùng data accessToken/user như login và rotate refresh cookie.

## 10. POST /auth/logout

Quyền: Authenticated hoặc refresh cookie hợp lệ.

Request body: không có.
Response: 204, revoke refresh token hiện tại và clear cookie.

## 11. GET /auth/me

Quyền: Authenticated.

Response 200 dùng object user như login, bổ sung:

~~~json
{
  "data": {
    "userId": "4bd79f57-55bb-4f08-a69b-47ee532343f1",
    "centerId": "06182f25-c428-4865-833f-80f8ca297c11",
    "centerName": "EduTwin Center A",
    "username": "manager.a",
    "displayName": "Quản lý Trung tâm A",
    "accountType": "CenterManager",
    "role": "CenterManager",
    "status": "Active",
    "roles": [
      {
        "roleId": "171bdf0d-bd77-4956-b575-449742199a2d",
        "roleCode": "TENANT_ADMIN",
        "roleName": "Quản trị trung tâm",
        "accountType": "CenterManager"
      }
    ],
    "permissions": [
      "authorization.roles.manage_permissions",
      "authorization.user_roles.assign",
      "organization.students.read"
    ],
    "authorizationVersion": 1
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

# Center và Organization

Center được provision bằng migration/seed/deployment có kiểm soát. Course MVP không định nghĩa POST/DELETE /centers hoặc endpoint quản lý Center khác; CenterManager chỉ đọc/cập nhật Center hiện hành theo permission sau cutover.

## 12. GET /centers/me

Quyền: CenterManager.

Response 200:

~~~json
{
  "data": {
    "centerId": "06182f25-c428-4865-833f-80f8ca297c11",
    "centerCode": "EDU-A",
    "centerName": "EduTwin Center A",
    "status": "Active",
    "timezone": "Asia/Bangkok",
    "rowVersion": "3"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

## 13. PATCH /centers/me

Quyền: CenterManager.

Request:

~~~json
{
  "centerName": "EduTwin Learning Center A",
  "timezone": "Asia/Bangkok",
  "rowVersion": "3"
}
~~~

Response 200: Center DTO với rowVersion mới.

## 14. GET /centers/me/dashboard

Quyền: CenterManager.

Query:

- subjectId: optional.
- riskThreshold: default 70.

Response 200:

~~~json
{
  "data": {
    "summary": {
      "teacherCount": 8,
      "studentCount": 120,
      "classCount": 10
    },
    "masteryBySubject": [
      {
        "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
        "subjectName": "Toán",
        "averageMastery": 61.25
      }
    ],
    "highRiskByClass": [
      {
        "classId": "de17cff8-a6ce-4e42-9781-a1dc07e2e625",
        "className": "Toán 12A",
        "highRiskStudentCount": 7,
        "totalStudentCount": 30
      }
    ],
    "classRanking": [
      {
        "rank": 1,
        "classId": "de17cff8-a6ce-4e42-9781-a1dc07e2e625",
        "className": "Toán 12A",
        "subjectName": "Toán",
        "averageMastery": 71.4,
        "assignmentCompletionRate": 86.7
      }
    ],
    "generatedAt": "2026-07-15T08:30:45.123456Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

# Teacher management

## 15. Teacher DTO

~~~json
{
  "teacherId": "2a584ad0-6ea5-4ff7-a3a9-9baf8cbc2036",
  "username": "teacher.math",
  "displayName": "Nguyễn Văn Giáo",
  "department": "Toán",
  "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
  "status": "Active",
  "classCount": 2,
  "rowVersion": "1"
}
~~~

## 16. POST /teachers

Quyền: CenterManager.

Request:

~~~json
{
  "username": "teacher.math",
  "temporaryPassword": "change-me-123",
  "displayName": "Nguyễn Văn Giáo",
  "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2"
}
~~~

Response 201: Teacher DTO.

Transaction: User + Teacher profile.

Tên đăng nhập, mật khẩu tạm thời (12–200 ký tự), họ tên và `subjectId` đều bắt buộc. Môn học phải đang hoạt động, chưa bị xóa và thuộc cùng trung tâm. `department` trong DTO được lấy từ tên môn học; trường văn bản cũ trong request chỉ còn để tương thích và không quyết định bộ môn. Thiếu hoặc sai môn trả 400 `VALIDATION_FAILED`.

## 17. GET /teachers

Quyền: CenterManager.
Query: page, pageSize, search, status, subjectId.
Response 200: collection Teacher DTO.

`subjectId` lọc theo liên kết môn học trước khi đếm và phân trang. Dùng `status=Active&subjectId={id}` cho danh sách giáo viên phụ trách lớp.

## 18. GET /teachers/{teacherId}

Quyền: CenterManager hoặc chính Teacher.
Response 200: Teacher DTO.

## 19. PATCH /teachers/{teacherId}

Quyền: CenterManager.

Request:

~~~json
{
  "displayName": "Nguyễn Văn Giáo",
  "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
  "status": "Active",
  "rowVersion": "1"
}
~~~

Response 200: Teacher DTO với rowVersion mới.

`subjectId` bắt buộc. Không được đổi bộ môn nếu còn lớp đang hoạt động thuộc môn khác; trả 422 `TEACHER_SUBJECT_CHANGE_BLOCKED` cùng lý do và hướng dẫn chuyển giao các lớp cho giáo viên phù hợp trước khi đổi môn. Lỗi này được phân biệt với dữ liệu nhập sai (400 `VALIDATION_FAILED`) và xung đột phiên bản (409 `CONCURRENCY_CONFLICT`). Có thể giữ môn đã ngừng hoạt động khi cập nhật thông tin khác. Hồ sơ cũ chưa xác định được môn trả `subjectId: null` và cần chọn bộ môn khi chỉnh sửa.

## 20. DELETE /teachers/{teacherId}

Quyền: CenterManager.
Response 204.
Rule: từ chối 409 nếu Teacher còn Class Active; không hard delete.

## 20.1. POST /teachers/{teacherId}/reset-password

Quyền: CenterManager (`organization.teachers.reset_password`).
Sensitive mutation: Có kiểm tra OCC, AuthVersion increment, revoke refresh tokens, không ghi mật khẩu vào log.

Request:
~~~json
{
  "newPassword": "NewTeacherPassword123!",
  "expectedUserRowVersion": "1",
  "reason": "Yêu cầu cấp lại mật khẩu từ quản lý trung tâm"
}
~~~

Response 200:
~~~json
{
  "data": {
    "targetUserId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "newRowVersion": "2"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-14T12:00:00.000000Z"
  }
}
~~~

Error codes:
- 400: VALIDATION_FAILED (mật khẩu ngoài khoảng 12–200 ký tự, thiếu expectedUserRowVersion hoặc reason ngoài khoảng 5–500 ký tự)
- 401: Chưa xác thực
- 403: AUTH_PERMISSION_REQUIRED (thiếu quyền `organization.teachers.reset_password`)
- 404: RESOURCE_NOT_FOUND (không tìm thấy teacher trong tenant hoặc sai account type)
- 409: CONCURRENCY_CONFLICT (sai expectedUserRowVersion)

# Student management và goal

## 21. Student DTO

~~~json
{
  "studentId": "baf68743-a272-4983-a9e2-41663734a7c2",
  "username": "student.001",
  "fullName": "Trần Minh An",
  "gradeLevel": 12,
  "status": "Active",
  "activeClassCount": 2,
  "rowVersion": "1"
}
~~~

## 22. POST /students

Quyền: Teacher hoặc CenterManager.

Request:

~~~json
{
  "username": "student.001",
  "temporaryPassword": "change-me-123",
  "fullName": "Trần Minh An",
  "gradeLevel": 12,
  "classIds": [
    "de17cff8-a6ce-4e42-9781-a1dc07e2e625"
  ]
}
~~~

Response 201: Student DTO.

Rule:

- Teacher chỉ được thêm Student vào Class mình sở hữu.
- Transaction tạo User + Student + memberships + Student Twin root.

## 23. GET /students

Quyền: Teacher hoặc CenterManager.

Query:

- classId optional.
- search, status, gradeLevel.
- page, pageSize.

Teacher chỉ nhận Student thuộc Class mình quản lý.

## 24. GET /students/{studentId}

Quyền: CenterManager, Teacher có ownership hoặc chính Student.
Response 200: Student DTO + classes + subject goals.

## 25. PATCH /students/{studentId}

Quyền: CenterManager hoặc Teacher có ownership.

Request:

~~~json
{
  "fullName": "Trần Minh An",
  "gradeLevel": 12,
  "status": "Active",
  "rowVersion": "1"
}
~~~

Response 200: Student DTO.

## 25.1. DELETE /students/{studentId}

Quyền: CenterManager (`organization.students.delete`).
Hành vi: Soft-delete học sinh và tài khoản người dùng, chuyển các lớp đang tham gia sang trạng thái Removed, tăng auth_version, thu hồi toàn bộ refresh tokens. Bảo tồn 100% dữ liệu lịch sử bài làm, điểm số, Digital Twin, chỉ định bài tập. Cấm tuyệt đối Hard-Delete.

Response 204 No Content.

Error codes:
- 401: Chưa xác thực
- 403: AUTH_PERMISSION_REQUIRED (thiếu quyền `organization.students.delete`)
- 404: RESOURCE_NOT_FOUND (không tìm thấy student trong tenant hoặc sai account type)

## 25.2. POST /students/{studentId}/reset-password

Quyền: CenterManager (`organization.students.reset_password`).
Sensitive mutation: Có kiểm tra OCC, AuthVersion increment, revoke refresh tokens, không ghi mật khẩu vào log.

Request:
~~~json
{
  "newPassword": "NewStudentPassword123!",
  "expectedUserRowVersion": "1",
  "reason": "Học sinh yêu cầu cấp lại mật khẩu"
}
~~~

Response 200:
~~~json
{
  "data": {
    "targetUserId": "baf68743-a272-4983-a9e2-41663734a7c2",
    "newRowVersion": "2"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-14T12:00:00.000000Z"
  }
}
~~~

Error codes:
- 400: VALIDATION_FAILED (mật khẩu ngoài khoảng 12–200 ký tự, thiếu expectedUserRowVersion hoặc reason ngoài khoảng 5–500 ký tự)
- 401: Chưa xác thực
- 403: AUTH_PERMISSION_REQUIRED (thiếu quyền `organization.students.reset_password`)
- 404: RESOURCE_NOT_FOUND (không tìm thấy student trong tenant hoặc sai account type)
- 409: CONCURRENCY_CONFLICT (sai expectedUserRowVersion)

## 26. PUT /students/{studentId}/goals/{subjectId}

Quyền: chính Student, Teacher có ownership hoặc CenterManager.

Request:

~~~json
{
  "targetScore": 8.5,
  "remainingDays": 120,
  "rowVersion": null
}
~~~

rowVersion null khi tạo mới, bắt buộc khi update.

Response 200:

~~~json
{
  "data": {
    "goalId": "1001",
    "studentId": "baf68743-a272-4983-a9e2-41663734a7c2",
    "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
    "targetScore": 8.5,
    "remainingDays": 120,
    "currentPredictedScore": 0,
    "riskScore": 68,
    "rowVersion": "1"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

## 27. GET /students/{studentId}/goals

Quyền: chính Student, Teacher có ownership hoặc CenterManager.
Response 200: collection Goal DTO.

# Classes

## 28. Class DTO

~~~json
{
  "classId": "de17cff8-a6ce-4e42-9781-a1dc07e2e625",
  "className": "Toán 12A",
  "academicYear": "2026-2027",
  "gradeLevel": 12,
  "subject": {
    "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
    "subjectName": "Toán"
  },
  "teacher": {
    "teacherId": "2a584ad0-6ea5-4ff7-a3a9-9baf8cbc2036",
    "displayName": "Nguyễn Văn Giáo"
  },
  "studentCount": 30,
  "status": "Active",
  "rowVersion": "1"
}
~~~

## 29. POST /classes

Quyền: CenterManager (`organization.classes.manage`).

Request:

~~~json
{
  "className": "Toán 12A",
  "academicYear": "2026-2027",
  "gradeLevel": 12,
  "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
  "teacherId": "2a584ad0-6ea5-4ff7-a3a9-9baf8cbc2036"
}
~~~

Response 201: Class DTO.

Giáo viên phải đang hoạt động và có `subjectId` trùng môn học của lớp; môn học phải đang hoạt động và cùng trung tâm. Tạo lớp hoặc đổi giáo viên sang người dạy môn khác trả 400 `VALIDATION_FAILED`.

## 30. GET /classes

Quyền: Teacher hoặc CenterManager.

Query: teacherId optional cho CenterManager, subjectId, gradeLevel, status, page, pageSize.
Teacher chỉ nhận Class của mình.

## 31. GET /classes/{classId}

Quyền: Teacher owner hoặc CenterManager.
Response 200: Class DTO.

## 32. PATCH /classes/{classId}

Quyền: CenterManager (`organization.classes.manage`).

Request:

~~~json
{
  "className": "Toán 12A nâng cao",
  "teacherId": "2a584ad0-6ea5-4ff7-a3a9-9baf8cbc2036",
  "gradeLevel": 12,
  "status": "Active",
  "rowVersion": "1"
}
~~~

Response 200: Class DTO.

Subject không đổi sau khi Class đã có Assignment.

## 33. POST /classes/{classId}/students

Quyền: Teacher owner hoặc CenterManager.

Request:

~~~json
{
  "studentIds": [
    "baf68743-a272-4983-a9e2-41663734a7c2"
  ]
}
~~~

Response 200:

~~~json
{
  "data": {
    "classId": "de17cff8-a6ce-4e42-9781-a1dc07e2e625",
    "addedCount": 1,
    "alreadyMemberCount": 0
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

## 34. DELETE /classes/{classId}/students/{studentId}

Quyền: Teacher owner hoặc CenterManager.
Response 204.
Rule: đổi membership sang Removed; không xóa Assignment Target lịch sử.

## 35. GET /classes/{classId}/students

Quyền: Teacher owner hoặc CenterManager.
Query: status, search, page, pageSize.
Response 200: collection Student DTO.

## 35.1. GET /classes/{classId}/candidate-students

Quyền: Bắt buộc đồng thời cả 2 effective permissions:
- `organization.classes.manage_members`
- `organization.students.read`

Mục đích: Cung cấp danh sách học sinh đủ điều kiện để thêm vào lớp học phục vụ giao diện quản lý thành viên.

Query parameters:
- `page`: integer, mặc định 1, tối thiểu 1.
- `pageSize`: integer, mặc định 20, tối thiểu 1, tối đa 100.
- `search`: string tùy chọn, tối đa 200 ký tự (tìm kiếm theo `Username` hoặc `FullName`).

Quy tắc nghiệp vụ và ràng buộc bất biến:
1. **Tenant Isolation**: Chỉ trả học sinh thuộc cùng `CenterId` của caller; không bao giờ trả dữ liệu cross-tenant.
2. **Active-only**: Chỉ trả các tài khoản học sinh đang ở trạng thái `Active` (`User.Status == Active`). Các tài khoản `Locked`, `Disabled` hoặc bị xóa (`IsDeleted == true`) không đủ điều kiện làm ứng viên và bị loại bỏ hoàn toàn khỏi kết quả.
3. **Class Membership Exclusion**: Tự động loại trừ tất cả học sinh đang có quan hệ thành viên hoạt động (`ClassStudent.Status == Active`) trong lớp `classId`. Học sinh từng bị xóa khỏi lớp (`Status == Removed`) hoặc chưa từng tham gia lớp đều là ứng viên hợp lệ.
4. **Ownership Guard**: Kiểm tra quyền sở hữu lớp (`IClassOwnershipGuard`). Teacher chỉ có thể truy vấn ứng viên cho lớp mà mình phụ trách (`TeacherId == callerUserId`). CenterManager có thể truy vấn mọi lớp trong trung tâm.
5. **Deterministic Ordering**: Sắp xếp mặc định theo `FullName` tăng dần, sau đó theo `StudentId`.

Responses:
- `200 OK`: Trả về collection `StudentListResponse` gồm `data` (danh sách `StudentDto`) và `meta` (`PagedMetaDto` với `page`, `pageSize`, `totalItems`, `totalPages`, `traceId`, `timestamp`).
- `400 Bad Request`: Khi `page < 1`, `pageSize < 1`, `pageSize > 100`, hoặc `search > 200 ký tự`. ErrorCode: `VALIDATION_FAILED`.
- `403 Forbidden`: Khi actor thiếu quyền `organization.classes.manage_members` hoặc `organization.students.read`, hoặc Teacher không phải chủ nhiệm lớp. ErrorCode: `AUTH_PERMISSION_REQUIRED` hoặc `FORBIDDEN_RESOURCE`.
- `404 Not Found`: Khi `classId` rỗng (`Guid.Empty`), không tồn tại hoặc thuộc trung tâm khác (cross-tenant fail-closed). ErrorCode: `RESOURCE_NOT_FOUND`.

## 35.2. DELETE /classes/{classId}

Quyền: CenterManager (Bắt buộc permission `organization.classes.delete`). Kiểm tra fail-closed tại backend.

Mục đích: Xóa lớp học tạo nhầm khi chưa có bất kỳ lịch sử học tập hay liên kết dữ liệu nào.

Quy tắc nghiệp vụ và ràng buộc:
1. **Điều kiện xóa sạch**: Chỉ cho phép xóa khi lớp:
   - Chưa từng có thành viên (không có bản ghi `class_students` nào, kể cả trạng thái `Removed`).
   - Chưa từng có bài tập nào (`assignments` count == 0).
   - Chưa từng được gán giáo trình nào (`curriculum_classes` count == 0).
2. **Hướng dẫn Lưu trữ khi có lịch sử**: Nếu lớp đã có thành viên (Active hoặc Removed), bài tập hoặc giáo trình, API từ chối với HTTP 409 `INVALID_STATE_TRANSITION`, kèm thông báo hướng dẫn người dùng chuyển lớp sang trạng thái Lưu trữ (Archived) thay vì xóa.
3. **Soft-delete & Khắc phục Unique Index Conflict**:
   - Lớp được đánh dấu xóa mềm: `is_deleted = 1`, `deleted_at = UtcNow`, `deleted_by = actorUserId`.
   - Để tránh xung đột với unique index `(center_id, class_name, academic_year)` khi tạo lại lớp cùng tên trong cùng năm học, `class_name` được đổi tên hậu tố `#del#{class_id:N}` trước khi lưu.
4. **Audit Log**: Thao tác xóa ghi nhận vào `authorization_audit_logs` với `ActionType = "ClassDeleted"`, snapshot dữ liệu trước và sau xóa.
5. **Chống Race Condition Concurrency**: Khi thêm học sinh vào lớp (`POST /classes/{classId}/students`), hệ thống chạm vào `existingClass.UpdatedAt` và `UpdatedBy` để kích hoạt OCC RowVersion, bảo đảm không xảy ra tranh chấp thêm học sinh đồng thời với thao tác xóa lớp.

Query parameters (tùy chọn):
- `expectedRowVersion`: bigint unsigned (kiểm tra OCC nếu client cung cấp).

Responses:
- `204 No Content`: Xóa mềm lớp thành công.
- `401 Unauthorized`: Chưa xác thực.
- `403 Forbidden`: Thiếu quyền `organization.classes.delete` hoặc không phải CenterManager (`AUTH_PERMISSION_REQUIRED` hoặc `FORBIDDEN_RESOURCE`).
- `404 Not Found`: Lớp không tồn tại, đã bị xóa hoặc thuộc center khác (`RESOURCE_NOT_FOUND`).
- `409 Conflict`: Lớp đã có dữ liệu lịch sử (`INVALID_STATE_TRANSITION`) hoặc xung đột phiên bản OCC (`CONCURRENCY_CONFLICT`).

# Subjects và Knowledge Graph

## 36. Subject DTO

~~~json
{
  "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
  "subjectCode": "MATH",
  "subjectName": "Toán",
  "description": "Môn Toán THPT",
  "isActive": true,
  "rowVersion": "1"
}
~~~

## 37. Subject endpoints

`GET /subjects` và `GET /subjects/{subjectId}` trả thêm `activeClassCount` cho CenterManager. Số này đếm lớp cùng trung tâm/môn có `Status=Active`, chưa bị xóa, kể cả lớp chưa có học sinh. Trường này được bỏ qua trong DTO của Teacher/Student.

`PATCH /subjects/{subjectId}` chỉ cho chuyển `isActive` từ `true` sang `false` khi `activeClassCount=0`. Nếu còn lớp hoạt động, trả HTTP 409 `INVALID_STATE_TRANSITION`, `detail` nêu tên môn/số lớp và extension `activeClassCount`; toàn bộ cập nhật bị từ chối. Lớp đã lưu trữ không chặn; bật lại môn và sửa thông tin khi giữ trạng thái hoạt động vẫn được phép. Tạo/mở lại lớp phối hợp bằng `subjects.row_version` trong cùng transaction; xung đột trả 409 `CONCURRENCY_CONFLICT`. Mở lại lớp thuộc môn ngừng hoạt động trả 409 `INVALID_STATE_TRANSITION`.

Trong chế độ lịch sử, danh sách chọn môn của học sinh lấy catalogue không lọc `isActive`, sau đó giới hạn theo các lớp lịch sử của chính học sinh. Chế độ đang học tiếp tục dùng `isActive=true`. Lớp, giáo trình, bài làm, điểm và lịch sử không bị xóa khi môn ngừng hoạt động.

| Method | Path | Role | Request | Response |
|---|---|---|---|---|
| POST | /subjects | Teacher, CenterManager | CreateSubjectRequest | 201 Subject DTO |
| GET | /subjects | Authenticated | query isActive | 200 collection |
| GET | /subjects/{subjectId} | Authenticated | — | 200 Subject DTO |
| PATCH | /subjects/{subjectId} | Teacher, CenterManager | UpdateSubjectRequest + rowVersion | 200 Subject DTO |
| DELETE | /subjects/{subjectId} | CenterManager | — | 204 hoặc 409 nếu đã có evidence |

CreateSubjectRequest:

~~~json
{
  "subjectCode": "PHYSICS",
  "subjectName": "Vật lý",
  "description": "Môn Vật lý THPT"
}
~~~

## 38. Knowledge Node DTO

~~~json
{
  "nodeId": "101",
  "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
  "parentNodeId": "90",
  "nodeType": "Topic",
  "nodeCode": "MATH.LOG",
  "nodeName": "Mũ và Logarit",
  "description": "Các kiến thức về hàm mũ và logarit",
  "orderIndex": 2,
  "examImportance": 20,
  "estimatedLearningMinutes": 180,
  "isActive": true,
  "rowVersion": "1"
}
~~~

## 39. POST /knowledge/nodes

Quyền: Teacher hoặc CenterManager.

Request giống Node DTO, bỏ nodeId/rowVersion.
Response 201: Node DTO.

## 40. GET /knowledge/nodes

Quyền: Authenticated.

Query: subjectId bắt buộc; nodeType, parentNodeId, isActive.
Response 200: collection Node DTO, mặc định sort orderIndex/nodeId.

## 41. PATCH /knowledge/nodes/{nodeId}

Quyền: Teacher hoặc CenterManager.

Request:

~~~json
{
  "parentNodeId": "90",
  "nodeName": "Mũ và Logarit",
  "description": "Nội dung cập nhật",
  "orderIndex": 2,
  "examImportance": 20,
  "estimatedLearningMinutes": 180,
  "isActive": true,
  "rowVersion": "1"
}
~~~

Response 200.
Conflict DAG_CYCLE_DETECTED nếu đổi parent tạo cycle.

## 42. POST /knowledge/edges

Quyền: Teacher hoặc CenterManager.

Request:

~~~json
{
  "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
  "sourceNodeId": "100",
  "targetNodeId": "101",
  "relationType": "PrerequisiteOf",
  "weight": 1
}
~~~

Response 201:

~~~json
{
  "data": {
    "edgeId": "5001",
    "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
    "sourceNodeId": "100",
    "targetNodeId": "101",
    "relationType": "PrerequisiteOf",
    "weight": 1,
    "rowVersion": "1"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

## 43. Knowledge graph endpoints

| Method | Path | Role | Ý nghĩa |
|---|---|---|---|
| GET | /knowledge/graph?subjectId={id} | Authenticated | Nodes + edges cho visual/query |
| PATCH | /knowledge/edges/{edgeId} | Teacher, CenterManager | Update weight + rowVersion |
| DELETE | /knowledge/edges/{edgeId} | Teacher, CenterManager | Soft delete |
| DELETE | /knowledge/nodes/{nodeId} | CenterManager | Soft delete nếu chưa có evidence |

Graph response:

~~~json
{
  "data": {
    "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
    "nodes": [
      {
        "nodeId": "101",
        "parentNodeId": "90",
        "nodeType": "Topic",
        "nodeCode": "MATH.LOG",
        "nodeName": "Mũ và Logarit",
        "description": "Các kiến thức về hàm mũ và logarit",
        "orderIndex": 2,
        "examImportance": 20,
        "estimatedLearningMinutes": 180,
        "isActive": true,
        "rowVersion": "1"
      }
    ],
    "edges": [
      {
        "edgeId": "5001",
        "sourceNodeId": "100",
        "targetNodeId": "101",
        "relationType": "PrerequisiteOf",
        "weight": 1,
        "rowVersion": "1"
      }
    ]
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

`rowVersion` và các trường có thể chỉnh sửa trong graph response là dữ liệu OCC canonical cho giao diện lifecycle; client không được tự suy đoán hoặc thay bằng giá trị mặc định.

# Curriculum

## 44. Curriculum DTO

~~~json
{
  "curriculumId": "078a0cf5-10f7-4700-8064-380f59206f86",
  "teacherId": "2a584ad0-6ea5-4ff7-a3a9-9baf8cbc2036",
  "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
  "title": "Lộ trình Toán 12",
  "description": "Giáo trình nhập thủ công",
  "sourceFile": null,
  "reviewStatus": "Draft",
  "classIds": [
    "078a0cf5-10f7-4700-8064-380f59206f86"
  ],
  "nodeIds": ["100", "101"],
  "rowVersion": "1"
}
~~~

Ghi chú DTO:

- `sourceFile`: luôn `null` trong MVP.
- `nodeIds`: mảng string ID trả về theo thứ tự `CurriculumNode.OrderIndex` tăng dần.
- `classIds`: mảng string GUID trả về theo thứ tự deterministic (`ClassId` tăng dần).

## 45. Curriculum endpoints

### 45.1. Bảng Endpoint & Phân quyền

| Method | Path | Role | Ownership & Rules | Request / Response |
|---|---|---|---|---|
| POST | /curriculums | Teacher, CenterManager | Teacher: tự sở hữu (`teacherId` bắt buộc null). CenterManager: chỉ định `teacherId` hợp lệ. Student: 403 Forbidden. | CreateCurriculumRequest $\rightarrow$ 201 DTO |
| GET | /curriculums | Teacher, CenterManager | Teacher: chỉ xem bài do mình sở hữu. CenterManager: xem toàn Center. Student: 403 Forbidden. | Query `subjectId`, `status` $\rightarrow$ 200 Collection |
| GET | /curriculums/{id} | Teacher owner, CenterManager | Teacher: chỉ bài mình sở hữu. CenterManager: toàn Center. Non-owner/student: 404/403. | — $\rightarrow$ 200 DTO |
| PATCH | /curriculums/{id} | Teacher owner, CenterManager | Chỉ áp dụng khi `reviewStatus` là `Draft`. Bắt buộc `title`, `rowVersion`. | UpdateCurriculumRequest $\rightarrow$ 200 DTO |
| POST | /curriculums/{id}/publish | Teacher owner, CenterManager | Chỉ áp dụng khi `reviewStatus` là `Draft`. Bắt buộc `rowVersion`. | PublishCurriculumRequest $\rightarrow$ 200 DTO |
| PUT | /curriculums/{id}/classes | Teacher owner, CenterManager | Chỉ áp dụng khi `reviewStatus` là `Draft`. Atomic replace. Bắt buộc `rowVersion`. | UpdateCurriculumClassesRequest $\rightarrow$ 200 DTO |
| PUT | /curriculums/{id}/nodes | Teacher owner, CenterManager | Chỉ áp dụng khi `reviewStatus` là `Draft`. Atomic replace (1..N). Bắt buộc `rowVersion`. | UpdateCurriculumNodesRequest $\rightarrow$ 200 DTO |

### 45.2. Quy tắc Chi tiết Endpoints

#### 1. POST /curriculums (Tạo Curriculum)

Request payload:

~~~json
{
  "teacherId": null,
  "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
  "title": "Lộ trình Toán 12",
  "description": "Giáo trình nhập thủ công",
  "nodeIds": ["100", "101"]
}
~~~

Quy tắc xử lý:

- `teacherId`: nullable string GUID trong JSON.
  - **Caller là Teacher**:
    - `teacherId` bắt buộc phải là `null` hoặc omitted.
    - Server tự động gán `TeacherId = authenticated UserId`.
    - Nếu Teacher gửi `teacherId` non-null: từ chối 400 `VALIDATION_FAILED`.
  - **Caller là CenterManager**:
    - `teacherId` bắt buộc phải khác null / khác chuỗi rỗng. Nếu missing, null, hoặc rỗng: trả 400 `VALIDATION_FAILED`.
    - Teacher được chỉ định chỉ hợp lệ khi đồng thời thỏa mãn các điều kiện sau:
      1. Teacher tồn tại trong cùng Center (`Teacher.CenterId == CenterManager.CenterId`).
      2. `Teacher.IsDeleted == false`.
      3. Linked User tồn tại trong cùng Center (`User.CenterId == CenterManager.CenterId`).
      4. `User.IsDeleted == false`.
      5. `User.RoleName == Teacher` (hoặc Role `Teacher`).
      6. `User.Status == Active`.
    - Nếu bất kỳ điều kiện nào không đạt (không tồn tại, cross-tenant, inactive, deleted, hoặc role không phải Teacher): trả 404 `RESOURCE_NOT_FOUND`.
  - Tuyệt đối không tự chọn teacher đầu tiên; không gán CenterManager UserId vào TeacherId; không làm schema database nullable.
- Khởi tạo mặc định:
  - `reviewStatus = Draft`.
  - `sourceFile = null`.
  - `centerId` lấy từ authenticated tenant context.
  - `rowVersion = 1`.
- `subjectId`: required GUID, thuộc cùng Center, active, không deleted.
- `title`: required, độ dài thô (raw length) từ 1 đến 250 ký tự. Không trim trước khi kiểm tra độ dài.
- `description`: optional text.
- `nodeIds`: mảng string bắt buộc (có thể rỗng `[]`). Các `nodeId` không duplicate, mỗi ID là ASCII unsigned integer > 0. Mỗi Node phải active, không deleted, thuộc cùng Center và trùng `SubjectId` với Curriculum. `OrderIndex` được lưu chính xác theo vị trí mảng (1..N).

#### 2. GET /curriculums (Danh sách Curriculum)

Query parameters:

- `subjectId`: optional GUID string.
- `status`: optional string enum (`Draft`, `Published`, `Archived`).

Quy tắc non-pagination, visibility & filter:

- Endpoint P09-T01 **không hỗ trợ** query parameters `page` hoặc `pageSize`.
- Endpoint trả về toàn bộ collection đã lọc trong phạm vi ownership.
- Response dùng envelope thành công chuẩn với mảng `data: [...]`. Phần `meta` chỉ gồm `traceId` và `timestamp` (không có pagination meta `page`, `pageSize`, `totalItems`, `totalPages`).
- `Teacher`: chỉ nhận danh sách Curriculum có `TeacherId == authenticated UserId`.
- `CenterManager`: nhận tất cả Curriculum chưa bị xóa (`IsDeleted == false`) trong Center.
- `Student`: không thuộc allowed roles của endpoint, Authorization policy trả HTTP 403 Forbidden.
- Nếu không có kết quả: trả 200 OK với mảng `data: []`.
- Filter `status`: parse strict, case-sensitive theo enum `ReviewStatus`. Nếu không hợp lệ trả 400 `VALIDATION_FAILED`.
- Thứ tự kết quả (Deterministic ordering): Sắp xếp theo `UpdatedAt` giảm dần (`DESC`), sau đó `CurriculumId` tăng dần (`ASC`).

#### 3. GET /curriculums/{id} (Chi tiết Curriculum)

- Teacher chỉ truy cập được Curriculum do mình sở hữu. CenterManager truy cập được toàn bộ trong Center. Student nhận HTTP 403 Forbidden.
- Nếu không tồn tại, thuộc Center khác, đã bị soft-delete, hoặc Teacher không sở hữu: trả 404 `RESOURCE_NOT_FOUND` (fail-closed).

#### 4. PATCH /curriculums/{id} (Cập nhật thông tin cơ bản)

Request payload:

~~~json
{
  "title": "Lộ trình Toán 12 cập nhật",
  "description": "Nội dung cập nhật",
  "rowVersion": "1"
}
~~~

Quy tắc:

- Chỉ cho phép khi `reviewStatus == Draft`. Nếu trạng thái là `Published` hoặc `Archived`: trả 409 `INVALID_STATE_TRANSITION`.
- `title`: field **bắt buộc** trong `UpdateCurriculumRequest`. Nếu missing, `null`, chuỗi rỗng (`""`), hoặc chỉ chứa khoảng trắng (`"   "`): trả 400 `VALIDATION_FAILED`. Validate độ dài thô (raw length 1–250 ký tự) trên raw input trước mọi thao tác trim. Không trim để biến input vượt giới hạn thành hợp lệ.
- `description`: optional text update. Không tự đặt giới hạn 2000 ký tự.
- `rowVersion`: bắt buộc (áp dụng Strict rowVersion contract tại mục 45.3).

#### 5. POST /curriculums/{id}/publish (Xuất bản Curriculum)

Request payload:

~~~json
{
  "rowVersion": "1"
}
~~~

Quy tắc:

- Chỉ cho phép khi `reviewStatus == Draft`.
- Chuyển `reviewStatus` từ `Draft` $\rightarrow$ `Published`.
- Nếu `reviewStatus` hiện tại đã là `Published` hoặc `Archived`: trả 409 `INVALID_STATE_TRANSITION`.
- `rowVersion`: bắt buộc (áp dụng Strict rowVersion contract tại mục 45.3).

#### 6. PUT /curriculums/{id}/classes (Gán danh sách Lớp học)

Request payload:

~~~json
{
  "classIds": [
    "078a0cf5-10f7-4700-8064-380f59206f86"
  ],
  "rowVersion": "1"
}
~~~

Quy tắc:

- Chỉ cho phép khi `reviewStatus == Draft`. Nếu `Published` hoặc `Archived`: trả 409 `INVALID_STATE_TRANSITION`.
- `classIds`: mảng string GUID bắt buộc, được phép rỗng `[]` để gỡ bỏ toàn bộ lớp. Không chứa duplicate.
- Mỗi `classId` phải thuộc cùng Center, active (`Status == Active`), không deleted, và có `Class.SubjectId == Curriculum.SubjectId`. Nếu vi phạm: trả 404 `RESOURCE_NOT_FOUND`.
- Thực hiện thay thế toàn bộ (atomic replacement).
- `AssignedAt` lưu thời gian UTC hiện tại (`TimeProvider`).
- `AssignedBy` lưu authenticated `UserId`.
- `rowVersion`: bắt buộc (áp dụng Strict rowVersion contract tại mục 45.3).

#### 7. PUT /curriculums/{id}/nodes (Gán danh sách Bài học/Nút kiến thức theo thứ tự)

Request payload:

~~~json
{
  "nodeIds": ["100", "101"],
  "rowVersion": "1"
}
~~~

Quy tắc:

- Chỉ cho phép khi `reviewStatus == Draft`. Nếu `Published` hoặc `Archived`: trả 409 `INVALID_STATE_TRANSITION`.
- `nodeIds`: mảng string bắt buộc (có thể rỗng `[]`), không duplicate. Mỗi `nodeId` là ASCII unsigned integer > 0.
- Mỗi Node phải active, không deleted, thuộc cùng Center và trùng `SubjectId` với Curriculum. Nếu vi phạm: trả 404 `RESOURCE_NOT_FOUND`.
- Thực hiện thay thế toàn bộ (atomic replacement). Persist `OrderIndex` chính xác theo thứ tự mảng (1..N).
- `rowVersion`: bắt buộc (áp dụng Strict rowVersion contract tại mục 45.3).

### 45.3. Quy tắc Concurrency Control & State Machine

1. **State Machine**:
   - State lifecycle: `Draft` $\rightarrow$ `Published`.
   - Trạng thái `Published` và `Archived` là immutable trong Phase P09-T01. Mọi yêu cầu mutation (`PATCH`, `PUT /classes`, `PUT /nodes`, `POST /publish`) trên resource không ở trạng thái `Draft` phải bị từ chối với 409 `INVALID_STATE_TRANSITION`.
   - Không có endpoint chuyển trạng thái sang `Archived` trong MVP hiện tại.
2. **Strict Concurrency Control**:
   - Áp dụng thống nhất cho cả bốn mutation endpoints: `PATCH /curriculums/{id}`, `POST /curriculums/{id}/publish`, `PUT /curriculums/{id}/classes`, `PUT /curriculums/{id}/nodes`.
   - Trường `rowVersion` trong JSON payload bắt buộc phải:
     - Là JSON string bắt buộc.
     - Khớp chính xác định dạng ASCII digits `[0-9]+`.
     - Parse thành unsigned integer > 0 (`ulong > 0`).
     - Kiểm tra validation trên raw input; không trim leading/trailing whitespace.
     - Nếu missing, `null`, empty, whitespace-only, hoặc chứa định dạng không hợp lệ như `"+1"`, `"1.0"`, `" 1"`, `"1 "` $\rightarrow$ trả 400 `VALIDATION_FAILED`.
   - Token hợp lệ về định dạng nhưng không khớp với bản ghi CSDL hiện tại (stale rowVersion) $\rightarrow$ trả 409 `CONCURRENCY_CONFLICT`.
   - Thao tác mutation thành công sẽ tăng `Curriculum.RowVersion` thêm chính xác 1 đơn vị.

Không có upload/analyze/map AI endpoint trong MVP.

# Question Bank

## 46. Question DTO

~~~json
{
  "questionId": "9001",
  "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
  "primaryTopicNodeId": "101",
  "questionType": "MultipleChoice",
  "answerEvaluationMode": "TextExact",
  "difficulty": 3,
  "questionText": "Giải phương trình ...",
  "correctAnswer": "B",
  "solution": "Các bước giải do giáo viên cung cấp.",
  "expectedReasoning": "Xác định điều kiện, đổi về cùng cơ số, kết luận.",
  "gradingCriteria": {
    "schemaVersion": "1.0",
    "requiredIdeas": [
      "Xác định điều kiện",
      "Biến đổi đúng"
    ],
    "commonErrors": [
      "Quên điều kiện"
    ],
    "scoringNotes": "Ưu tiên reasoning."
  },
  "maxScore": 1,
  "estimatedTimeSeconds": 180,
  "reasoningRequired": true,
  "languageCode": "vi",
  "status": "Active",
  "options": [
    {
      "optionId": "9101",
      "label": "A",
      "text": "x = 1",
      "isCorrect": false,
      "orderIndex": 1,
      "misconception": "Quên đặt điều kiện x > 0 dẫn đến nghiệm ngoại lai"
    },
    {
      "optionId": "9102",
      "label": "B",
      "text": "x = 2",
      "isCorrect": true,
      "orderIndex": 2,
      "misconception": null
    }
  ],
  "knowledgeMappings": [
    {
      "nodeId": "101",
      "mappingRole": "Primary"
    }
  ],
  "rowVersion": "2"
}
~~~

Student-facing Question DTO không bao gồm correctAnswer, solution, expectedReasoning, gradingCriteria hoặc isCorrect của options.

## 47. POST /questions

Quyền: Teacher hoặc CenterManager.

Request: Question DTO bỏ IDs, status mặc định Draft, rowVersion. Trường `teacherId` tuân theo ownership contract giống Curriculum: Teacher phải bỏ qua hoặc gửi `null` và server tự gán chính mình; CenterManager bắt buộc chọn một Teacher active, chưa xóa, cùng Center. Server không tự chọn Teacher đầu tiên và không dùng CenterManager UserId làm `CreatedByTeacherId`.
Response 201: Teacher-facing Question DTO.

## 48. Question endpoints

| Method | Path | Role | Ghi chú |
|---|---|---|---|
| GET | /questions | Teacher, CenterManager | Filter subjectId/topicId/type/difficulty/status |
| GET | /questions/{id} | Teacher, CenterManager | Teacher-facing DTO |
| PATCH | /questions/{id} | Creator Teacher, CenterManager | Full editable payload + rowVersion |
| POST | /questions/{id}/activate | Creator Teacher, CenterManager | Validate options/criteria |
| POST | /questions/{id}/archive | Creator Teacher, CenterManager | Soft archive |
| DELETE | /questions/{id} | CenterManager | Chỉ Draft chưa có Attempt |

Activate request:

~~~json
{
  "rowVersion": "2"
}
~~~

### 48.1. POST /questions/import/preview

Quyền: Teacher có capability `curriculum.questions.create`. CenterManager không tự kế thừa quyền tạo nội dung học thuật của Teacher.
Content-Type: `multipart/form-data`

V1 (12/10/2026): file `.csv` hoặc `.xlsx` qua trường `file`; các trường multipart context: `subjectId` bắt buộc, `templateVersion=1.0`, `legacyMode=false`, `gradeLevel` tùy chọn (10–12), `difficulty=3`, `maxScore=10`, `estimatedTimeSeconds=120`, `reasoningRequired=false`, `visibility=Private`, `languageCode=vi`, `shortAnswerEvaluationMode=Manual`. Giá trị hợp lệ theo câu ưu tiên hơn defaults. Giá trị sai không bị thay bằng default. `teacherId` không được cung cấp: giáo viên import cho mình.

Mỗi câu trong template V1 có `TopicCode` và `QuestionType`; topic active cùng môn/tenant được resolve ngay tại preview. Legacy CSV chỉ được dùng khi bật `legacyMode=true`; `defaultTopicNodeId` là fallback chủ đề chung có kiểm tra, khối vẫn phải có từ file/defaults. Default ShortAnswer legacy là TextExact; V1 mới là Manual. Các cột scalar theo template; RequiredIdeas/CommonErrors nếu dùng là JSON arrays, không tách theo semicolon/pipe. ScoringNotes độc lập với Solution; quan niệm sai theo phương án được lưu trong grading criteria JSON và trả lại qua options DTO.

Mẫu xuất từ 15/10/2026 dùng tiêu đề tiếng Việt (ví dụ `Nội dung câu hỏi` → `QuestionText`, `Độ khó` → `Difficulty`, `Thời gian (giây)` → `EstimatedTimeSeconds`); canonical DTO/JSON và mã enum không đổi. Header tiếng Anh cũ vẫn hợp lệ; trùng alias Việt/Anh của cùng trường bị từ chối. Guide nhận `Phiên bản mẫu`/`TemplateVersion` và `Mã định danh môn học`/`SubjectId`, chuẩn hóa trước kiểm tra trùng/version/môn nguồn. Tên các trang vẫn là `Questions`, `Topics`, `Guide`; templateVersion vẫn 1.0.

Giới hạn 10 MiB upload, 50 MiB giải nén thực tế, 200 ZIP entries, 500 câu, 128 cột có dữ liệu/hàng, 200.000 XML nodes/part, XML depth 64, 20.000 ký tự/field và 2.000 ký tự/formula. Tổng giá trị trường đầu vào tối đa 10 MiB UTF-8, tính cả mỗi lần tham chiếu shared string và các dòng lỗi trước chuẩn hóa. Snapshot JSON giới hạn 30 MiB cả chiều dài và buffer capacity; vượt ngưỡng trả `NORMALIZED_DATA_LIMIT`. XLSX dùng sheet `Questions` theo workbook relationships; nhận shared/inline strings và từ chối ô formula/date/error sai profile, drawing/media/advanced sheets chưa hỗ trợ. CSV hỗ trợ quoted multiline và UTF-8 BOM. DOCX/TXT/TSV, media và rubric nhiều sheet chưa thuộc V1. `invalidCount` đếm câu lỗi; `errorCount` đếm thông báo. Điểm tối đa trong `(0, 999.99]`, tối đa hai chữ số thập phân; boolean không nhận diện bị báo lỗi.

Server kiểm tra cấu trúc/math safety và nghiệp vụ; browser kiểm tra syntax bằng KaTeX cùng renderer. V1 chỉ nhập Draft, không coi cờ kiểm tra math từ client là quyền xuất bản. Phiên 30 phút, ràng buộc actor/tenant/môn/owner/defaults/file hash và revision; process-local với cleanup, tối đa 8 phiên/actor, 256 phiên/process và tổng snapshot 30 MiB. Tối đa 2 preview đang xử lý; đầy slot trả `IMPORT_BUSY` ngay. Quota được kiểm tra trước clone snapshot. Chưa có receipt bền vững qua restart.

Response 200:

~~~json
{
  "data": {
    "previewToken": "prev_7f8c9b1a-...",
    "revision": 1,
    "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
    "expiresAt": "2026-10-12T10:30:00Z",
    "templateVersion": "1.0",
    "totalRows": 2,
    "validCount": 1,
    "invalidCount": 1,
    "errorCount": 1,
    "warningCount": 0,
    "validQuestions": [
      {
        "rowIndex": 2,
        "sheetName": "Questions",
        "questionKey": "Q001",
        "topicCode": "MATH-TOPIC-01",
        "topicName": "Chủ đề đã resolve",
        "primaryTopicNodeId": "101",
        "gradeLevel": 12,
        "visibility": "Private",
        "languageCode": "vi",
        "scoringNotes": "",
        "defaultedFields": ["Difficulty", "MaxScore"],
        "questionType": "MultipleChoice",
        "difficulty": 3,
        "questionText": "Nghiệm của phương trình...",
        "correctAnswer": "A",
        "solution": "Lời giải chi tiết...",
        "expectedReasoning": "Biến đổi tương đương...",
        "maxScore": 1.0,
        "estimatedTimeSeconds": 120,
        "reasoningRequired": true,
        "options": [
          { "optionLabel": "A", "optionText": "x = 1", "isCorrect": true, "orderIndex": 1, "misconception": null },
          { "optionLabel": "B", "optionText": "x = 2", "isCorrect": false, "orderIndex": 2, "misconception": "Sai dấu" },
          { "optionLabel": "C", "optionText": "x = 3", "isCorrect": false, "orderIndex": 3, "misconception": null },
          { "optionLabel": "D", "optionText": "x = 4", "isCorrect": false, "orderIndex": 4, "misconception": null }
        ],
        "requiredIdeas": ["Đặt điều kiện"],
        "commonErrors": ["Quên nghiệm"]
      }
    ],
    "errors": [
      {
        "rowIndex": 3,
        "sheetName": "Questions",
        "questionKey": "Q002",
        "columnName": "CorrectAnswer",
        "code": "INVALID_ANSWER",
        "field": "CorrectAnswer",
        "errorMessage": "Đáp án đúng không khớp với nhãn lựa chọn nào.",
        "rawValue": "E"
      }
    ],
    "warnings": []
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-20T10:30:00Z"
  }
}
~~~

### 48.2. POST /questions/import/confirm

Quyền: Teacher có capability `curriculum.questions.create`; actor và tenant phải trùng preview.

Request:

~~~json
{
  "previewToken": "prev_7f8c9b1a-...",
  "revision": 1,
  "importMode": "SelectedValid",
  "targetStatus": "Draft",
  "selectedQuestionKeys": ["Q001"]
}
~~~

Response 200:

~~~json
{
  "data": {
    "importedCount": 1,
    "skippedCount": 1,
    "questionIds": ["201"],
    "message": "Đã nhập 1 câu hỏi ở trạng thái Bản nháp."
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-20T10:30:00Z"
  }
}
~~~

`AllValid` yêu cầu toàn file không có câu lỗi và danh sách chọn rỗng. `SelectedValid` yêu cầu danh sách key không rỗng/không trùng, tất cả thuộc tập hợp lệ của phiên; số bỏ qua được trả rõ. Confirm không nhận subject/topic hoặc nội dung câu thay thế; tất cả lấy từ snapshot server. Kiểm tra lại owner/môn/topic và dữ liệu trước khi ghi; lưu atomically, fail/cancel rollback cả tập được chọn. Token chỉ dùng một lần, không cho xác nhận đồng thời. Khi kết quả commit không xác định, server tiêu thụ token và trả `IMPORT_COMMIT_UNCERTAIN`; giáo viên kiểm tra kho câu trước khi nhập lại. V1 không nhận targetStatus Active; kích hoạt qua API publish hiện có với quyền phù hợp.

# Assignments

### 48.3. Import V2: DOCX theo mẫu và gói câu hỏi có ảnh (15/10/2026)

Quyền Teacher/capability giống V1. Các route bên dưới có prefix `/api/v1`; V1 tiếp tục chỉ nhận template 1.0. **Không hỗ trợ TSV, Word tự do, OCR, ảnh riêng trong đáp án/lời giải hoặc nhiều ảnh mỗi câu.**

| Method | Route | Contract |
| --- | --- | --- |
| POST | `/questions/import-v2/preview` | Multipart `file` + context/defaults V1; bắt buộc `templateVersion=2.0`, `sourceProfile=docx-1.0` hoặc `media-1.0`; không legacy/defaultTopicNodeId. File tối đa 30 MiB, request 32 MiB. |
| POST | `/questions/import-v2/confirm` | Body confirm V1: previewToken/revision/importMode/selectedQuestionKeys/targetStatus=Draft. Không nhận câu hỏi/ảnh thay thế. Token V1/V2 không dùng chéo route. |
| GET | `/questions/import-v2/assets/{assetId}?revision=1` | Auth bình thường + header `X-Import-Preview-Token`; kiểm tra tenant/actor/role/revision/TTL. Binary `image/png`, `Cache-Control: no-store, private`, `nosniff`; không đặt token trong URL. |
| DELETE | `/questions/import-v2/session?revision=1` | Cùng auth/header; hủy phiên chưa confirm để giải phóng staging; 204 thành công, 404 khi không thuộc actor/đang confirm/không tồn tại. |

DOCX phải có bảng metadata đầu tiên `EduTwin Import / docx-1.0`, `TemplateVersion / 2.0`, `SubjectId / GUID`; mỗi câu một bảng `Trường / Nội dung`, header Việt/Anh giống V1 và hàng `Ảnh đề bài`. Tối đa một ảnh inline trong ô này, không crop/xoay/lật/nổi. Bảng `EduTwin Topics`/`EduTwin Guide` được bỏ qua có kiểm soát. Tracked changes, field, OLE, bảng lồng/gộp, dữ kiện ngoài bảng/header/footer/footnote và cấu trúc chưa nhận bị báo lỗi rõ.

Gói `media-1.0` là ZIP gồm đúng một `questions.xlsx` hoặc `questions.csv`, cùng `media/...`. Cột mới **Mã ảnh đề bài** (`ImageRef`) trỏ chính xác asset trong gói; không nhận URL, đường dẫn máy người dùng/Base64 hoặc ảnh thả nổi Excel. Guide XLSX dùng version 2.0; CSV dùng version từ context. File cũ V1 không tự có quyền dùng ImageRef. Từ chối tên trùng sau chuẩn hóa/case, traversal, symlink, external relationships, active content và media không được tham chiếu. Asset dùng chung được phép, quota số lần gán tính theo câu.

Preview thêm `sourceFormat`, `sourceProfile`; item/error thêm `candidateId`, `sourceLocation` (`partPath`, `questionIndex`, `tableIndex`, `tableRowIndex`, `cellIndex`, `paragraphIndex`, `field`, `relationshipId`). Item ảnh có `hasImage`, `imageAssetId`, `imageSha256`, `imageWidth`, `imageHeight`, `imageBytes`; không có bytes/Base64/path staging. InvalidCount theo candidate, lỗi độc lập theo câu cho phép SelectedValid; lỗi toàn package chặn cả phiên.

V2 giữ nguyên kiểm tra topic/defaults, grading modes và Draft. Văn bản LaTeX dùng `$...$` hoặc `$$...$$`; OMML thuộc subset chuyển sang cùng representation (phân số/căn/scripts/nary/limits/functions/delimiters/matrix/eqArr/accents). Cấu trúc chưa hỗ trợ trả `UNSUPPORTED_OMML` tại trường/đoạn nguồn; phân số Word `lin/skw` bị từ chối để tránh mất nghĩa nhóm tử/mẫu. Giới hạn 32 cấp/10.000 phần tử OMML, 2.000 ký tự công thức; DOCX XML tối đa 500.000 nodes/attributes mỗi part và tổng 1.000.000, depth 64, kiểm tra trước cấp phát DOM. NumericRational/Coordinate/MathEquivalent dùng đáp án công thức trần theo mode, không mở rộng thành CAS tổng quát. Native OMML trong đáp án ShortAnswer với mode TextExact (kể cả batch default) báo `UNSUPPORTED_NATIVE_MATH_ANSWER`; nhập đáp án chữ tường minh hoặc chọn mode phù hợp. Browser kiểm tra cú pháp KaTeX trước confirm; server kiểm tra safety/nghiệp vụ; chỉ lưu Draft.

Giới hạn: 500 câu, 20 câu có ảnh; 500 archive entries/100 MiB expanded tính cả XLSX con; tổng field UTF-8 10 MiB. Ảnh PNG/JPEG/WebP tĩnh tối đa 8 MiB/24 triệu pixel, tổng nguồn 40 MiB → decode/orientation/nền trắng/PNG bỏ metadata, cạnh dài ≤2048 và ≤2 MiB/ảnh; tổng ảnh theo lần gán ≤40 MiB. Một decoder/process, hai preview/process. Staging reserve 100 MiB/actor, 500 MiB/center, 1 GiB/process, TTL 30 phút; snapshot JSON dùng quota riêng 30 MiB. Native decode hữu hạn theo pixel; cancellation kiểm tra giữa các bước, không hứa ngắt lệnh native tức thì.

Confirm revalidate owner/môn/topic/hash/asset, giữ lease trong transaction và ghi Questions + Options + QuestionImages + HasImage nguyên tử. Rollback có thể retry giữ phiên còn hạn; thành công consume token và dọn cả ảnh không chọn. Commit không xác định trả `IMPORT_COMMIT_UNCERTAIN`, không tự retry. Hủy/fatal/TTL/restart dọn staging; store local yêu cầu một instance hoặc kiến trúc shared session riêng. Nginx chỉ nâng trần route preview V2 lên 32 MiB; V1 vẫn 11 MiB request.

## 49. Assignment DTO

~~~json
{
  "assignmentId": "12ae0f80-d90e-4627-964f-4404e692e3d6",
  "classId": "de17cff8-a6ce-4e42-9781-a1dc07e2e625",
  "title": "Bài luyện Mũ và Logarit",
  "instructions": "Trình bày rõ cách làm.",
  "dueAt": "2026-07-20T16:59:59Z",
  "timeLimitMinutes": 45,
  "status": "Draft",
  "questionCount": 3,
  "targetStudentCount": 5,
  "questions": [
    {
      "questionId": "9001",
      "orderIndex": 1,
      "points": 1
    }
  ],
  "targets": [
    {
      "studentId": "baf68743-a272-4983-a9e2-41663734a7c2",
      "targetSource": "GapGroup"
    }
  ],
  "rowVersion": "1"
}
~~~

## 50. POST /assignments

Quyền: Teacher owner của Class hoặc CenterManager.

Request:

~~~json
{
  "classId": "de17cff8-a6ce-4e42-9781-a1dc07e2e625",
  "title": "Bài luyện Mũ và Logarit",
  "instructions": "Trình bày rõ cách làm.",
  "dueAt": "2026-07-20T16:59:59Z",
  "timeLimitMinutes": 45,
  "questionIds": ["9001", "9002", "9003"],
  "targetMode": "SelectedStudents",
  "studentIds": [
    "baf68743-a272-4983-a9e2-41663734a7c2"
  ],
  "allowGradeMismatch": false,
  "gradeMismatchReason": null
}
~~~

Quy tắc nghiệp vụ:
- **targetMode**: Lưu trữ tường minh (`WholeClass` hoặc `SelectedStudents`). Tuyệt đối không suy đoán `WholeClass` khi danh sách target rỗng.
- **Ràng buộc SelectedStudents (Fail-Closed)**: Khi `targetMode == "SelectedStudents"`, danh sách `studentIds` bắt buộc không được rỗng và toàn bộ học sinh phải là thành viên hoạt động (`Active`) của chính lớp đó tại thời điểm tạo/cập nhật.
- **Ràng buộc học thuật theo khối**: Mặc định mọi câu hỏi phải cùng môn và cùng khối (`GradeLevel`) với lớp (hoặc câu hỏi chưa phân loại). Nếu giáo viên chủ đích giao câu hỏi khác khối (ví dụ lớp 12 làm bài lớp 11 để bù lỗ hổng), bắt buộc phải gửi `allowGradeMismatch: true` kèm lý do sư phạm `gradeMismatchReason` (không được để trống). Vi phạm sẽ bị từ chối với 400 `VALIDATION_FAILED`.
- **Ràng buộc Publish từ Draft**: `POST /assignments/{id}/publish` bắt buộc kiểm tra lớp còn `Active` (từ chối 409 `INVALID_STATE_TRANSITION` nếu lớp đã bị Archived) và tái xác thực toàn bộ học sinh trong `SelectedStudents` vẫn đang là thành viên hoạt động của lớp.

Response 201: Assignment DTO Draft.

## 51. Assignment endpoints

| Method | Path | Role | Ý nghĩa |
|---|---|---|---|
| GET | /assignments | Teacher, CenterManager | Filter classId/status/due range |
| GET | /assignments/{id} | Teacher owner, CenterManager | Full DTO |
| PATCH | /assignments/{id} | Teacher owner, CenterManager | Chỉ Draft; payload như create + rowVersion |
| POST | /assignments/{id}/publish | Teacher owner, CenterManager | Materialize targets/progress (kiểm tra lớp Active) |
| POST | /assignments/{id}/close | Teacher owner, CenterManager | Close |
| GET | /assignments/{id}/progress | Teacher owner, CenterManager | Student progress collection |
| GET | /students/me/assignments | Student | Filter status |
| GET | /students/me/assignments/{id} | Target Student | Student-facing questions |
| POST | /students/me/assignments/{id}/start | Target Student | Ghi nhận thời điểm bắt đầu làm bài (idempotent) |

### 51.1. POST /students/me/assignments/{id}/start

Quyền: Target Student được giao bài (Policy: `assignments.assignments.read`).

Response 200: `StudentAssignmentDetailResponse` chứa thông tin bài tập, `timeLimitMinutes`, `startedAt`, và danh sách câu hỏi.

Publish request:

~~~json
{
  "rowVersion": "1"
}
~~~

Publish response 200: Assignment DTO status Published.

Student assignment response không lộ đáp án:

~~~json
{
  "data": {
    "assignmentId": "12ae0f80-d90e-4627-964f-4404e692e3d6",
    "title": "Bài luyện Mũ và Logarit",
    "instructions": "Trình bày rõ cách làm.",
    "dueAt": "2026-07-20T16:59:59Z",
    "progress": {
      "status": "InProgress",
      "completedQuestionCount": 1,
      "totalQuestionCount": 3
    },
    "questions": [
      {
        "questionId": "9001",
        "questionType": "MultipleChoice",
        "difficulty": 3,
        "questionText": "Giải phương trình ...",
        "estimatedTimeSeconds": 180,
        "reasoningRequired": true,
        "languageCode": "vi",
        "options": [
          {
            "optionId": "9101",
            "label": "A",
            "text": "x = 1"
          }
        ],
        "attemptStatus": null
      }
    ]
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

# Learning Mode và AI Job

## 52. POST /learning/attempts

Quyền: Student (AccountType == Student, có permission learning.attempts.submit).

Request:

~~~json
{
  "clientSubmissionId": "60fc1a2f-c2d9-433a-bcee-f4fb3a520b7b",
  "questionId": "9001",
  "assignmentId": "12ae0f80-d90e-4627-964f-4404e692e3d6",
  "finalAnswer": "B",
  "reasoningText": "Em đặt điều kiện rồi đưa hai vế về cùng cơ số...",
  "drawingUploadToken": "CfDJ8...",
  "answerDisplayLatex": "\\frac{1}{2}",
  "timeSpentSeconds": 165,
  "confidence": 80,
  "answerChanges": 1,
  "skipped": false
}
~~~

Ràng buộc trường:
- `answerDisplayLatex`: Chuỗi LaTeX hiển thị công thức, độ dài tối đa 2048 ký tự (`VARCHAR(2048) NULL`).
- `drawingUploadToken`: Token ký Data Protection bind SHA-256 hash và upload nonce (tùy chọn).

Response 202:

~~~json
{
  "data": {
    "attemptId": "12001",
    "analysisJobId": "13001",
    "attemptStatus": "PendingAnalysis",
    "jobStatus": "Pending",
    "pollUrl": "/api/v1/learning/analysis-jobs/13001",
    "pollAfterMilliseconds": 3000
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:30:45.123456Z"
  }
}
~~~

Idempotency & Replay:

- Cùng Student + clientSubmissionId + cùng payload (bao gồm cả cùng drawingUploadToken/nonce): Trả lại 202 hoặc 200 Replay Success với dữ liệu Attempt hiện có, ngay cả khi file tạm đã được promote hoặc xóa.
- Cùng key nhưng khác payload hoặc khác token nonce: Trả 409 DUPLICATE_SUBMISSION.
- Trường hợp đua nộp bài (upload race) giữa các request song song dùng chung token: CSDL unique constraint `(center_id, upload_nonce)` là thẩm quyền tối cao; request thua nhận mã 409 UPLOAD_TOKEN_ALREADY_USED.

## 52.1. POST /learning/attempts/attachments/prepare-upload

Quyền: Student (AccountType == Student, có permission learning.attempts.submit).

Content-Type: `multipart/form-data` (form field: `file`).

Xác thực payload:

- Giới hạn dung lượng: 1 byte đến 5,242,880 bytes (5MB).
- Binary validation đầy đủ: 8-byte PNG signature (`0x89 0x50 0x4E 0x47 0x0D 0x0A 0x1A 0x0A`), chunk IHDR hợp lệ (Dimensions $\le 4096 \times 4096$, color types $\{0,2,4,6\}$, bit depth hợp lệ), decode streaming có giới hạn bộ nhớ (chống decompression bomb), và chunk kết thúc IEND kèm kiểm tra CRC. Từ chối file corrupt, truncated hoặc trailing garbage bytes.

Response 200:

~~~json
{
  "data": {
    "drawingUploadToken": "CfDJ8...",
    "expiresAtUtc": "2026-09-12T21:00:00Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-12T20:30:00Z"
  }
}
~~~

## 52.2. GET /learning/attempts/{attemptId}/attachment

Quyền: Student sở hữu Attempt; Teacher phụ trách bài tập được giao (thông qua `IAttemptTeacherReviewScopeGuard`: kiểm tra Attempt -> Assignment -> AssignmentTarget -> Class -> Teacher); CenterManager.

Fail-Closed Invariant:

- Free-practice attempts (`assignmentId == null`): Giáo viên truy cập trả về 404 RESOURCE_NOT_FOUND.
- Attempt ngoài phân công lớp của giáo viên: Trả về 404 RESOURCE_NOT_FOUND.
- Attempt không có ảnh đính kèm: Trả về 404 RESOURCE_NOT_FOUND.

Response 200: Stream nhị phân với `Content-Type: image/png`.

## 52.3. POST /learning/attempts/{attemptId}/retry

Quyền: Student sở hữu Attempt (Policy: `learning.attempts.submit`).

Chức năng: Yêu cầu AI chấm lại bài làm khi gặp sự cố hoặc phân tích chưa hoàn tất. Có cơ chế giãn cách `CooldownSeconds = 30s` và tối đa `MaxManualRetries = 3` lần. Không cho phép retry nếu học sinh đã mở xem lời giải (`solution_exposed_at != null`).

Response 200:

~~~json
{
  "data": {
    "attemptId": "12001",
    "jobId": "13002",
    "manualRetriesUsed": 1,
    "manualRetriesRemaining": 2,
    "nextRetryAllowedAt": "2026-09-20T10:30:30Z",
    "cooldownRemainingSeconds": 0
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-20T10:30:00Z"
  }
}
~~~

Lỗi 400: `VALIDATION_FAILED` (Hết lượt retry hoặc đã xem lời giải).
Lỗi 429: `COOLDOWN_ACTIVE` (Yêu cầu quá nhanh khi chưa hết 30s cooldown).

## 52.4. POST /learning/attempts/{attemptId}/review-request

Quyền: Student sở hữu Attempt (Policy: `learning.attempts.submit`).

Chức năng: Học sinh gửi phản ánh / khiếu nại kết quả chấm của AI tới giáo viên phụ trách.

Request:

~~~json
{
  "studentComment": "Em có cách giải rút gọn bằng cách đặt ẩn phụ t = 2^x, kết quả ra đúng nhưng AI chấm thiếu bước."
}
~~~

Response 200:

~~~json
{
  "data": {
    "requestId": 501,
    "attemptId": 12001,
    "studentId": "baf68743-a272-4983-a9e2-41663734a7c2",
    "questionId": 9001,
    "studentComment": "Em có cách giải rút gọn...",
    "status": "Pending",
    "teacherNote": null,
    "resolvedByTeacherId": null,
    "resolvedAt": null,
    "createdAt": "2026-09-20T10:30:00Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-20T10:30:00Z"
  }
}
~~~

## 53. GET /learning/analysis-jobs/{analysisJobId}

Quyền: Student sở hữu Attempt; Teacher owner; CenterManager.

Pending/Processing response:

~~~json
{
  "data": {
    "analysisJobId": "13001",
    "attemptId": "12001",
    "status": "Processing",
    "attemptStatus": "Processing",
    "retryCount": 0,
    "terminal": false,
    "feedbackUrl": null,
    "updatedAt": "2026-07-15T08:31:00Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:31:00Z"
  }
}
~~~

Terminal success response (Completed):

~~~json
{
  "data": {
    "analysisJobId": "13001",
    "attemptId": "12001",
    "status": "Completed",
    "attemptStatus": "Completed",
    "retryCount": 0,
    "terminal": true,
    "feedbackUrl": "/api/v1/learning/attempts/12001/feedback",
    "updatedAt": "2026-07-15T08:31:06Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:31:06Z"
  }
}
~~~

Terminal failure response (FailedTerminal / AnalysisFailed - chỉ xảy ra khi bài free-practice cạn kiệt 3 persisted retries do sự cố hạ tầng lưu trữ AttachmentStorageUnavailable; các lỗi AI/mạng thông thường luôn fallback thành công sang FallbackCompleted):

~~~json
{
  "data": {
    "analysisJobId": "13001",
    "attemptId": "12001",
    "status": "FailedTerminal",
    "attemptStatus": "AnalysisFailed",
    "errorCode": "AttachmentStorageUnavailable",
    "retryCount": 3,
    "terminal": true,
    "feedbackUrl": null,
    "updatedAt": "2026-07-15T08:32:30Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:32:30Z"
  }
}
~~~

Frontend Polling & Resubmit Flow:
- Frontend poll mỗi 3 giây, dừng ngay khi `terminal === true`.
- Với terminal failure (`status === "FailedTerminal"` hoặc `attemptStatus === "AnalysisFailed"`):
  - Giao diện học sinh hiển thị thông báo lỗi hạ tầng thân thiện kèm nút "Thử nộp lại" (Resubmit).
  - Luồng nộp lại:
    1. Giữ nguyên câu trả lời và nội dung bài làm trên giao diện.
    2. Sinh `clientSubmissionId` mới (UUID v4).
    3. Nếu có bản vẽ nháp, upload lại ảnh nháp qua `POST /learning/attempts/attachments/prepare-upload` để nhận `drawingUploadToken` mới.
    4. Gửi yêu cầu nộp bài mới qua `POST /learning/attempts`.
    5. Bắt đầu phiên polling mới theo `pollUrl` trả về.

## 54. GET /learning/attempts/{attemptId}/feedback

Quyền: Student owner; Teacher owner; CenterManager.

Response 200:

~~~json
{
  "data": {
    "attemptId": "12001",
    "questionId": "9001",
    "status": "Completed",
    "grading": {
      "isCorrect": true,
      "awardedScore": 1,
      "maxScore": 1,
      "reasonCode": "COORDINATE_EQUIVALENT",
      "source": "Deterministic"
    },
    "analysis": {
      "analysisId": "14001",
      "schemaVersion": "ai-analysis-v1",
      "methodDetected": "Đưa hai vế về cùng cơ số",
      "reasoningQuality": 72,
      "qualityBand": "Acceptable",
      "errorType": "Reasoning",
      "misconception": null,
      "missingSteps": ["Chưa kết luận đối chiếu điều kiện"],
      "rootCauseNodes": [
        {
          "nodeId": "101",
          "nodeName": "Mũ và Logarit"
        }
      ],
      "confidence": 85,
      "feedback": "Em đã chọn đúng phương pháp, cần đối chiếu điều kiện ở bước cuối.",
      "isFallback": false,
      "needsTeacherReview": false,
      "hasTeacherOverride": false
    },
    "twinChange": {
      "topicNodeId": "101",
      "topicName": "Mũ và Logarit",
      "previousMastery": 45,
      "newMastery": 51.75,
      "delta": 6.75,
      "explanation": "Mastery tăng do reasoning ở mức Acceptable và đáp án đúng."
    },
    "recommendation": {
      "recommendationId": "15001",
      "type": "TopicAndQuestion",
      "topicNodeId": "101",
      "topicName": "Mũ và Logarit",
      "questionId": "9004",
      "opportunityScore": 82.4,
      "explanation": "Topic có cơ hội tăng điểm cao và đã thỏa prerequisite."
    }
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:31:06Z"
  }
}
~~~

Fallback trả reasoningQuality/analysis confidence null, isFallback=true, needsTeacherReview=true.

## 55. GET /learning/attempts

Quyền:

- Student: chỉ của mình.
- Teacher: cần studentId và ownership.
- CenterManager: trong Center.

Query: studentId, subjectId, questionId, assignmentId, status, from, to, page, pageSize.
Response: collection Attempt Summary DTO.

## 56. GET /learning/next-question?subjectId={id}

Quyền: Student.

Response:

~~~json
{
  "data": {
    "strategy": "OpportunityGap",
    "recommendationId": "15001",
    "topic": {
      "nodeId": "101",
      "nodeName": "Mũ và Logarit",
      "mastery": 51.75
    },
    "question": {
      "questionId": "9004",
      "questionType": "ShortAnswer",
      "difficulty": 3,
      "questionText": "Tính ...",
      "maxScore": 10,
      "estimatedTimeSeconds": 240,
      "reasoningRequired": true,
      "languageCode": "vi",
      "options": []
    },
    "explanation": "Đề xuất dựa trên Opportunity Gap cao nhất."
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:31:06Z"
  }
}
~~~

Với `questionType = MultipleChoice`, `options` chứa `optionId`, `label`, `text` và `orderIndex`; tuyệt đối không trả `isCorrect`, đáp án đúng, lời giải hoặc tiêu chí chấm trước khi học sinh nộp bài. Với `ShortAnswer` và `Essay`, `options` là mảng rỗng.

Dưới 3 Attempt trả strategy LinearFallback.

# Student Dashboard và Twin

## 57. GET /students/me/dashboard?subjectId={subjectId}

Quyền: Student.

Response 200:

~~~json
{
  "data": {
    "student": {
      "studentId": "baf68743-a272-4983-a9e2-41663734a7c2",
      "fullName": "Trần Minh An"
    },
    "subject": {
      "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
      "subjectName": "Toán"
    },
    "goal": {
      "targetScore": 8.5,
      "remainingDays": 120,
      "currentPredictedScore": 5.2,
      "riskScore": 26.4
    },
    "masteryRadar": [
      {
        "topicNodeId": "100",
        "topicName": "Hàm số",
        "mastery": 62.5
      },
      {
        "topicNodeId": "101",
        "topicName": "Mũ và Logarit",
        "mastery": 51.75
      }
    ],
    "progressLine": [
      {
        "recordedAt": "2026-07-14T08:00:00Z",
        "overallSubjectMastery": 45.2
      },
      {
        "recordedAt": "2026-07-15T08:31:06Z",
        "overallSubjectMastery": 49.7
      }
    ],
    "action": {
      "recommendationId": "15001",
      "strategy": "OpportunityGap",
      "topicNodeId": "101",
      "topicName": "Mũ và Logarit",
      "questionId": "9004",
      "opportunityScore": 82.4,
      "explanation": "Topic có cơ hội tăng điểm cao nhất."
    },
    "generatedAt": "2026-07-15T08:31:06Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:31:06Z"
  }
}
~~~

## 58. Student Twin endpoints

| Method | Path | Query | Response |
|---|---|---|---|
| GET | /students/me/twin | subjectId required | Knowledge + Behavior summary |
| GET | /students/me/twin/history | subjectId, topicId optional, from/to | History collection |
| GET | /students/me/recommendation | subjectId required | Active Recommendation |
| POST | /students/me/recommendation/{id}/accept | — | 200 updated status |
| POST | /students/me/recommendation/{id}/dismiss | reason optional, tối đa 1000 ký tự | 200 updated status; reason được lưu vào audit state của recommendation |
| GET | /students/me/learning-path | subjectId required | Active Learning Path |

Các endpoint lộ trình chi tiết (Student, capability đọc/cập nhật own):

- `GET /students/me/learning-path/detailed?subjectId&classId`: schedule đã lưu, revalidate trạng thái câu hỏi hiện tại.
- Có thể thêm `pathId` (GUID) để đọc đúng phiên bản kế hoạch của buổi đã học khi recommendation đã thay bản mới. Luôn kiểm tra tenant + student + subject; session có classId phải khớp classId hiện tại và topic scope. Không tìm thấy/ngoài scope trả 404. Không có pathId vẫn đọc phiên bản hiện tại như trước.
- `POST /students/me/learning-path/generate`: whitelist self level/goal/pace/mode; note tối đa 1000 ký tự; invalid input 400, môn không tồn tại 404, prerequisite chưa đáp ứng 409.
- `GET /students/me/learning-path/sessions/{sessionId}?subjectId&classId`: buổi thuộc học sinh và scope hiện tại, kèm `rowVersion`, `startedAtUtc`.
- `PATCH /students/me/learning-path/sessions/{sessionId}?subjectId`: `{status,classId,history,expectedRowVersion?,acknowledgedActivities?}`. Client gửi version đã đọc; version cũ hoặc race DB trả 409. Start ghi thời gian server. Completed cần đủ attempt không skipped của học sinh cho câu trong buổi, sau lúc bắt đầu, đạt `requiredCorrectRate`. Evaluate tự kiểm tra và giữ InProgress/chuyển Completed/NeedsReview. Buổi không có câu cần xác nhận hoạt động tường minh. Tiến độ/checkpoint được cập nhật cùng schedule.
- `GET /learning/next-question?subjectId&classId&sessionId`: với sessionId chỉ chọn câu Active còn lại trong buổi đã bắt đầu; không lấy đề xuất chung thay thế. Buổi đã bắt đầu vẫn gắn path gốc khi recommendation được thay phiên bản.
- Schedule luyện tự do không giao Essay/Manual vì free-practice không có quyền teacher review; session cũ cũng loại các câu này. Nếu không còn câu tự chấm, buổi dùng hoạt động thay thế và acknowledgement tường minh, không coi correctness null là đúng.

Twin history item:

~~~json
{
  "historyId": "16001",
  "topicNodeId": "101",
  "topicName": "Mũ và Logarit",
  "eventSource": "AIAnalysis",
  "previousMastery": 45,
  "newMastery": 51.75,
  "delta": 6.75,
  "reasoningQuality": 72,
  "explanation": "Mastery tăng do reasoning ở mức Acceptable và đáp án đúng.",
  "recordedAt": "2026-07-15T08:31:06Z"
}
~~~

# Teacher Dashboard, Gap Groups và Override

## 59. GET /classes/{classId}/dashboard

Quyền: Teacher owner. CenterManager dùng cùng endpoint nếu cần.

Query: riskThreshold default 70.

Response:

~~~json
{
  "data": {
    "class": {
      "classId": "de17cff8-a6ce-4e42-9781-a1dc07e2e625",
      "className": "Toán 12A",
      "subjectId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
      "subjectName": "Toán"
    },
    "overview": {
      "studentCount": 30,
      "averagePredictedScore": 6.15,
      "averageMastery": 61.5,
      "assignmentCompletionRate": 78.3
    },
    "highRiskStudents": [
      {
        "studentId": "baf68743-a272-4983-a9e2-41663734a7c2",
        "fullName": "Trần Minh An",
        "targetScore": 8.5,
        "predictedScore": 1,
        "remainingDays": 15,
        "riskScore": 73.13
      }
    ],
    "weakTopics": [
      {
        "topicNodeId": "101",
        "topicName": "Mũ và Logarit",
        "averageMastery": 42.3,
        "affectedStudentCount": 18
      }
    ],
    "gapGroups": [
      {
        "groupKey": "topic-101-below-60",
        "topicNodeId": "101",
        "topicName": "Mũ và Logarit",
        "threshold": 60,
        "studentCount": 5,
        "studentIds": [
          "baf68743-a272-4983-a9e2-41663734a7c2"
        ],
        "suggestedAction": "Giao bài luyện Mũ và Logarit."
      }
    ],
    "generatedAt": "2026-07-15T08:31:06Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T08:31:06Z"
  }
}
~~~

Gap Group là projection động, không tạo table riêng.

## 60. GET /teachers/me/review-queue

Quyền: Teacher.

Query: classId optional, page, pageSize.
Chỉ trả Analysis needsTeacherReview=true của Student thuộc Class Teacher.

Response item:

~~~json
{
  "analysisId": "14001",
  "attemptId": "12001",
  "studentId": "baf68743-a272-4983-a9e2-41663734a7c2",
  "studentName": "Trần Minh An",
  "questionId": "9001",
  "questionText": "Giải phương trình ...",
  "finalAnswer": "B",
  "reasoningText": "Em đặt điều kiện...",
  "isFallback": true,
  "reasoningQuality": null,
  "feedback": "AI không khả dụng; kết quả tạm dựa trên đáp án.",
  "createdAt": "2026-07-15T08:31:06Z",
  "hasStudentReviewRequest": true,
  "studentReviewReason": "Em giải bằng cách đặt ẩn phụ t = 2^x, ra đúng đáp án nhưng AI trừ điểm."
}
~~~

## 61. POST /teachers/me/reasoning-analyses/{analysisId}/override

Quyền: Teacher có ownership hoặc CenterManager.

Request:

~~~json
{
  "reasoningQuality": 78,
  "errorType": "Presentation",
  "feedback": "Cách làm đúng nhưng thiếu kết luận.",
  "isCorrect": true,
  "reason": "Giáo viên đã kiểm tra trực tiếp bài làm.",
  "overrideVersion": 0
}
~~~

Response 200:

~~~json
{
  "data": {
    "analysisId": "14001",
    "hasTeacherOverride": true,
    "overrideVersion": 1,
    "overriddenAt": "2026-07-15T09:00:00Z",
    "replay": {
      "studentId": "baf68743-a272-4983-a9e2-41663734a7c2",
      "topicNodeId": "101",
      "attemptsReplayed": 4,
      "previousMastery": 51.75,
      "newMastery": 58.2,
      "newRiskScore": 35.1,
      "recommendationRecalculated": true
    }
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-07-15T09:00:00Z"
  }
}
~~~

Toàn bộ replay là transaction. Conflict nếu overrideVersion cũ.

## 62. GET /teachers/me/students/{studentId}/twin

Quyền: Teacher có ownership.
Query: subjectId required.
Response: Student dashboard data + chi tiết History/Reasoning gần nhất, không trả secret/raw Gemini.

# Health và operational endpoints

## 63. GET /health/live

Quyền: Anonymous.
Response 200:

~~~json
{
  "status": "Healthy"
}
~~~

Không kiểm tra dependency.

## 64. GET /health/ready

Quyền: Anonymous trong local container network; có thể hạn chế ngoài môi trường local.

Response 200 khi API và MySQL sẵn sàng:

~~~json
{
  "status": "Healthy",
  "checks": {
    "mysql": "Healthy"
  }
}
~~~

Gemini không là readiness dependency vì có fallback.

# Authorization matrix

## 65. Ma trận quyền

| Resource/use case | Student | Teacher | CenterManager |
|---|:---:|:---:|:---:|
| Login/me/logout | Own | Own | Own |
| Manage Center | — | — | Center |
| Create Teacher | — | — | Center |
| Create Student | — | Own Classes | Center |
| Manage Class | — | Read own | CRUD Center |
| Manage Subject/KG | Read | CRUD Center content | CRUD |
| Manage Curriculum | — | Own | All Center |
| Manage Question | Student-safe read | Own/Create | All Center |
| Manage Assignment | Read targeted | Own Classes | All Center |
| Submit Attempt | Own | — | — |
| View Attempt/Feedback | Own | Own Classes | Center |
| Student Dashboard | Own | Own Classes | Center |
| Teacher Dashboard | — | Own Classes | Center |
| Center Dashboard | — | — | Center |
| Teacher Override | — | Own Classes | Center |

“Own Classes” luôn phải được kiểm tra bằng quan hệ Teacher–Class và Class–Student; không dựa vào ID client.

Ma trận trên mô tả legacy baseline và resource scope nghiệp vụ. Trong migration v2, mỗi ô cho phép phải được ánh xạ sang permission code; accountType hoặc role legacy không được tự cấp quyền cho endpoint đã cutover.

# Dynamic Authorization v2 [Target — chưa cutover]

## 66. Mô hình authorization và capability catalog

Mỗi request bảo vệ phải đạt đồng thời:

1. access token hợp lệ và auth_version claim khớp users.auth_version hiện hành;
2. effective permission tương ứng;
3. cùng Center từ ITenantContext;
4. resource scope/ownership nếu permission không có scope toàn Center.

Account type là domain boundary, không phải authorization shortcut. Mỗi role có accountType immutable; catalog khai báo allowedAccountTypes; user chỉ nhận role cùng accountType.

Permission code dùng dạng module.resource.action. Catalog v1 tối thiểu:

| Nhóm | Permission code |
|---|---|
| Authorization | authorization.permissions.read, authorization.roles.read, authorization.roles.create, authorization.roles.update, authorization.roles.archive, authorization.roles.manage_permissions, authorization.user_roles.read, authorization.user_roles.assign, authorization.audit.read |
| Organization | organization.center.read, organization.center.update, organization.teachers.read, organization.teachers.create, organization.teachers.update, organization.teachers.delete, organization.students.read, organization.students.create, organization.students.update, organization.students.delete, organization.classes.read, organization.classes.create, organization.classes.update, organization.classes.manage_members |
| Knowledge | knowledge.subjects.read, knowledge.subjects.create, knowledge.subjects.update, knowledge.subjects.delete, knowledge.nodes.read, knowledge.nodes.create, knowledge.nodes.update, knowledge.nodes.delete, knowledge.edges.read, knowledge.edges.create, knowledge.edges.update, knowledge.edges.delete |
| Curriculum | curriculum.curriculums.read, curriculum.curriculums.create, curriculum.curriculums.update, curriculum.curriculums.publish, curriculum.questions.read, curriculum.questions.create, curriculum.questions.update, curriculum.questions.publish, curriculum.questions.delete |
| Assignment | assignments.assignments.read, assignments.assignments.create, assignments.assignments.update, assignments.assignments.publish, assignments.assignments.close |
| Learning/Twin | learning.attempts.submit, learning.attempts.read_own, learning.attempts.read_scoped, twin.student.read_own, twin.student.read_scoped, twin.student.update_own, twin.student.update_scoped, twin.reasoning.review, twin.reasoning.override, recommendations.student.read_own |
| Dashboard | dashboards.student.read_own, dashboards.teacher.read_scoped, dashboards.center.read |
| Platform | platform.centers.read, platform.centers.manage, platform.managers.manage |

Bootstrap allowedAccountTypes dưới đây là normative và bảo toàn ranh giới role hiện tại:

- PlatformAdmin: platform.centers.read, platform.centers.manage, platform.managers.manage.
- Student: learning.attempts.submit, learning.attempts.read_own, twin.student.read_own, twin.student.update_own, recommendations.student.read_own, dashboards.student.read_own.
- Teacher: dashboards.teacher.read_scoped.
- CenterManager: authorization.permissions.read, authorization.roles.read, authorization.roles.create, authorization.roles.update, authorization.roles.archive, authorization.roles.manage_permissions, authorization.user_roles.read, authorization.user_roles.assign, authorization.audit.read, organization.center.read, organization.center.update, organization.teachers.create, organization.teachers.update, organization.teachers.delete, organization.students.delete, organization.classes.create, organization.classes.update, knowledge.subjects.delete, knowledge.nodes.delete, curriculum.questions.delete, dashboards.center.read.
- Teacher hoặc CenterManager: organization.teachers.read, organization.students.create, organization.students.update, organization.classes.read, organization.classes.manage_members, knowledge.subjects.create, knowledge.subjects.update, knowledge.nodes.create, knowledge.nodes.update, knowledge.edges.create, knowledge.edges.update, knowledge.edges.delete, curriculum.curriculums.read, curriculum.curriculums.create, curriculum.curriculums.update, curriculum.curriculums.publish, curriculum.questions.read, curriculum.questions.create, curriculum.questions.update, curriculum.questions.publish, assignments.assignments.create, assignments.assignments.update, assignments.assignments.publish, assignments.assignments.close, learning.attempts.read_scoped, twin.student.read_scoped, twin.student.update_scoped, twin.reasoning.review, twin.reasoning.override.
- Student, Teacher hoặc CenterManager: organization.students.read, knowledge.subjects.read, knowledge.nodes.read, knowledge.edges.read, assignments.assignments.read.

Với permission dùng chung, endpoint vẫn phải áp dụng projection và resource scope đúng actor. Ví dụ Student có organization.students.read chỉ đọc hồ sơ của chính mình và assignments.assignments.read chỉ dùng student-safe route/projection; permission không cho phép gọi management projection.

Catalog đầy đủ phải được seed idempotent. Mặc định isSensitive = false và isDelegable = true cho catalog v1. isSensitive = true chính xác cho authorization.roles.create, authorization.roles.update, authorization.roles.archive, authorization.roles.manage_permissions, authorization.user_roles.assign, authorization.audit.read, organization.center.update, organization.teachers.create, organization.teachers.update, organization.teachers.delete, organization.students.create, organization.students.update, organization.students.delete, organization.classes.create, organization.classes.update, organization.classes.manage_members, knowledge.subjects.delete, knowledge.nodes.delete, knowledge.edges.delete, curriculum.curriculums.publish, curriculum.questions.publish, curriculum.questions.delete, assignments.assignments.publish, assignments.assignments.close, twin.student.update_scoped và twin.reasoning.override. Các quyền platform.* luôn có isDelegable = false. Thay đổi mapping/flag là contract change, không phải cấu hình tùy ý qua UI.

Tài khoản PlatformAdmin quản trị ở Root Tenant PLATFORM (không nằm trong Center thường). Mọi endpoint dưới /authorization chỉ thao tác trong Center của caller, ngoại trừ permission catalog global chỉ đọc.

TenantAdminCorePermissionsV1 gồm chính xác:

- authorization.permissions.read;
- authorization.roles.read;
- authorization.roles.create;
- authorization.roles.update;
- authorization.roles.archive;
- authorization.roles.manage_permissions;
- authorization.user_roles.read;
- authorization.user_roles.assign;
- authorization.audit.read.

Last-admin check phải mô phỏng effective permission sau mutation và xác nhận còn ít nhất một User Active có accountType CenterManager chứa đủ chín permission. Check này áp dụng cho role archive/update, role-permission replace, user-role replace và user disable/delete liên quan; transaction phải re-read/concurrency-check trước commit.

## 67. GET /authorization/permissions

Permission: authorization.permissions.read.

Query: module, accountType, status; page/pageSize theo quy ước chung.

Response 200 item:

~~~json
{
  "permissionCode": "organization.students.update",
  "module": "Organization",
  "resource": "Students",
  "action": "update",
  "description": "Quản lý học sinh trong trung tâm",
  "allowedAccountTypes": ["CenterManager"],
  "isSensitive": true,
  "isDelegable": true,
  "status": "Active"
}
~~~

Endpoint không cho tạo/sửa/xóa permission catalog.

action phải đúng segment cuối của permissionCode; allowedAccountTypes sắp xếp deterministic theo Student, Teacher, CenterManager.

## 68. Role endpoints

| Method | Path | Permission | Kết quả |
|---|---|---|---|
| GET | /authorization/roles | authorization.roles.read | Danh sách role trong Center |
| POST | /authorization/roles | authorization.roles.create | 201 tạo role |
| GET | /authorization/roles/{roleId} | authorization.roles.read | Chi tiết role và permission |
| PATCH | /authorization/roles/{roleId} | authorization.roles.update; archive cần authorization.roles.archive | 200 cập nhật tên/mô tả/status |

GET list query: search, accountType, status, page, pageSize. Response item dùng Role response bên dưới.

POST request:

~~~json
{
  "roleCode": "ACADEMIC_COORDINATOR",
  "roleName": "Điều phối học thuật",
  "accountType": "Teacher",
  "description": "Quản lý nội dung và theo dõi lớp"
}
~~~

PATCH request:

~~~json
{
  "roleName": "Điều phối học thuật",
  "description": "Quản lý nội dung trong trung tâm",
  "status": "Active",
  "rowVersion": "3",
  "reason": "Điều chỉnh phạm vi công việc học kỳ 1"
}
~~~

Role response:

~~~json
{
  "roleId": "171bdf0d-bd77-4956-b575-449742199a2d",
  "roleCode": "ACADEMIC_COORDINATOR",
  "roleName": "Điều phối học thuật",
  "accountType": "Teacher",
  "description": "Quản lý nội dung trong trung tâm",
  "isSystemRole": false,
  "status": "Active",
  "permissionCodes": ["knowledge.nodes.update"],
  "activeUserCount": 2,
  "rowVersion": "3"
}
~~~

Quy tắc validation & lifecycle:
- `roleCode`: 1–64 ký tự, bắt đầu bằng chữ cái in hoa (`^[A-Z][A-Z0-9_]*$`), immutable sau khi tạo.
- `roleName`: 1–150 ký tự.
- `description`: Tối đa 500 ký tự.
- `accountType`: Bắt buộc (`CenterManager`, `Teacher`, `Student`), immutable sau khi tạo.
- Archive role system được bảo vệ hoặc role đang cần để duy trì tenant administrator cuối cùng trả 409.

## 69. PUT /authorization/roles/{roleId}/permissions

Permission: authorization.roles.manage_permissions.

Semantics: thay thế atomic toàn bộ permission set của role; không phải append mơ hồ.

Request:

~~~json
{
  "permissionCodes": [
    "knowledge.nodes.read",
    "knowledge.nodes.update"
  ],
  "rowVersion": "3",
  "reason": "Bổ sung quyền quản lý knowledge graph"
}
~~~

Response 200: Role response với rowVersion mới.

Rules:

- Mọi permission code phải tồn tại, Active và isDelegable.
- Permission phải liệt kê accountType của role trong allowedAccountTypes; mismatch trả ROLE_ACCOUNT_TYPE_MISMATCH.
- Với target role Student/Teacher, actor có authorization.roles.manage_permissions được cấp mọi permission Active, isDelegable và tương thích accountType; không yêu cầu actor sở hữu operational permission khác account type.
- Với target role CenterManager, permission set mới phải là subset effective permission của actor.
- Không được tự nâng quyền trực tiếp hoặc gián tiếp qua role actor đang giữ.
- Không được làm mất tenant administrator cuối cùng.
- Thay đổi role_permissions, audit log và users.auth_version của mọi user chịu ảnh hưởng nằm trong một transaction; refresh token của các user đó bị revoke theo policy.
- Duplicate code trong request trả 400; stale rowVersion hoặc last-admin conflict trả 409; cross-tenant role trả 404.

## 70. User-role assignment và audit endpoints

| Method | Path | Permission | Kết quả |
|---|---|---|---|
| GET | /authorization/users | authorization.user_roles.read | Danh sách người dùng trong Center (CenterManager, Teacher, Student) hỗ trợ tìm kiếm & phân trang |
| GET | /authorization/users/{userId}/roles | authorization.user_roles.read | Role active/revoked của user cùng Center |
| PUT | /authorization/users/{userId}/roles | authorization.user_roles.assign | Replace atomic active role set |
| GET | /authorization/audit | authorization.audit.read | Audit collection chỉ trong Center |

### GET /authorization/users

Query parameters:
- `search`: Tìm kiếm theo username hoặc displayName.
- `accountType`: Lọc theo loại tài khoản (`CenterManager`, `Teacher`, `Student`), tùy chọn.
- `status`: Lọc theo trạng thái tài khoản (`Active`, `Disabled`, ...), tùy chọn.
- `page`: Trang truy vấn (mặc định 1).
- `pageSize`: Số lượng bản ghi mỗi trang (mặc định 20, tối đa 100).

Response 200:

~~~json
{
  "data": [
    {
      "userId": "4bd79f57-55bb-4f08-a69b-47ee532343f1",
      "username": "teacher_nguyen",
      "displayName": "Nguyễn Văn Giáo Viên",
      "accountType": "Teacher",
      "status": "Active",
      "rowVersion": "2",
      "authVersion": 1,
      "createdAt": "2026-09-08T09:00:00Z"
    }
  ],
  "meta": {
    "page": 1,
    "pageSize": 20,
    "totalItems": 1,
    "totalPages": 1
  }
}
~~~

PUT request:

~~~json
{
  "roleIds": [
    "171bdf0d-bd77-4956-b575-449742199a2d"
  ],
  "rowVersion": "7",
  "reason": "Phân công điều phối học thuật tuần 2"
}
~~~

Response 200:

~~~json
{
  "data": {
    "userId": "4bd79f57-55bb-4f08-a69b-47ee532343f1",
    "accountType": "Teacher",
    "roles": [
      {
        "roleId": "171bdf0d-bd77-4956-b575-449742199a2d",
        "roleCode": "ACADEMIC_COORDINATOR",
        "roleName": "Điều phối học thuật",
        "accountType": "Teacher",
        "permissionCodes": ["knowledge.nodes.update"]
      }
    ],
    "permissions": ["knowledge.nodes.update"],
    "rowVersion": "8",
    "authorizationVersion": 5
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-08T09:00:00Z"
  }
}
~~~

Rules:

- User, actor và mọi role phải cùng Center; cross-tenant ID trả 404.
- accountType của mọi role phải trùng accountType của user; gán chéo loại tài khoản trả 400 ROLE_ACCOUNT_TYPE_MISMATCH.
- Khi target user là Student/Teacher, actor có authorization.user_roles.assign được gán role Active tương thích; role có thể chứa operational permission khác account type của actor.
- Khi target user là CenterManager, effective permission sau gán phải là subset effective permission của actor.
- Cấm tự nâng quyền và cấm làm mất tenant administrator cuối cùng.
- roleIds không trùng; role Archived bị từ chối.
- Request rowVersion là concurrency token của target User; stale rowVersion trả 409 CONCURRENCY_CONFLICT. Client không gửi expected authorizationVersion cho mutation này.
- Replace assignment, audit log, users.auth_version increment và refresh-token invalidation policy phải atomic.
- Sau commit thành công, response trả rowVersion mới và authorizationVersion mới. authorizationVersion chỉ là security invalidation counter của target User, không thay rowVersion.
- Audit query hỗ trợ đầy đủ bộ lọc H3: `from`, `to`, `actorUserId`, `targetUserId`, `targetId`, `permissionCode`, `actionType`, `page`/`pageSize`; không trả before/after JSON chứa secret (redacted).

## 71. Evidence Gate contract

Evidence Gate là BLL policy deterministic, không phải endpoint cho client tự chọn trust level hoặc weight. Feedback/teacher review projection được phép trả:

~~~json
{
  "evidence": {
    "sourceType": "AI",
    "trustLevel": "Reduced",
    "decisionMode": "AIWeighted",
    "reasoningWeight": 0.5,
    "reasonCodes": ["AI_CONFIDENCE_50_79"],
    "requiresTeacherReview": false,
    "policyVersion": "evidence-gate-v1",
    "analysisOverrideVersion": 0,
    "evaluatedAt": "2026-09-08T09:00:00Z"
  }
}
~~~

Rules:

- sourceType là AI, RuleFallback hoặc TeacherOverride.
- trustLevel là Trusted, Reduced hoặc ReviewOnly.
- decisionMode là AIWeighted, DeterministicOnly hoặc HumanConfirmed.
- AI + Trusted + AIWeighted: confidence 80–100 sau structural/semantic/contradiction checks, weight 1.0.
- AI + Reduced + AIWeighted: confidence 50–79 sau các checks trên, weight 0.5.
- AI + ReviewOnly + AIWeighted: confidence dưới 50, thiếu evidence hoặc anomaly/contradiction, weight 0.
- RuleFallback + ReviewOnly + DeterministicOnly: Gemini không khả dụng/không hợp lệ sau retry, weight 0.
- TeacherOverride + Trusted + HumanConfirmed: teacher có twin.reasoning.override, resource scope và lý do hợp lệ; weight 1.0 sau replay.
- Replay là event/history và không phải sourceType, trustLevel hoặc decisionMode.
- Fallback/ReviewOnly không đổi Knowledge Mastery nhưng vẫn có thể cập nhật Behavior Twin từ dữ liệu quan sát được.
- Client không gửi policyVersion, trustLevel, reasoningWeight hoặc reasonCodes trong attempt/override request.
- Client cũng không gửi sourceType, decisionMode hoặc analysisOverrideVersion; đây là server-owned projection.
- Gemini response confidence chỉ là input sau validation/contradiction gate, không phải quyết định cuối cùng.

# Contract cho AI adapter

## 72. IAIService request contract logic

Đây là internal BLL contract, không phải public endpoint:

~~~json
{
  "schemaVersion": "ai-analysis-v1",
  "language": "vi",
  "question": {
    "questionType": "MultipleChoice",
    "questionText": "Giải phương trình ...",
    "correctAnswer": "B",
    "solution": "Lời giải chuẩn",
    "expectedReasoning": "Các ý mong đợi",
    "gradingCriteria": {
      "schemaVersion": "1.0",
      "requiredIdeas": ["Xác định điều kiện"],
      "commonErrors": ["Quên điều kiện"],
      "scoringNotes": "Ưu tiên reasoning"
    }
  },
  "studentSubmission": {
    "finalAnswer": "B",
    "reasoningText": "Em đặt điều kiện...",
    "timeSpentSeconds": 165,
    "confidence": 80,
    "answerChanges": 1
  },
  "allowedKnowledgeNodes": [
    {
      "nodeId": "101",
      "nodeName": "Mũ và Logarit"
    }
  ]
}
~~~

Không gửi username, password, token, center name hoặc dữ liệu Student không cần thiết.

IAIService chỉ tạo observation/analysis. Adapter không đọc/ghi hoặc quyết định mastery delta, risk score, opportunity rank, permission hay authorization outcome.

### 72.1. Pedagogical & Evaluation Guidelines (Anti-anchoring Bias Mitigation)

Prompt gửi tới AI model bắt buộc tích hợp 6 nguyên tắc sư phạm nhằm chống thiên kiến rập khuôn (anti-anchoring bias):

1. **Reference Solution Independence**: Lời giải mẫu của giáo viên chỉ là một phương án tham khảo, không phải đáp án duy nhất. Không trừ điểm học sinh chỉ vì dùng phương pháp, ký hiệu hoặc hướng tiếp cận khác lời giải mẫu.
2. **Alternative Valid Methods**: Các phương pháp giải hợp lệ khác (đại số vs hình học, bảo toàn năng lượng vs động học, thế vs cộng đại số, v.v.) dẫn đến kết quả đúng qua các bước logic chặt chẽ BẮT BUỘC phải được công nhận và cho điểm suy luận (reasoning quality) cao.
3. **Omitted Trivial Steps**: Không trừ điểm khi học sinh bỏ qua các bước tính nhẩm, biến đổi trung gian đơn giản nếu mạch tư duy đúng đắn và kết quả cuối cùng chính xác.
4. **Rubric-First Evaluation**: Đánh giá bài làm dựa trên tiêu chí chấm (grading criteria / rubric: required ideas, common errors, scoring notes) thay vì đối chiếu từng dòng với lời giải mẫu.
5. **Genuine Errors Only**: Chỉ trừ điểm khi có lỗi sai khái niệm thực sự, lập luận ngụy biện, sai sót tính toán hoặc thiếu ý bắt buộc không thể suy ra được.
6. **Uncertainty Calibration & Teacher Review**: Nếu bài làm mơ hồ hoặc dùng phương pháp lạ/sáng tạo chưa thể khẳng định chắc chắn, AI phải hạ điểm tin cậy (`confidence`) tương ứng và giải thích rõ sắc thái sư phạm trong nhận xét để chuyển giáo viên thẩm định lại.

## 73. Gemini response contract

~~~json
{
  "schemaVersion": "ai-analysis-v1",
  "language": "vi",
  "methodDetected": "Đưa hai vế về cùng cơ số",
  "reasoningQuality": 72,
  "errorType": "Reasoning",
  "misconception": null,
  "missingSteps": ["Chưa đối chiếu điều kiện"],
  "rootCauseNodeIds": ["101"],
  "confidence": 85,
  "feedback": "Em đã chọn đúng phương pháp nhưng cần đối chiếu điều kiện."
}
~~~

Lưu ý: rootCauseNodeIds là string trong JSON contract dù database là BIGINT.

Validation failure được tính là AI call failure và đi vào retry/fallback policy.

# Dashboard query semantics

## 74. Quy tắc tính aggregate

- averageMastery: trung bình weighted theo exam_importance của Topic active.
- currentPredictedScore: 10 × averageMastery / 100.
- highRisk: riskScore >= query riskThreshold, mặc định 70.
- weak Topic: class average mastery < 60.
- assignmentCompletionRate: Completed targets / total published targets × 100.
- Student chưa có Knowledge Twin được tính Mastery 0, không bị loại khỏi mẫu.
- Dashboard response phải kèm generatedAt.
- Query phải tenant-scoped trước khi group/aggregate.

# Platform Administration

## 75. GET /platform/centers

Quyền: PlatformAdmin (thuộc Root Tenant PLATFORM `00000000-0000-0000-0000-000000000001`, có quyền `platform.centers.read`).

Truy vấn liên tenant có chủ đích (`IgnoreQueryFilters`), loại trừ Root Tenant `PLATFORM`.

Khi hệ thống có 0 trung tâm thường: Trả về HTTP 200 OK với danh sách rỗng (`items: []`, `totalCount: 0`).

Response 200:

~~~json
{
  "data": {
    "items": [
      {
        "centerId": "2ed34b81-0b0d-457c-888d-6a78f50a33d2",
        "centerCode": "CENTER_A",
        "centerName": "Trung tâm Ôn thi Đại học A",
        "status": "Active",
        "timezone": "Asia/Bangkok",
        "createdAt": "2026-07-15T08:00:00Z",
        "rowVersion": "1",
        "initialManagerUserId": "baf68743-a272-4983-a9e2-41663734a7c2",
        "initialManagerUsername": "manager_a",
        "initialManagerDisplayName": "Nguyễn Văn Quản",
        "initialManagerUserRowVersion": "1"
      }
    ],
    "totalCount": 1
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-12T20:30:00Z"
  }
}
~~~

Ghi chú trường `initialManagerUserRowVersion`: Là string token kiểm soát tương tranh lạc quan (OCC) của bản ghi `users.row_version` đại diện cho người quản lý ban đầu (nullable khi trung tâm chưa có quản lý). Client sử dụng trường này làm `expectedUserRowVersion` khi gọi thao tác đặt lại mật khẩu quản lý.

## 76. POST /platform/centers

Quyền: PlatformAdmin (thuộc Root Tenant PLATFORM, có quyền `platform.centers.manage`).

Thực hiện trong một database transaction:
1. Tạo thực thể `Center` mới.
2. Tạo người dùng `User` (`CenterManager`) ban đầu.
3. Cấp phát các role mặc định (`CenterManager`, `Teacher`, `Student`) cho Center mới.
4. Gán vai trò `CenterManager` cho người dùng quản trị ban đầu.
5. Ghi audit log theo Platform Audit Invariant: `center_id = PLATFORM`, `target_user_id = null` (bảo toàn composite tenant FK), `target_id = centerId`, metadata redacted, tuyệt đối không log mật khẩu.

Request (khớp domain model hiện hành):

~~~json
{
  "centerCode": "CENTER_C",
  "centerName": "Trung tâm Giáo dục C",
  "timezone": "Asia/Bangkok",
  "initialManagerUsername": "manager_c",
  "initialManagerDisplayName": "Lê Quản Trị",
  "initialManagerPassword": "InitialSecurePassword123!"
}
~~~

Response 201:

~~~json
{
  "data": {
    "centerId": "3cb56a92-1c1e-458d-999e-7b89f61b44e3",
    "centerCode": "CENTER_C",
    "centerName": "Trung tâm Giáo dục C",
    "status": "Active",
    "timezone": "Asia/Bangkok",
    "initialManagerUserId": "4dc67ba3-2d2f-469e-aaaa-8c90a72c55f4",
    "initialManagerUsername": "manager_c",
    "initialManagerDisplayName": "Lê Quản Trị",
    "initialManagerUserRowVersion": "1",
    "createdAt": "2026-09-12T20:30:00Z",
    "rowVersion": "1"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-12T20:30:00Z"
  }
}
~~~

Ghi chú trường `initialManagerUserRowVersion`: Là string token OCC của bản ghi `users.row_version` cho tài khoản quản lý vừa được khởi tạo đồng thời trong giao dịch.

## 77. PATCH /platform/centers/{id}/status

Quyền: PlatformAdmin (có quyền `platform.centers.manage`).

Bảo vệ đối tượng (Target Protection): Cấm tuyệt đối thao tác đột biến trên Root Tenant `PLATFORM` hoặc `CenterId == 00000000-0000-0000-0000-000000000001` (`ErrorCodes.ForbiddenResource` / HTTP 403).

Optimistic Concurrency Control (OCC): Bắt buộc gửi `rowVersion`. Mismatch trả về HTTP 409 `CONCURRENCY_CONFLICT`.

Request:

~~~json
{
  "status": "Suspended",
  "rowVersion": "1"
}
~~~

Response 200: Center DTO sau cập nhật (kèm `rowVersion` mới tăng thêm 1).

## 78. POST /platform/centers/{centerId}/managers/{managerUserId}/reset-password

Quyền: PlatformAdmin (có quyền `platform.managers.manage`).

Thực hiện:
1. Xác thực `expectedUserRowVersion` khớp `users.row_version` hiện hành của tài khoản quản lý (OCC).
2. Đặt lại mật khẩu tài khoản quản lý trung tâm (cập nhật hash mật khẩu mới).
3. Tăng `users.row_version` của tài khoản quản lý.
4. Tăng `users.auth_version` làm mất hiệu lực toàn bộ JWT Access Tokens cũ của user.
5. Đánh dấu `revoked_at` trên toàn bộ Refresh Tokens còn hiệu lực của user.
6. Ghi audit log theo Platform Audit Invariant: `center_id = PLATFORM`, `target_user_id = null` (bảo toàn composite tenant FK), `target_id = "{centerId}:{managerUserId}"`, metadata redacted, tuyệt đối không log mật khẩu.

Request:

~~~json
{
  "newPassword": "NewGeneratedSecurePassword123!",
  "expectedUserRowVersion": "1"
}
~~~

Response 200:

~~~json
{
  "data": {
    "centerId": "3cb56a92-1c1e-458d-999e-7b89f61b44e3",
    "managerUserId": "4dc67ba3-2d2f-469e-aaaa-8c90a72c55f4",
    "newUserRowVersion": "2",
    "resetAtUtc": "2026-09-12T20:30:00Z",
    "success": true
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-12T20:30:00Z"
  }
}
~~~

## 81. GET /platform/centers/{centerId}/managers

Quyền: PlatformAdmin (có quyền `platform.managers.manage` hoặc `platform.centers.read`).

Truy vấn danh sách người quản lý của một trung tâm cụ thể.

Query parameters:
- `status`: Lọc theo trạng thái (`Active`, `Locked`, `Disabled`), tùy chọn.
- `search`: Tìm kiếm theo username hoặc displayName.
- `page`: Trang (mặc định 1).
- `pageSize`: Số bản ghi mỗi trang (mặc định 20).

Response 200:

~~~json
{
  "data": {
    "items": [
      {
        "userId": "4dc67ba3-2d2f-469e-aaaa-8c90a72c55f4",
        "username": "manager_c",
        "displayName": "Lê Quản Trị",
        "status": "Active",
        "isPrimary": true,
        "createdAt": "2026-09-12T20:30:00Z",
        "rowVersion": "1",
        "authVersion": 1
      }
    ],
    "totalCount": 1,
    "primaryManagerUserId": "4dc67ba3-2d2f-469e-aaaa-8c90a72c55f4"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-13T20:30:00Z"
  }
}
~~~

## 82. POST /platform/centers/{centerId}/managers

Quyền: PlatformAdmin (có quyền `platform.managers.manage`).

Tạo tài khoản người quản lý bổ sung cho trung tâm.

Quy tắc:
- `centerId` phải là center thường tồn tại và hợp lệ (không phải `PLATFORM`).
- Mật khẩu tuân thủ password policy (tối thiểu 8 ký tự, chữ hoa, chữ thường, số, ký tự đặc biệt).
- Kiểm tra OCC trên thực thể Center với `expectedCenterRowVersion`.
- Gán tài khoản với `accountType = CenterManager` và gán vai trò `CenterManager`.
- Ghi audit log theo Platform Audit Invariant.

Request:

~~~json
{
  "username": "manager_c_secondary",
  "displayName": "Trần Phó Quản Trị",
  "password": "SecurePassword123!",
  "expectedCenterRowVersion": "1",
  "reason": "Bổ sung người quản lý phụ trách cơ sở 2"
}
~~~

Response 201:

~~~json
{
  "data": {
    "userId": "5ea78cb4-3e3a-47af-bbbb-9d01b83d66a5",
    "centerId": "3cb56a92-1c1e-458d-999e-7b89f61b44e3",
    "username": "manager_c_secondary",
    "displayName": "Trần Phó Quản Trị",
    "status": "Active",
    "isPrimary": false,
    "createdAt": "2026-09-13T20:30:00Z",
    "rowVersion": "1",
    "centerRowVersion": "2"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-13T20:30:00Z"
  }
}
~~~

## 83. PATCH /platform/centers/{centerId}/managers/{userId}/status

Quyền: PlatformAdmin (có quyền `platform.managers.manage`).

Cập nhật trạng thái hoạt động của quản lý trung tâm (`Active`, `Locked`, `Disabled`).

Bảo vệ:
- Không cho phép disable hoặc lock Primary Manager hiện hành khi chưa chuyển primary sang manager khác (HTTP 409 `PRIMARY_MANAGER_CANNOT_BE_DISABLED`).
- Không cho phép disable hoặc lock manager Active cuối cùng của trung tâm đang Active (HTTP 409 `LAST_ACTIVE_MANAGER_REQUIRED`).
- Khi chuyển sang `Locked` hoặc `Disabled`: tăng `auth_version` của user và thu hồi toàn bộ refresh token còn hạn.
- Kiểm tra OCC trên `users.row_version` với `expectedUserRowVersion`.

Request:

~~~json
{
  "status": "Disabled",
  "expectedUserRowVersion": "1",
  "reason": "Nhân sự đã thôi việc"
}
~~~

Response 200:

~~~json
{
  "data": {
    "userId": "5ea78cb4-3e3a-47af-bbbb-9d01b83d66a5",
    "centerId": "3cb56a92-1c1e-458d-999e-7b89f61b44e3",
    "status": "Disabled",
    "isPrimary": false,
    "rowVersion": "2",
    "updatedAtUtc": "2026-09-13T20:30:00Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-13T20:30:00Z"
  }
}
~~~

## 84. POST /platform/centers/{centerId}/managers/{userId}/make-primary

Quyền: PlatformAdmin (có quyền `platform.managers.manage`).

Chỉ định một CenterManager làm người quản lý chính (`primary_manager_user_id`) của trung tâm.

Quy tắc:
- Target manager phải thuộc đúng `centerId`, có `accountType = CenterManager` và trạng thái hiện tại là `Active`.
- Nếu `disablePreviousPrimary = true`, thực hiện vô hiệu hóa tài khoản Primary Manager cũ và thu hồi phiên của họ trong cùng một database transaction.
- Yêu cầu OCC `expectedCenterRowVersion` và `expectedManagerUserRowVersion`. Nếu có `disablePreviousPrimary = true`, yêu cầu cả `expectedPreviousPrimaryUserRowVersion`.

Request:

~~~json
{
  "expectedCenterRowVersion": "2",
  "expectedManagerUserRowVersion": "1",
  "disablePreviousPrimary": true,
  "expectedPreviousPrimaryUserRowVersion": "1",
  "reason": "Bàn giao quyền quản lý chính cơ sở"
}
~~~

Response 200:

~~~json
{
  "data": {
    "centerId": "3cb56a92-1c1e-458d-999e-7b89f61b44e3",
    "primaryManagerUserId": "5ea78cb4-3e3a-47af-bbbb-9d01b83d66a5",
    "newCenterRowVersion": "3",
    "previousPrimaryDisabled": true,
    "updatedAtUtc": "2026-09-13T20:30:00Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-13T20:30:00Z"
  }
}
~~~

## 85. PATCH /platform/centers/{centerId}

Quyền: PlatformAdmin (có quyền `platform.centers.manage`).

Cập nhật metadata vận hành của trung tâm.

Cho phép sửa:
- `centerName` (string, độ dài 3-200)
- `timezone` (string, valid IANA timezone như "Asia/Bangkok", "Asia/Ho_Chi_Minh")

Cấm sửa:
- `centerId`, `centerCode`, `createdAt`.

Bắt buộc gửi `expectedRowVersion` (OCC) và `reason`.

Request:

~~~json
{
  "centerName": "Trung tâm Giáo dục C - Cơ sở Đống Đa",
  "timezone": "Asia/Ho_Chi_Minh",
  "expectedRowVersion": "3",
  "reason": "Cập nhật tên thương hiệu chính thức"
}
~~~

Response 200 (bao gồm metadata và safe aggregates):

~~~json
{
  "data": {
    "centerId": "3cb56a92-1c1e-458d-999e-7b89f61b44e3",
    "centerCode": "CENTER_C",
    "centerName": "Trung tâm Giáo dục C - Cơ sở Đống Đa",
    "status": "Active",
    "timezone": "Asia/Ho_Chi_Minh",
    "createdAt": "2026-09-12T20:30:00Z",
    "rowVersion": "4",
    "primaryManagerUserId": "5ea78cb4-3e3a-47af-bbbb-9d01b83d66a5",
    "primaryManagerDisplayName": "Trần Phó Quản Trị",
    "activeStudentCount": 120,
    "activeTeacherCount": 8,
    "classCount": 6,
    "activeManagerCount": 2,
    "hasActivePrimaryManager": true
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-13T20:30:00Z"
  }
}
~~~

## 86. GET /platform/audit-logs và GET /platform/audit-logs/{id}

Quyền: PlatformAdmin (có quyền `platform.audit.read`, `isSensitive = true`, `isDelegable = false`).

Truy vấn nhật ký kiểm toán quản trị nền tảng cross-tenant.

Query parameters:
- `page`: Trang (mặc định 1).
- `pageSize`: Số bản ghi mỗi trang (mặc định 20, tối đa 100).
- `actionType`: Loại hành động (ví dụ: `CENTER_CREATED`, `CENTER_METADATA_UPDATED`, `CENTER_STATUS_CHANGED`, `CENTER_MANAGER_CREATED`, `CENTER_MANAGER_STATUS_UPDATED`, `CENTER_PRIMARY_MANAGER_CHANGED`, `CENTER_MANAGER_PASSWORD_RESET`).
- `targetType`: Loại tài nguyên (`Center`, `User`).
- `targetId`: Định danh tài nguyên.
- `targetCenterId`: Lọc theo trung tâm đích bị tác động.
- `actorUserId`: Lọc theo người thực hiện.
- `traceId`: Lọc theo W3C Trace ID.
- `fromUtc`, `toUtc`: Khoảng thời gian.
- `search`: Tìm kiếm văn bản trong reason hoặc targetId.

Response 200 danh sách:

~~~json
{
  "data": {
    "items": [
      {
        "auditId": "1001",
        "centerId": "00000000-0000-0000-0000-000000000001",
        "targetCenterId": "3cb56a92-1c1e-458d-999e-7b89f61b44e3",
        "targetCenterCode": "CENTER_C",
        "actorUserId": "00000000-0000-0000-0000-000000000002",
        "actorUsername": "platform_admin",
        "actionType": "CENTER_STATUS_CHANGED",
        "targetType": "Center",
        "targetId": "3cb56a92-1c1e-458d-999e-7b89f61b44e3",
        "beforeData": { "status": "Active" },
        "afterData": { "status": "Suspended" },
        "reason": "Tạm dừng theo yêu cầu thanh tra",
        "traceId": "00-abcd-1234-01",
        "createdAt": "2026-09-13T20:30:00Z"
      }
    ],
    "totalCount": 1,
    "page": 1,
    "pageSize": 20
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-13T20:30:00Z"
  }
}
~~~

Quy tắc bảo mật:
- Toàn bộ `beforeData` và `afterData` phải được ánh xạ qua DTO allow-list nghiêm ngặt tại server, tuyệt đối không trả mật khẩu, token, secret, Authorization header hoặc dữ liệu học tập.
- `GET /platform/audit-logs/{id}` trả chi tiết bản ghi đơn lẻ, trả 404 nếu không tìm thấy.

## 87. POST /platform/me/change-password

Quyền: PlatformAdmin (thuộc Root Tenant PLATFORM, có quyền `platform.account.manage_own`).

Đổi mật khẩu cho chính tài khoản PlatformAdmin đang đăng nhập.

Thực hiện:
- Xác thực `currentPassword` khớp với mật khẩu hiện hành.
- Áp dụng Password Policy cho `newPassword`.
- Cập nhật password hash.
- Tăng `auth_version` của tài khoản PlatformAdmin.
- Thu hồi (revoke) toàn bộ Refresh Tokens còn hạn của tài khoản.
- Ghi audit log redacted tại Root Tenant `PLATFORM`.

Request:

~~~json
{
  "currentPassword": "OldAdminPassword123!",
  "newPassword": "NewSuperSecureAdminPassword456!",
  "expectedRowVersion": "1"
}
~~~

Response 200:

~~~json
{
  "data": {
    "success": true,
    "newRowVersion": "2",
    "updatedAtUtc": "2026-09-13T20:30:00Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-13T20:30:00Z"
  }
}
~~~

## Tự quản lý bảo mật tài khoản trung tâm

Các tài khoản Student, Teacher, CenterManager đã đăng nhập sử dụng:

- `GET /account/me/security`: hồ sơ và số phiên còn hiệu lực của chính tài khoản.
- `POST /account/me/change-password`: `{ currentPassword, newPassword, confirmPassword }`; mật khẩu mới tối thiểu 12 ký tự, khác mật khẩu cũ và phải khớp xác nhận.
- `POST /account/me/revoke-sessions`: `{ reason? }`; thu hồi toàn bộ phiên, gồm phiên hiện tại, và tăng AuthVersion.

Không nhận userId/centerId đích từ client; lấy trực tiếp từ tenant đã xác thực, đối chiếu vai trò và giới hạn truy vấn theo cả user lẫn center. Tài khoản platform bị từ chối ở các endpoint này và tiếp tục dùng `/platform/me/*` với policy riêng. Thành công trả `{ data: ... }`. Thay mật khẩu hoặc thu hồi phiên yêu cầu đăng nhập lại. Sai mật khẩu hiện tại là lỗi 400 trong self-service, không kích hoạt cơ chế làm mới token của client. Hai POST có giới hạn 5 lần/phút theo user và route. Audit không ghi mật khẩu hoặc hash.

Feedback bài làm có thêm `studentSubmission.skipped` để phân biệt câu bỏ qua với lỗi dịch vụ AI. Giáo viên xác nhận/điều chỉnh điểm của câu bỏ qua không tạo bằng chứng năng lực; trọng số luôn bằng 0 và câu này bị loại khỏi hiệu chỉnh mức tự tin.

## 88. POST /platform/me/revoke-sessions và GET /platform/me/security

Quyền: PlatformAdmin (thuộc Root Tenant PLATFORM, có quyền `platform.account.manage_own`).

### POST /platform/me/revoke-sessions

Thu hồi toàn bộ phiên đăng nhập của chính tài khoản PlatformAdmin.

Thực hiện:
- Tăng `auth_version` của tài khoản.
- Thu hồi (revoke) toàn bộ active Refresh Tokens của tài khoản.
- Buộc client logout sau phản hồi thành công.

Response 200:

~~~json
{
  "data": {
    "revokedSessionsCount": 3,
    "newAuthVersion": 4,
    "success": true
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-13T20:30:00Z"
  }
}
~~~

### GET /platform/me/security

Truy vấn thông tin trạng thái an toàn của tài khoản PlatformAdmin hiện tại.

Response 200:

~~~json
{
  "data": {
    "userId": "00000000-0000-0000-0000-000000000002",
    "username": "platform_admin",
    "displayName": "Quản Trị Viên Nền Tảng",
    "accountType": "PlatformAdmin",
    "activeSessionCount": 1,
    "authVersion": "4",
    "rowVersion": "2",
    "lastLoginAtUtc": "2026-09-13T19:00:00Z"
  },
  "meta": {
    "traceId": "00-abcd-1234-01",
    "timestamp": "2026-09-13T20:30:00Z"
  }
}
~~~

# Versioning và change policy

## 89. Breaking change

Các thay đổi sau là breaking:

- Đổi tên/xóa field.
- Đổi type field.
- Đổi enum value.
- Đổi status code thành công/lỗi.
- Đổi authorization.
- Đổi semantic của công thức.
- Đưa field nhạy cảm vào Student-facing DTO.

Breaking change cần Change Proposal và cập nhật file này trước source code.

Thêm optional field có thể là non-breaking nhưng vẫn phải cập nhật contract và frontend owner xác nhận.

## 90. Contract acceptance checklist

- [ ] Tất cả endpoint dùng /api/v1.
- [ ] Không request nào nhận centerId trong body hoặc query ngoài route parameter định tuyến platform.
- [ ] BIGINT ID trả dạng string.
- [ ] Student DTO không lộ đáp án/lời giải trước khi submit.
- [ ] 202 Attempt có pollUrl.
- [ ] Polling dừng bằng terminal=true.
- [ ] Fallback vẫn trả feedback contract hợp lệ.
- [ ] Teacher Override có overrideVersion và replay result.
- [ ] Dashboard aggregate tính cả Student chưa có evidence.
- [ ] Cross-tenant ID trả 404.
- [ ] Problem Details có traceId và errorCode.
- [ ] rowVersion được dùng ở update mutable aggregate dưới dạng string token.
- [ ] API implementation khớp schema và authorization matrix.
- [ ] Endpoint đã cutover kiểm effective permission + tenant + resource scope ở server.
- [ ] Login/me trả authorizationVersion và effective permissions; role legacy chỉ là compatibility field.
- [ ] Role/permission assignment cho Student/Teacher tuân isDelegable + account type; target CenterManager chặn self-elevation, over-grant và last-admin removal.
- [ ] Mọi mutation authorization có audit cùng transaction và làm token cũ mất hiệu lực theo policy.
- [ ] PlatformAdmin chỉ có quyền `platform.*`, không truy cập dữ liệu học thuật (403).
- [ ] Thao tác thay đổi Center/Manager bắt buộc lý do `reason` hợp lệ và audit log redacted.
- [ ] Evidence Gate fields là server-owned, có policyVersion/reasonCodes và fallback không đổi Knowledge Mastery.
- [ ] API target v2 chỉ được đánh dấu IMPLEMENTED sau khi schema migration, backend và frontend tương ứng hoàn tất.

# 91. Role Boundary Security Enforcement & Question Reasoning Specification (POST-R09-ROLE-BOUNDARY-UX)

## 91.1. Center Manager Fail-Closed Boundary & Permission Matrix

Hệ thống thiết lập ranh giới bảo mật nghiêm ngặt giữa Quản lý Trung tâm (Center Manager) và Giáo viên (Teacher):

| Nhóm Tài Nguyên | Endpoint / Quyền | Center Manager | Teacher | Quy tắc Xử lý |
|---|---|:---:|:---:|---|
| **Hành chính & Tổ chức** | `dashboards.center.read`, `organization.*`, `knowledge.subjects.*`, `authorization.*` | **Cho phép (200)** | Bị từ chối (403) | CM quản trị danh mục và tổng quan vận hành |
| **Đồ thị tri thức (DAG)** | `knowledge.nodes.*`, `knowledge.edges.*` | **CẤM (403)** | **Cho phép (200)** | Fail-closed: CM gọi use case trả về `ForbiddenResource` |
| **Giáo trình môn học** | `curriculum.*` | **CẤM (403)** | **Cho phép (200)** | CM không can thiệp cây bài học và chương mục |
| **Ngân hàng câu hỏi** | `questions.*` | **CẤM (403)** | **Cho phép (200)** | Chỉ giáo viên chuyên môn được tạo và duyệt đề |
| **Bài tập & Tiến độ** | `assignments.*` | **CẤM (403)** | **Cho phép (200)** | Giáo viên sở hữu lớp giao bài và theo dõi tiến độ |
| **Chấm bài & Can thiệp AI** | `twin.reasoning.*`, `teacher.reviews.*` | **CẤM (403)** | **Cho phép (200)** | Review Queue và Teacher Override thuộc sư phạm |
| **Dashboard Sư phạm** | `dashboards.teacher.read_scoped` | **CẤM (403)** | **Cho phép (200)** | Tránh rò rỉ dữ liệu lớp phụ trách của giáo viên khác |

## 91.2. Đặc tả Thuộc tính reasoningRequired và Hành vi Nộp bài

- **Mặc định Opt-in:** Trong payload tạo/sửa câu hỏi (`POST /api/v1/questions`, `PUT /api/v1/questions/{id}`), thuộc tính `reasoningRequired` có kiểu `boolean` và mặc định là `false` nếu client không gửi.
- **Hành vi nộp bài của học sinh (`POST /api/v1/learning-attempts`):**
  - Khi `reasoningRequired == false`: Học sinh chỉ cần chọn/nhập đáp án chính xác. Nếu bỏ trống trường `reasoningText` và không đính kèm ảnh nháp, bài làm vẫn được chấm điểm hợp lệ và cập nhật độ thành thạo tri thức (Mastery) mà không bị phạt hay từ chối.
  - Khi `reasoningRequired == true`: Học sinh bắt buộc phải có nội dung giải trình hoặc ảnh nháp để nộp bài.
  - *Tự nguyện giải trình:* Nếu câu hỏi có `reasoningRequired == false` nhưng học sinh chủ động nhập lời giải hoặc đính kèm nháp, hệ thống AI vẫn kích hoạt phân tích đa phương thức để ghi nhận các điểm nhận thức sâu sắc vào Digital Twin.

## 92. Learning Path V4 — corrective contract, 2026-10-16

All routes below use `/api/v1/students/me`, resolved tenant, the authenticated student's profile and current subject/class curriculum. Cross-owner resources return 404; invalid scope returns 403; invalid input 422; conflicting state or revision 409. Access requires `recommendations.student.read_own`; execution mutations additionally require `learning.attempts.submit`.

| Route | Behavior |
|---|---|
| `POST /learning-goals` | Creates a draft goal using real selected node IDs; does not replace the active route. |
| `POST /learning-goals/estimate` | Same body and validation as `POST /learning-goals`, but stores nothing. Returns `LearningGoalEstimateDto` from the same planner as the preview: current/target/achievable score, required minutes and study days, `earliestFeasibleDate`, `suggestedDeadline` and the feasibility verdict for `deadlineDate` (calendar days, `yyyy-MM-dd`). With no deadline (or `clearDeadline`), the server picks the suggested date, re-checks it with the route it produces, and returns it with `deadlineSuggested: true`. Placement requests are rejected. |
| `POST /path-proposals` | Returns real scoped milestones, activity types, duration estimates and availability reasons. |
| `POST /path-proposals/{id}/accept` | Atomic, idempotent acceptance under a student lock. Open V4 runs/pending reviews block replacement. Legacy InProgress runs are abandoned with audit reason and preserved submissions, as disclosed in preview. |
| `GET /learning-paths/capability-map?subjectId=&classId=` | Real node/evidence states; Unknown is distinct from zero mastery. |
| `GET /learning-agenda?subjectId=&classId=&availableMinutes=15` | Accepted route, missions, ongoing runs and feasible next options; no write/backfill. |
| `POST /missions/{id}/start` | Idempotently persists/resumes a real session run, activities and issued items. Returns `MissionRunDto`. |
| `GET /activity-runs/{id}` | Own activity and draft; question activities omit answers/rubric. |
| `PUT /activity-runs/{id}/draft` | `expectedRevision` including zero is checked; conflict cannot overwrite another draft. |
| `POST /activity-runs/{id}/assistance` | Server blocks IndependentCheck/TransferChallenge assistance; guided help comes from actual content. |
| `POST /activity-runs/{id}/submissions` | Question submissions require `clientSubmissionId` and issued `questionId`, use canonical grading/evidence pipeline. Same-payload retries reuse the Attempt; changed-payload retries conflict. Study completion creates no synthetic Attempt. |
| `POST /mission-runs/{id}/evaluate-v4` | Outcomes: ActivityOnlyCompleted, InsufficientEvidence, PendingGrading, PendingTeacherReview, Passed, NeedsSupport. Passed requires at least five distinct valid independent questions and 80% correct, with no pending review. |

Completed exercise sets return two separate 0–10 scores. `overallScore` is the answer-correctness score (`correctQuestions / totalQuestions × 10`, rounded to one decimal), including the selected option for multiple choice. `aiOverallScore` sums the AI's native point proposals across every exercise and divides by the sum of their native maxima, then normalizes to 10. It evaluates both the answer and demonstrated work against authored criteria; required-but-missing reasoning receives zero even for a correct selected option. Blanks, skips and explicit non-answers receive zero. Study examples are excluded. Genuinely unavailable answer grades or AI proposals leave the respective total null, with `unresolvedQuestions` or `aiUnresolvedQuestions`; missing AI proposals never shrink the denominator or become invented zeros. `aiScoredQuestions`, `aiMissingRequiredReasoning` and `aiGradingInProgress` explain coverage and asynchronous work. The result and history show an answer-score card and a combined-AI-score card. Neither uses the average over the subset of explanation-quality analyses. `practiceAccuracy` retains its existing hint weighting and progression policy; the AI proposal does not replace canonical grading or teacher decisions.

Legacy generic adaptive start/next-question cannot execute a V4 mission. Lesson completion does not certify skill mastery; teacher review uses canonical evidence processing before reevaluation. This contract does not assert completion of all 38 original V4 acceptance criteria.

Acceptance conflict: HTTP 409 with `errorCode: LEARNING_PATH_CHANGE_BLOCKED` includes `blockingMissions: [{missionId, runId, title, status, canResume}]`. Status is InProgress, Grading or NeedsReview. Entries are restricted to the authenticated student's center and the proposal subject. `canResume` identifies tasks supported by the mission player. Rejected acceptance preserves the active route, proposal, drafts and submissions. The UI displays the conflict beside the fixed accept action, offers resume/status navigation where supported, and shows an explicit confirmation after successful acceptance and agenda refresh.

### 92.1. Connected practice and recommendations — 2026-10-16

Review/tutor update: agenda adds `latestRunId`. `GET /missions/{missionId}/runs/{sessionRunId}` reads the owned persisted run without starting a new one. Activities include `submittedResponse` and optional cached `aiFeedback`. `POST /activity-runs/{id}/ai-feedback` requires read_own plus attempts.submit; only submitted/completed work is eligible, and independent-check solutions stay blocked until the whole run is submitted. Response distinguishes Generated from Unavailable and carries comment/aiSolution/understanding/correction plus real provider/model/time. Study understanding feedback does not write grades/evidence or certify mastery. Cached output lives in ActivityRun.Feedback as a version-compatible structured value; no migration is required.

Update: recommendation preview auto-creates a draft goal/proposal through the same two POST endpoints, without accepting it. GoalType additionally accepts `Diagnostic`; it uses a real baseline independent check where stock/prerequisites permit. `ProposedMissionDto.difficultyFloor` is optional and persisted in the accepted snapshot; Advanced practice sets 4 and planner/agenda/start enforce the 4–5 question range. Missing hard items disable the task rather than silently substituting easy ones. Manual goal editing remains available after preview.

- Agenda now includes `insights` (30-day answer/assignment/distinct graded question counts, normalized recent score, pending analysis count, per-skill observed correctness, reviewed misconceptions and own recent answer references) even when no route is accepted. `suggestedSkillIds` prefill the editable goal form; observation is separate from independent skill confirmation. Latest answer per question is used for correctness/score, rather than double-counting retries. All-time attempts are not exposed by this summary.
- `recentChanges` explains accepted-route/follow-up decisions. `reviewDueTasks`, mission `availableFrom` and `questionCount` expose actual practice length and recall dates. GET never schedules work.
- Practice start issues up to 5–8 distinct real questions where available, bounded by daily time and question stock. The service reuses missed items and reserves five fresh check questions when a bank has at least ten items. Small banks permit practice with an explicit independent-evidence shortage, rather than blocking all learning or silently issuing duplicate questions.
- Activity DTOs include `stage` and optional `learningFeedback`. Practice submission/read returns persisted canonical preliminary correctness, authored answer/solution, method guidance and next step immediately after submission. Status distinguishes Preliminary, Pending, PendingTeacherReview and Reviewed. Content is not generated from an unverified AI diagnosis. No unpublished rubric is returned.
- IndependentCheck/TransferChallenge feedback is null until all activities in the run have been submitted. Submission idempotency, ownership and issued-item guards apply to feedback reads as well.
- Under the existing evaluator lock/transaction, Passed schedules recall after two days; a completed recall schedules the next one after seven days; NeedsSupport appends targeted practice. Reasoned PathDecision entries make follow-up creation idempotent per source run/outcome. Not-yet-due recall is blocked server-side. Recall practice does not itself certify mastery.

## 93. Adaptive Practice input validation repair — 06/11/2026

Existing route and response DTO remain `POST /api/v1/adaptive-practice/sessions` and `201 AdaptivePracticeSessionDto`.
`GET /api/v1/adaptive-practice/active-session` returns `200` with the owned active session, or `204` with no body when none exists (the existing ASP.NET null-output behavior).
This repair enforces the existing overview's three time-budget choices and the model's percentage scale at the server boundary:

- `subjectId`: nonempty GUID; `topicNodeId`: positive unsigned integer (JSON number or numeric string).
- `practiceMode`: defined AdaptivePracticeMode; JSON enum integers remain rejected by the existing API serializer.
- `timeBudgetMinutes`: exactly 10, 15 or 20, preserving the existing 4–8, 5–12 and 6–15 question limits.
- `customTargetMastery`: optional decimal in 0–100 inclusive; null retains the existing diagnostic/default target calculation.
- Optional `learningPathId` and `learningPathItemId` cannot be empty/zero when supplied.
- Subject and topic must be active, nondeleted, in the current center, and the topic must belong to the requested subject.

Malformed fields return `400 VALIDATION_FAILED` through the existing ProblemDetails boundary. Unavailable subject/topic returns the existing `400 CREATE_SESSION_FAILED` with a generic message, without exposing query/provider details.
Validation runs before the active/paused-session shortcut: a rejected request must not create or resume a session. A valid existing session continues to use the existing resume behavior. Authentication, permission and tenant rules are unchanged.

### 93.1. Existing teacher/student notes permission boundary

All `/teacher-student-notes` GET actions require the existing teacher capability `twin.student.read_scoped` or manager capability `dashboards.center.read`. POST/PUT/DELETE actions require `twin.student.update_scoped` or `organization.students.update`. These are composite policies over the existing catalog; no new permission or role is created. Existing tenant, class/student ownership and author checks remain in BLL. Student and PlatformAdmin accounts cannot read or mutate these teacher/manager notes through these policies.

### 93.2. Adaptive practice topic availability — 21/11/2026

`GET /api/v1/adaptive-practice/proposal` retains `availableTopics` as the curriculum catalogue, including topics with no eligible questions. Each topic adds `availableQuestionCount`, `canPractice` and nullable `unavailableReason`. The latter distinguishes questions held by assignments from missing valid question stock. A blocked explicit custom choice returns its topic identity and top-level `unavailableReason`; it is never silently replaced. A proposal with this reason cannot start a session.

Proposal counts, session limits and next-question selection share question eligibility and assignment protection rules. Any nondeleted draft or published assignment without a deadline, or with a deadline not yet passed, protects its questions. Expired published assignments and explicitly Closed/Archived assignments release questions for students with or without previous evidence. A question shared with any other protected assignment remains blocked. Grade, curriculum, automatic grading and multiple-choice option requirements still apply. Starting a new session with zero eligible questions is rejected before persistence.

Weakness picks the lowest-mastery available topic and explains a weaker unavailable topic when applicable. The mastered boundary matches the profile at 75%; practice above it is described as maintenance and improvement. LearningPath follows its current item or explicitly explains the missing/unavailable item and offers a weakness-based alternative. SpacedReview prioritizes due available topics and labels early review; an unavailable higher-priority topic is explained. CustomTopic exposes the full catalogue and each topic's availability.

Regression checks: `dotnet test tests/EduTwin.BLL.Tests/EduTwin.BLL.Tests.csproj --filter FullyQualifiedName~AdaptivePractice`; frontend `npm test`, `npm run build`, and `npm run test:practice-browser`. The browser check uses isolated local fixtures, covers blocked choices, successful starts, an entirely unavailable catalogue and mobile layout, and never accesses live account data.

### 93.3. Practice goal outcomes — 21/11/2026

Session closure and learning-goal achievement are separate. `GoalAchievedWithEvidence` yields `Achieved`; `RemediationNeeded` yields `RemediationRecommended`. Other endings yield `PartiallyAchieved` only if at least one answer was submitted and ending mastery exceeds starting mastery; otherwise they yield `NotAchieved`. A question or time limit alone never certifies achievement. No new mandatory question quota is introduced.

Teacher log labels are respectively “Đạt mục tiêu”, “Cần bổ trợ”, “Đạt một phần” and “Chưa đạt”; an unknown outcome is “Chưa xác định”. The ending reason is shown independently, including student stop, time budget, question stock exhaustion, expiry and evaluation failure. Existing summaries are normalized using the same policy when read by teacher/student endpoints without rewriting historical answers or mastery.

### 93.4. Received notification search — 22/11/2026

`GET /api/v1/notifications` accepts optional `search` (up to 200 characters). Leading/trailing whitespace is ignored; blank search means no text restriction. Case-insensitive substring matching covers the recipient-visible title OR body before counting/pagination. Search is AND-combined with category, priority, from/until, unread-only and acknowledgement filters, within the caller's own nonhidden deliveries. Retracted/corrected notices match their visible replacement title and lifecycle reason, never the withdrawn original text. Existing permissions and read/update boundaries are unchanged.

The additional filter panel exposes “Tìm thông báo”. Changing filters resets to page 1; typing is debounced, and clearing filters resets the text and other conditions. No-match results are distinguished from an empty inbox. Manual senders select Information/Request and Normal/Important/Urgent; automated events without a message retain System/Normal. Receipt acknowledgement remains a separate option.
