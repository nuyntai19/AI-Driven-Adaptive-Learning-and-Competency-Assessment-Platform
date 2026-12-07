import { lazy, Suspense, useEffect } from "react";
import { Routes, Route, Navigate } from "react-router-dom";
import { AuthBootstrap } from "./auth/AuthBootstrap";
import { ProtectedRoute } from "./routes/ProtectedRoute";
import { LoginPage } from "./pages/LoginPage";
import { AdminLoginPage } from "./pages/AdminLoginPage";
import { PermissionRoute } from "./routes/PermissionRoute";
import { permissions, authorizationUiPermissions } from "./auth/permissions";
import { AccessDeniedPage } from "./pages/AccessDeniedPage";
const PlatformLayout = lazy(() => import("./layouts/PlatformLayout").then(module => ({ default: module.PlatformLayout })));
import { RouteChunkBoundary, RouteLoadingFallback } from "./routes/RouteChunkBoundary";
import { useAuthStore } from "./stores/authStore";
import { cleanupExpiredScratchpadDrafts } from "./utils/scratchpadStorage";

const AuthenticatedHomePage = lazy(() => import("./pages/AuthenticatedHomePage").then((module) => ({ default: module.AuthenticatedHomePage })));
const NotificationsPage = lazy(() => import("./pages/NotificationsPage").then((module) => ({ default: module.NotificationsPage })));
const ActivityPage = lazy(() => import("./pages/ActivityPage").then((module) => ({ default: module.ActivityPage })));
const TeacherListPage = lazy(() => import("./pages/TeacherListPage").then((module) => ({ default: module.TeacherListPage })));
const ClassListPage = lazy(() => import("./pages/ClassListPage").then((module) => ({ default: module.ClassListPage })));
const CenterClassReportPage = lazy(() => import("./pages/CenterClassReportPage").then((module) => ({ default: module.CenterClassReportPage })));
const CenterReportsPage = lazy(() => import("./pages/CenterReportsPage").then(module => ({default: module.CenterReportsPage})));
const StudentListPage = lazy(() => import("./pages/StudentListPage").then((module) => ({ default: module.StudentListPage })));
const SubjectListPage = lazy(() => import("./pages/SubjectListPage").then((module) => ({ default: module.SubjectListPage })));
const StudentAssignmentsPage = lazy(() => import("./pages/StudentAssignmentsPage").then((module) => ({ default: module.StudentAssignmentsPage })));
const StudentAssignmentDetailPage = lazy(() => import("./pages/StudentAssignmentDetailPage").then((module) => ({ default: module.StudentAssignmentDetailPage })));
const StudentDashboardPage = lazy(() => import("./pages/StudentDashboardPage").then((module) => ({ default: module.StudentDashboardPage })));
const StudentNotebookPage = lazy(() => import("./pages/StudentNotebookPage").then((module) => ({ default: module.StudentNotebookPage })));
const StudentTwinPage = lazy(() => import("./pages/StudentTwinPage").then((module) => ({ default: module.StudentTwinPage })));
const StudentLearningPathPage = lazy(() => import("./pages/StudentLearningPathPage").then((module) => ({ default: module.StudentLearningPathPage })));
const LearningPlayerPage = lazy(() => import("./pages/LearningPlayerPage").then((module) => ({ default: module.LearningPlayerPage })));
const AdaptivePracticeOverviewPage = lazy(() => import("./pages/AdaptivePracticeOverviewPage").then((module) => ({ default: module.AdaptivePracticeOverviewPage })));
const AdaptivePracticeSessionPage = lazy(() => import("./pages/AdaptivePracticeSessionPage").then((module) => ({ default: module.AdaptivePracticeSessionPage })));
const AdaptivePracticeSummaryPage = lazy(() => import("./pages/AdaptivePracticeSummaryPage").then((module) => ({ default: module.AdaptivePracticeSummaryPage })));
import { StudentLayout } from "./layouts/StudentLayout";

