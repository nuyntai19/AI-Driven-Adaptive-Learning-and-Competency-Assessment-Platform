# Quyền theo tác nhân — đối chiếu tĩnh

Đối chiếu ánh xạ tài khoản trong AuthorizationPermissionCatalog với các khai báo Authorize của controller, kể cả quyền thành phần trong CompositePermissionPolicies. Cột frontend tính cả khai báo và mô tả quyền, không chứng minh từng nút đã kiểm tra quyền. Quyền ghi có thể cần quyền đọc riêng để mở trang. Không thay đổi mặc định cấp quyền.

| Tác nhân | Quyền | Controller (tham chiếu policy) | Có mã trong frontend |
|---|---|---|---|
| Học sinh | `activity.history.read_own` | Activity | Có |
| Học sinh | `notifications.inbox.acknowledge_own` | Notifications | Có (notificationHelpers: tiền tố theo tác nhân) |
| Học sinh | `notifications.inbox.reply_own` | Notifications | Có (notificationHelpers: tiền tố theo tác nhân) |
| Học sinh | `notifications.inbox.read_own` | Notifications | Có |
| Học sinh | `notifications.inbox.update_own` | Notifications | Có |
| Học sinh | `learning.attempts.submit` | Assignments, AttemptAttachments, HandwritingTranscription, StudentQuestionBookmarks, Learning, Recommendations | Có |
| Học sinh | `learning.attempts.read_own` | AttemptAttachments, QuestionImages, Learning | Có |
| Học sinh | `twin.student.read_own` | Students | Có |
| Học sinh | `twin.student.update_own` | Students | Có |
| Học sinh | `recommendations.student.read_own` | AdaptivePractice, Learning, Recommendations | Có |
| Học sinh | `recommendations.student.update_own` | AdaptivePractice, Recommendations | Có |
| Học sinh | `dashboards.student.read_own` | Students | Có |
| Học sinh | `organization.students.read` | Classes, Students | Có |
| Học sinh | `knowledge.subjects.read` | Subjects | Có |
| Học sinh | `knowledge.nodes.read` | KnowledgeGraphVersions, KnowledgeGraph, KnowledgeNodes | Có |
| Học sinh | `knowledge.edges.read` | KnowledgeGraph | Có |
| Học sinh | `assignments.assignments.read` | Assignments, Students | Có |
| Giáo viên | `activity.history.read_scoped` | Activity | Có |
| Giáo viên | `notifications.messages.retract_own` | NotificationMessages | Có (notificationHelpers: tiền tố theo tác nhân) |
| Giáo viên | `notifications.inbox.acknowledge_own` | Notifications | Có (notificationHelpers: tiền tố theo tác nhân) |
| Giáo viên | `notifications.inbox.reply_own` | Notifications | Có (notificationHelpers: tiền tố theo tác nhân) |
| Giáo viên | `notifications.messages.send_scoped` | NotificationMessages | Có (notificationHelpers: tiền tố theo tác nhân) |
| Giáo viên | `notifications.messages.read_sent_own` | NotificationMessages | Có (notificationHelpers: tiền tố theo tác nhân) |
| Giáo viên | `notifications.inbox.read_own` | Notifications | Có |
| Giáo viên | `notifications.inbox.update_own` | Notifications | Có |
| Giáo viên | `dashboards.teacher.read_scoped` | Classes, AdaptivePractice | Có |
| Giáo viên | `organization.teachers.read` | Teachers | Có |
| Giáo viên | `organization.students.read` | Classes, Students | Có |
| Giáo viên | `organization.classes.read` | Classes | Có |
| Giáo viên | `knowledge.subjects.read` | Subjects | Có |
| Giáo viên | `knowledge.nodes.read` | KnowledgeGraphVersions, KnowledgeGraph, KnowledgeNodes | Có |
| Giáo viên | `knowledge.edges.read` | KnowledgeGraph | Có |
| Giáo viên | `curriculum.curriculums.read` | Curriculums | Có |
| Giáo viên | `curriculum.curriculums.create` | Curriculums | Có |
| Giáo viên | `curriculum.curriculums.update` | Curriculums | Có |
| Giáo viên | `curriculum.curriculums.publish` | Curriculums | Có |
| Giáo viên | `curriculum.questions.read` | QuestionImages, Questions | Có |
| Giáo viên | `curriculum.questions.create` | QuestionsImportV2, Questions | Có |
| Giáo viên | `curriculum.questions.update` | Questions | Có |
| Giáo viên | `curriculum.questions.publish` | Questions | Có |
| Giáo viên | `curriculum.questions.delete` | Questions | Có |
| Giáo viên | `assignments.assignments.read` | Assignments, Students | Có |
| Giáo viên | `assignments.assignments.create` | Assignments | Có |
| Giáo viên | `assignments.assignments.update` | Assignments | Có |
| Giáo viên | `assignments.assignments.publish` | Assignments | Có |
| Giáo viên | `assignments.assignments.close` | Assignments | Có |
| Giáo viên | `learning.attempts.read_scoped` | AttemptAttachments, QuestionImages, Learning | Có |
| Giáo viên | `twin.student.read_scoped` | Students, TeacherStudentNotes, TeacherReview | Có |
| Giáo viên | `twin.student.update_scoped` | Students, TeacherStudentNotes | Có |
| Giáo viên | `twin.reasoning.review` | TeacherReview | Có |
| Giáo viên | `twin.reasoning.override` | TeacherReview | Có |
| Giáo viên | `knowledge.nodes.create` | KnowledgeGraphVersions, KnowledgeNodes | Có |
| Giáo viên | `knowledge.nodes.update` | KnowledgeGraphVersions, KnowledgeNodes | Có |
| Giáo viên | `knowledge.nodes.delete` | KnowledgeNodes | Có |
| Giáo viên | `knowledge.edges.create` | KnowledgeGraphVersions, KnowledgeEdges | Có |
| Giáo viên | `knowledge.edges.update` | KnowledgeGraphVersions, KnowledgeEdges | Có |
| Giáo viên | `knowledge.edges.delete` | KnowledgeEdges | Có |
| Quản lý trung tâm | `activity.history.read_administrative` | Activity | Có |
| Quản lý trung tâm | `notifications.dispatches.read` | NotificationOperations | Có |
| Quản lý trung tâm | `notifications.dispatches.redrive` | NotificationOperations | Có |
| Quản lý trung tâm | `notifications.messages.retract_own` | NotificationMessages | Có (notificationHelpers: tiền tố theo tác nhân) |
| Quản lý trung tâm | `notifications.inbox.acknowledge_own` | Notifications | Có (notificationHelpers: tiền tố theo tác nhân) |
| Quản lý trung tâm | `notifications.inbox.reply_own` | Notifications | Có (notificationHelpers: tiền tố theo tác nhân) |
| Quản lý trung tâm | `notifications.messages.send_scoped` | NotificationMessages | Có (notificationHelpers: tiền tố theo tác nhân) |
| Quản lý trung tâm | `notifications.messages.read_sent_own` | NotificationMessages | Có (notificationHelpers: tiền tố theo tác nhân) |
| Quản lý trung tâm | `notifications.inbox.read_own` | Notifications | Có |
| Quản lý trung tâm | `notifications.inbox.update_own` | Notifications | Có |
| Quản lý trung tâm | `dashboards.center.read` | AdaptivePractice, Centers, TeacherStudentNotes | Có |
| Quản lý trung tâm | `organization.center.read` | Centers | Có |
| Quản lý trung tâm | `organization.center.update` | Centers | Có |
| Quản lý trung tâm | `organization.teachers.read` | Teachers | Có |
| Quản lý trung tâm | `organization.teachers.create` | Teachers | Có |
| Quản lý trung tâm | `organization.teachers.update` | Teachers | Có |
| Quản lý trung tâm | `organization.teachers.delete` | Teachers | Có |
| Quản lý trung tâm | `organization.teachers.reset_password` | Teachers | Có |
| Quản lý trung tâm | `organization.students.read` | Classes, Students | Có |
| Quản lý trung tâm | `organization.students.create` | Students | Có |
| Quản lý trung tâm | `organization.students.update` | Students, TeacherStudentNotes | Có |
| Quản lý trung tâm | `organization.students.delete` | Students | Có |
| Quản lý trung tâm | `organization.students.reset_password` | Students | Có |
| Quản lý trung tâm | `organization.classes.read` | Classes | Có |
| Quản lý trung tâm | `organization.classes.create` | Classes | Có |
| Quản lý trung tâm | `organization.classes.update` | Classes | Có |
| Quản lý trung tâm | `organization.classes.delete` | Classes | Có |
| Quản lý trung tâm | `organization.classes.manage_members` | Classes | Có |
| Quản lý trung tâm | `knowledge.subjects.read` | Subjects | Có |
| Quản lý trung tâm | `knowledge.subjects.create` | Subjects | Có |
| Quản lý trung tâm | `knowledge.subjects.update` | Subjects | Có |
| Quản lý trung tâm | `knowledge.subjects.delete` | Subjects | Có |
| Quản lý trung tâm | `authorization.permissions.read` | Authorization | Có |
| Quản lý trung tâm | `authorization.roles.read` | Authorization | Có |
| Quản lý trung tâm | `authorization.roles.create` | Authorization | Có |
| Quản lý trung tâm | `authorization.roles.update` | Authorization | Có |
| Quản lý trung tâm | `authorization.roles.archive` | UpdateAuthorizationRoleUseCase (khi lưu trạng thái lưu trữ) | Có |
| Quản lý trung tâm | `authorization.roles.manage_permissions` | Authorization | Có |
| Quản lý trung tâm | `authorization.user_roles.read` | Authorization | Có |
| Quản lý trung tâm | `authorization.user_roles.assign` | Authorization | Có |
| Quản lý trung tâm | `authorization.audit.read` | Authorization | Có |
| Quản trị nền tảng | `platform.operations.read` | PlatformOperations | Có |
| Quản trị nền tảng | `platform.ai_usage.read` | PlatformOperations | Có |
| Quản trị nền tảng | `platform.storage.read` | PlatformOperations | Có |
| Quản trị nền tảng | `platform.notifications.read_dispatches` | NotificationOperations | Có |
| Quản trị nền tảng | `platform.notifications.redrive` | NotificationOperations | Có |
| Quản trị nền tảng | `platform.activity.read` | Activity | Có |
| Quản trị nền tảng | `platform.centers.read` | PlatformCenters | Có |
| Quản trị nền tảng | `platform.centers.manage` | PlatformCenters | Có |
| Quản trị nền tảng | `platform.managers.manage` | PlatformCenters | Có |
| Quản trị nền tảng | `platform.audit.read` | PlatformAudit | Có |
| Quản trị nền tảng | `platform.account.manage_own` | PlatformMe | Có |
| Quản trị nền tảng | `platform.notifications.read_own` | Notifications | Có |
| Quản trị nền tảng | `platform.notifications.update_own` | Notifications | Có |
| Quản trị nền tảng | `platform.notifications.send_scoped` | NotificationMessages | Có (notificationHelpers: tiền tố theo tác nhân) |
| Quản trị nền tảng | `platform.notifications.read_sent_own` | NotificationMessages | Có (notificationHelpers: tiền tố theo tác nhân) |
| Quản trị nền tảng | `platform.notifications.retract_own` | NotificationMessages | Có (notificationHelpers: tiền tố theo tác nhân) |
| Quản trị nền tảng | `platform.notifications.acknowledge_own` | Notifications | Có (notificationHelpers: tiền tố theo tác nhân) |
| Quản trị nền tảng | `platform.notifications.reply_own` | Notifications | Có (notificationHelpers: tiền tố theo tác nhân) |