const CenterDashboardPage = lazy(() => import("./pages/CenterDashboardPage").then((module) => ({ default: module.CenterDashboardPage })));
const CenterProfilePage = lazy(() => import("./pages/CenterProfilePage").then((module) => ({ default: module.CenterProfilePage })));
const AuthorizationManagementPage = lazy(() => import("./pages/AuthorizationManagementPage").then((module) => ({ default: module.AuthorizationManagementPage })));
const PlatformCentersPage = lazy(() => import("./pages/PlatformCentersPage").then((module) => ({ default: module.PlatformCentersPage })));
const PlatformAuditLogsPage = lazy(() => import("./pages/PlatformAuditLogsPage").then((module) => ({ default: module.PlatformAuditLogsPage })));
const PlatformJournalPage = lazy(() => import("./pages/PlatformJournalPage").then((module) => ({ default: module.PlatformJournalPage })));
const PlatformOperationsPage = lazy(() => import("./pages/PlatformOperationsPages").then(m => ({default: m.PlatformOperationsPage})));
const PlatformAiUsagePage = lazy(() => import("./pages/PlatformOperationsPages").then(m => ({default: m.PlatformAiUsagePage})));
const PlatformStoragePage = lazy(() => import("./pages/PlatformOperationsPages").then(m => ({default: m.PlatformStoragePage})));
const CenterManagerLayoutBoundary = lazy(() => import("./layouts/CenterManagerLayout").then((module) => ({ default: module.CenterManagerLayoutBoundary })));

// Teacher Workspace & Shared Academic Workspaces
const TeacherLayoutBoundary = lazy(() => import("./layouts/TeacherLayout").then((module) => ({ default: module.TeacherLayoutBoundary })));
const KnowledgeGraphPage = lazy(() => import("./components/academic").then((m) => ({ default: m.KnowledgeGraphWorkspace })));
const CurriculumListPage = lazy(() => import("./components/academic").then((m) => ({ default: m.CurriculumWorkspace })));
const CurriculumEditorPage = lazy(() => import("./components/academic").then((m) => ({ default: m.CurriculumWorkspace })));
const QuestionBankPage = lazy(() => import("./components/academic").then((m) => ({ default: m.QuestionWorkspace })));
const QuestionEditorPage = lazy(() => import("./components/academic").then((m) => ({ default: m.QuestionWorkspace })));
const AssignmentListPage = lazy(() => import("./components/academic").then((m) => ({ default: m.AssignmentWorkspace })));
const AssignmentEditorPage = lazy(() => import("./components/academic").then((m) => ({ default: m.AssignmentWorkspace })));
const AssignmentProgressPage = lazy(() => import("./components/academic").then((m) => ({ default: m.AssignmentWorkspace })));
const ClassProgressWorkspace = lazy(() => import("./components/academic").then((m) => ({ default: m.ClassProgressWorkspace })));
const ReviewQueueWorkspace = lazy(() => import("./components/academic").then((m) => ({ default: m.ReviewQueueWorkspace })));
const TeacherStudentTwinView = lazy(() => import("./pages/teacher/TeacherStudentTwinView").then((module) => ({ default: module.TeacherStudentTwinView })));
const TeacherStudentManagementView = lazy(() => import("./pages/teacher/TeacherStudentManagementView").then((module) => ({ default: module.TeacherStudentManagementView })));

import { resolveAcademicRedirect } from "./routes/academicRoutingHelpers";

function AcademicRedirectRoute({ teacherTarget }: { teacherTarget: string }) {
  const user = useAuthStore((state) => state.user);
  const target = resolveAcademicRedirect(user, teacherTarget);
  return <Navigate to={target} replace />;
}

const FallbackRoute = () => {
  const sessionStatus = useAuthStore((state) => state.sessionStatus);
  if (sessionStatus === "authenticated") {
    return <Navigate to="/" replace />;
  }
  return <Navigate to="/dang-nhap" replace />;
};

const FirstPasswordChange = lazy(() => import("./components/PlatformSecurityModal").then(module => ({ default: module.PlatformSecurityModal })));
const PasswordRecoveryConfirmPage = lazy(() => import("./pages/PasswordRecoveryConfirmPage").then(module => ({ default: module.PasswordRecoveryConfirmPage })));
function App() {
  const mustChange = useAuthStore(s => s.user?.mustChangePassword);
  const clear = useAuthStore(s => s.clearSession);
  useEffect(() => {
    // Expired drafts contain only local vector data, so TTL cleanup is safe before auth bootstraps.
    void cleanupExpiredScratchpadDrafts();
  }, []);

  return (
    <AuthBootstrap>
      <RouteChunkBoundary>
        <Suspense fallback={<RouteLoadingFallback />}>
          {mustChange ? <FirstPasswordChange isOpen onClose={clear} /> : <Routes>
        <Route path="/dang-nhap" element={<LoginPage />} />
        <Route path="/xac-nhan-khoi-phuc" element={<PasswordRecoveryConfirmPage />} />
        <Route path="/admin" element={<AdminLoginPage />} />

        <Route element={<ProtectedRoute />}>
          <Route path="/" element={<AuthenticatedHomePage />} />
          <Route path="/khong-co-quyen" element={<AccessDeniedPage />} />

          {/* Student Portal Experiences */}
          <Route element={<StudentLayout />}>
            <Route element={<PermissionRoute allOf={[permissions.activityReadOwn]} accountTypes={["Student"]} />}>
              <Route path="/hoc-tap/nhat-ky-hoat-dong" element={<ActivityPage />} />
            </Route>
            <Route element={<PermissionRoute allOf={[permissions.notificationsReadOwn]} accountTypes={["Student"]} />}>
              <Route path="/hoc-tap/thong-bao" element={<NotificationsPage />} />
            </Route>
            <Route element={<PermissionRoute allOf={[permissions.dashboardsStudentRead]} />}>
              <Route path="/hoc-tap/tong-quan" element={<StudentDashboardPage />} />
            </Route>
            <Route element={<PermissionRoute allOf={[permissions.recommendationsStudentReadOwn]} />}>
              <Route path="/hoc-tap/lo-trinh-hoc-tap" element={<StudentLearningPathPage />} />
            </Route>
            <Route element={<PermissionRoute allOf={[permissions.recommendationsStudentReadOwn]} accountTypes={["Student"]} />}>
              <Route path="/hoc-tap/so-tay" element={<StudentNotebookPage />} />
            </Route>
            <Route element={<PermissionRoute allOf={[permissions.twinStudentReadOwn]} />}>
              <Route path="/hoc-tap/ho-so-nang-luc" element={<StudentTwinPage />} />
            </Route>
            <Route element={<PermissionRoute allOf={[permissions.assignmentsRead]} accountTypes={["Student"]} />}>
              <Route path="/hoc-tap/bai-tap" element={<StudentAssignmentsPage />} />
              <Route path="/hoc-tap/bai-tap/:id" element={<StudentAssignmentDetailPage />} />
            </Route>
            <Route element={<PermissionRoute allOf={[permissions.recommendationsStudentReadOwn]} />}>
              <Route path="/hoc-tap/luyen-tap" element={<AdaptivePracticeOverviewPage />} />
            </Route>
          </Route>

          {/* Focused Full-Screen Learning & Adaptive Practice Player */}
          <Route element={<PermissionRoute allOf={[permissions.learningAttemptsSubmit]} />}>
            <Route path="/hoc-tap/luyen-tap/phien/:sessionId" element={<AdaptivePracticeSessionPage />} />
            <Route path="/hoc-tap/luyen-tap/phien/:sessionId/tong-ket" element={<AdaptivePracticeSummaryPage />} />
            <Route path="/hoc-tap/luyen-tap/:questionId" element={<LearningPlayerPage />} />
          </Route>

            <Route element={<CenterManagerLayoutBoundary />}>
              <Route element={<PermissionRoute allOf={[permissions.activityReadAdministrative]} accountTypes={["CenterManager"]} />}>
                <Route path="/quan-ly/nhat-ky-hoat-dong" element={<ActivityPage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.notificationsReadOwn]} accountTypes={["CenterManager"]} />}>
                <Route path="/quan-ly/thong-bao" element={<NotificationsPage />} />
              </Route>
              {/* Center Manager Profile & Dashboards */}
              <Route element={<PermissionRoute allOf={[permissions.centerRead]} accountTypes={["CenterManager"]} />}>
                <Route path="/quan-ly/trung-tam" element={<CenterProfilePage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.dashboardsCenterRead]} />}>
                <Route path="/quan-ly/tong-quan-trung-tam" element={<CenterDashboardPage />} />
              </Route>

              {/* Organization Management */}
              <Route element={<PermissionRoute allOf={[permissions.dashboardsCenterRead, permissions.classesRead, permissions.studentsRead]} accountTypes={["CenterManager"]} />}>
                <Route path="/quan-ly/bao-cao" element={<CenterReportsPage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.teachersRead]} />}>
                <Route path="/quan-ly/giao-vien" element={<TeacherListPage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.classesRead]} />}>
                <Route path="/quan-ly/lop-hoc" element={<ClassListPage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.classesRead, permissions.studentsRead]} accountTypes={["CenterManager"]} />}>
                <Route path="/quan-ly/lop-hoc/:classId/tong-quan" element={<CenterClassReportPage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.studentsRead]} />}>
                <Route path="/quan-ly/hoc-sinh" element={<StudentListPage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.subjectsRead]} />}>
                <Route path="/quan-ly/mon-hoc" element={<SubjectListPage />} />
              </Route>

              {/* Security & Authorization Governance */}
              <Route element={<PermissionRoute anyOf={authorizationUiPermissions} accountTypes={["CenterManager"]} />}>
                <Route path="/quan-ly/phan-quyen" element={<AuthorizationManagementPage />} />
              </Route>
            </Route>

              {/* Legacy academic redirects deliberately sit outside the governance boundary. */}
              {/* Locked Academic Endpoints Redirect (Teacher -> /giao-vien/*, CM -> /khong-co-quyen) */}
              <Route path="/quan-ly/tong-quan-lop-hoc" element={<AcademicRedirectRoute teacherTarget="/giao-vien/lop-hoc" />} />
              <Route path="/quan-ly/duyet-bai" element={<AcademicRedirectRoute teacherTarget="/giao-vien/cham-bai" />} />
              <Route path="/quan-ly/hoc-sinh/:studentId/nang-luc" element={<AcademicRedirectRoute teacherTarget="/giao-vien/hoc-sinh" />} />
              <Route path="/kien-thuc/do-thi" element={<AcademicRedirectRoute teacherTarget="/giao-vien/do-thi-tri-thuc" />} />
              <Route path="/quan-ly/do-thi-tri-thuc" element={<AcademicRedirectRoute teacherTarget="/giao-vien/do-thi-tri-thuc" />} />
              <Route path="/quan-ly/giao-trinh" element={<AcademicRedirectRoute teacherTarget="/giao-vien/giao-trinh" />} />
              <Route path="/quan-ly/giao-trinh/tao-moi" element={<AcademicRedirectRoute teacherTarget="/giao-vien/giao-trinh/tao-moi" />} />
              <Route path="/quan-ly/giao-trinh/:id" element={<AcademicRedirectRoute teacherTarget="/giao-vien/giao-trinh" />} />
              <Route path="/quan-ly/cau-hoi" element={<AcademicRedirectRoute teacherTarget="/giao-vien/cau-hoi" />} />
              <Route path="/quan-ly/cau-hoi/tao-moi" element={<AcademicRedirectRoute teacherTarget="/giao-vien/cau-hoi/tao-moi" />} />
              <Route path="/quan-ly/cau-hoi/:id" element={<AcademicRedirectRoute teacherTarget="/giao-vien/cau-hoi" />} />
              <Route path="/quan-ly/bai-tap" element={<AcademicRedirectRoute teacherTarget="/giao-vien/bai-tap" />} />
              <Route path="/quan-ly/bai-tap/tao-moi" element={<AcademicRedirectRoute teacherTarget="/giao-vien/bai-tap/tao-moi" />} />
              <Route path="/quan-ly/bai-tap/:id" element={<AcademicRedirectRoute teacherTarget="/giao-vien/bai-tap" />} />
              <Route path="/quan-ly/bai-tap/:id/tien-do" element={<AcademicRedirectRoute teacherTarget="/giao-vien/bai-tap" />} />

            {/* ================================================================ */}
            {/* TEACHER WORKSPACE ROUTES (/giao-vien/*)                            */}
            {/* Dedicated workspace isolated with permission-based routing        */}
            {/* ================================================================ */}
            <Route element={<TeacherLayoutBoundary />}>
              <Route element={<PermissionRoute allOf={[permissions.activityReadScoped]} accountTypes={["Teacher"]} />}>
                <Route path="/giao-vien/nhat-ky-hoat-dong" element={<ActivityPage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.notificationsReadOwn]} accountTypes={["Teacher"]} />}>
                <Route path="/giao-vien/thong-bao" element={<NotificationsPage />} />
              </Route>
              {/* Dashboard & Class Monitoring */}
              <Route element={<PermissionRoute anyOf={[permissions.dashboardsTeacherRead, permissions.dashboardsCenterRead]} />}>
                <Route path="/giao-vien/lop-hoc" element={<ClassProgressWorkspace actor="teacher" />} />
                <Route path="/giao-vien/lop-hoc/:classId" element={<ClassProgressWorkspace actor="teacher" />} />
              </Route>

              {/* Student roster and academic reports share class and student read scope. */}
              <Route element={<PermissionRoute allOf={[permissions.classesRead, permissions.studentsRead]} />}>
                <Route path="/giao-vien/hoc-sinh" element={<TeacherStudentManagementView />} />
                <Route path="/giao-vien/hoc-sinh/:studentId" element={<TeacherStudentManagementView />} />
                <Route path="/giao-vien/bao-cao" element={<TeacherStudentManagementView key="reports" reports />} />
              </Route>

              {/* Question Bank & Question Authoring */}
              <Route element={<PermissionRoute allOf={[permissions.questionsRead]} />}>
                <Route path="/giao-vien/cau-hoi" element={<QuestionBankPage actor="teacher" mode="bank" />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.questionsCreate]} />}>
                <Route path="/giao-vien/cau-hoi/tao-moi" element={<QuestionEditorPage actor="teacher" mode="editor" />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.questionsRead]} />}>
                <Route path="/giao-vien/cau-hoi/:id" element={<QuestionEditorPage actor="teacher" mode="editor" />} />
              </Route>

              {/* Assignments Management, Targeted Remediation & Progress */}
              <Route element={<PermissionRoute allOf={[permissions.assignmentsRead]} />}>
                <Route path="/giao-vien/bai-tap" element={<AssignmentListPage actor="teacher" mode="list" />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.assignmentsCreate]} />}>
                <Route path="/giao-vien/bai-tap/tao-moi" element={<AssignmentEditorPage actor="teacher" mode="editor" />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.assignmentsRead]} />}>
                <Route path="/giao-vien/bai-tap/:id" element={<AssignmentEditorPage actor="teacher" mode="editor" />} />
                <Route path="/giao-vien/bai-tap/:id/tien-do" element={<AssignmentProgressPage actor="teacher" mode="progress" />} />
              </Route>

              {/* Review Queue (Grading & AI Reasoning Overrides) */}
              <Route element={<PermissionRoute anyOf={[permissions.twinReasoningReview, permissions.teacherReviewsRead]} />}>
                <Route path="/giao-vien/cham-bai" element={<ReviewQueueWorkspace actor="teacher" />} />
              </Route>

              {/* Student Digital Twin */}
              <Route element={<PermissionRoute anyOf={[permissions.twinStudentReadScoped, permissions.dashboardsTeacherRead]} />}>
                <Route path="/giao-vien/hoc-sinh/:studentId/twin" element={<TeacherStudentTwinView />} />
              </Route>

              {/* Curriculum & Syllabus Structuring */}
              <Route element={<PermissionRoute allOf={[permissions.curriculumsRead]} />}>
                <Route path="/giao-vien/giao-trinh" element={<CurriculumListPage actor="teacher" mode="list" />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.curriculumsCreate]} />}>
                <Route path="/giao-vien/giao-trinh/tao-moi" element={<CurriculumEditorPage actor="teacher" mode="editor" />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.curriculumsRead]} />}>
                <Route path="/giao-vien/giao-trinh/:id" element={<CurriculumEditorPage actor="teacher" mode="editor" />} />
              </Route>

              {/* Knowledge Graph Explorer */}
              <Route element={<PermissionRoute allOf={[permissions.subjectsRead]} />}>
                <Route path="/giao-vien/do-thi-tri-thuc" element={<KnowledgeGraphPage actor="teacher" />} />
              </Route>
            </Route>

          {/* Platform Administration */}
          <Route path="/quan-tri-nen-tang" element={<Navigate to="/quan-tri-nen-tang/trung-tam" replace />} />
          <Route element={<PermissionRoute anyOf={[permissions.platformOperationsRead, permissions.platformAiUsageRead, permissions.platformStorageRead, permissions.platformCentersRead, permissions.platformCentersManage, permissions.platformAuditRead, permissions.platformNotificationsReadOwn, permissions.platformActivityRead]} accountTypes={["PlatformAdmin"]} />}>
            <Route element={<PlatformLayout />}>
              <Route element={<PermissionRoute allOf={[permissions.platformOperationsRead]} accountTypes={["PlatformAdmin"]} />}>
                <Route path="/quan-tri-nen-tang/van-hanh" element={<PlatformOperationsPage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.platformAiUsageRead]} accountTypes={["PlatformAdmin"]} />}>
                <Route path="/quan-tri-nen-tang/su-dung-ai" element={<PlatformAiUsagePage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.platformStorageRead]} accountTypes={["PlatformAdmin"]} />}>
                <Route path="/quan-tri-nen-tang/luu-tru" element={<PlatformStoragePage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.platformActivityRead]} accountTypes={["PlatformAdmin"]} />}>
                <Route path="/quan-tri-nen-tang/hoat-dong" element={<Navigate to="/quan-tri-nen-tang/nhat-ky/tong-quan" replace />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.platformNotificationsReadOwn]} accountTypes={["PlatformAdmin"]} />}>
                <Route path="/quan-tri-nen-tang/thong-bao" element={<NotificationsPage />} />
              </Route>
              <Route element={<PermissionRoute anyOf={[permissions.platformCentersRead, permissions.platformCentersManage]} accountTypes={["PlatformAdmin"]} />}>
                <Route path="/quan-tri-nen-tang/trung-tam" element={<PlatformCentersPage />} />
              </Route>
              <Route element={<PermissionRoute allOf={[permissions.platformAuditRead]} accountTypes={["PlatformAdmin"]} />}>
                <Route path="/quan-tri-nen-tang/nhat-ky" element={<Navigate to="/quan-tri-nen-tang/nhat-ky/kiem-toan" replace />} />
              </Route>
              <Route element={<PlatformJournalPage />}>
                <Route element={<PermissionRoute allOf={[permissions.platformActivityRead]} accountTypes={["PlatformAdmin"]} />}>
                  <Route path="/quan-tri-nen-tang/nhat-ky/tong-quan" element={<ActivityPage embedded />} />
                </Route>
                <Route element={<PermissionRoute allOf={[permissions.platformAuditRead]} accountTypes={["PlatformAdmin"]} />}>
                  <Route path="/quan-tri-nen-tang/nhat-ky/kiem-toan" element={<PlatformAuditLogsPage />} />
                </Route>
              </Route>
            </Route>
          </Route>
        </Route>

        <Route path="*" element={<FallbackRoute />} />
          </Routes>}
        </Suspense>
      </RouteChunkBoundary>
    </AuthBootstrap>
  );
}

export default App;
