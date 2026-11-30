import { permissions } from "../auth/permissions.ts";

interface TeacherNavigationItem {
  label: string;
  to: string;
  permissions: readonly string[];
  permissionMode?: "all" | "any";
  match: (pathname: string) => boolean;
  locked?: boolean;
}

export interface TeacherNavigationGroup {
  label: string;
  items: TeacherNavigationItem[];
}

const startsWith = (prefix: string) => (pathname: string) => pathname.startsWith(prefix);

export const teacherNavigationGroups: TeacherNavigationGroup[] = [
  { label: "Thông tin", items: [
    { label: "Thông báo", to: "/giao-vien/thong-bao", permissions: [permissions.notificationsReadOwn], match: startsWith("/giao-vien/thong-bao") },
    { label: "Nhật ký hoạt động", to: "/giao-vien/nhat-ky-hoat-dong", permissions: [permissions.activityReadScoped], match: startsWith("/giao-vien/nhat-ky-hoat-dong") },
  ] },
  {
    label: "Giảng dạy & Lớp học",
    items: [
      {
        label: "Lớp học phụ trách",
        to: "/giao-vien/lop-hoc",
        permissions: [permissions.dashboardsTeacherRead, permissions.dashboardsCenterRead],
        permissionMode: "any",
        match: (pathname) => pathname === "/giao-vien/lop-hoc" || /^\/giao-vien\/lop-hoc\/[^/]+/.test(pathname),
      },
      {
        label: "Quản lý học sinh",
        to: "/giao-vien/hoc-sinh",
        permissions: [permissions.classesRead, permissions.studentsRead],
        match: (pathname) => pathname === "/giao-vien/hoc-sinh" || /^\/giao-vien\/hoc-sinh\/[^/]+/.test(pathname),
      },
      { label: "Thống kê và báo cáo", to: "/giao-vien/bao-cao",
        permissions: [permissions.classesRead, permissions.studentsRead], match: startsWith("/giao-vien/bao-cao") },
    ],
  },
  {
    label: "Học thuật & Đề thi",
    items: [
      {
        label: "Ngân hàng câu hỏi",
        to: "/giao-vien/cau-hoi",
        permissions: [permissions.questionsRead],
        match: startsWith("/giao-vien/cau-hoi"),
      },
      {
        label: "Giáo trình môn học",
        to: "/giao-vien/giao-trinh",
        permissions: [permissions.curriculumsRead],
        match: startsWith("/giao-vien/giao-trinh"),
      },
      {
        label: "Đồ thị tri thức",
        to: "/giao-vien/do-thi-tri-thuc",
        permissions: [permissions.subjectsRead],
        match: startsWith("/giao-vien/do-thi-tri-thuc"),
      },
    ],
  },
  {
    label: "Đánh giá & Chấm bài",
    items: [
      {
        label: "Danh sách bài tập",
        to: "/giao-vien/bai-tap",
        permissions: [permissions.assignmentsRead],
        match: startsWith("/giao-vien/bai-tap"),
      },
      {
        label: "Hàng đợi chấm bài",
        to: "/giao-vien/cham-bai",
        permissions: [permissions.teacherReviewsRead, permissions.twinReasoningReview],
        permissionMode: "any",
        match: startsWith("/giao-vien/cham-bai"),
      },
    ],
  },
];
export function teacherCanOpen(item: TeacherNavigationItem, grants: readonly string[]) {
  return item.permissionMode === "any"
    ? item.permissions.some(p => grants.includes(p))
    : item.permissions.every(p => grants.includes(p));
}

export function teacherHome(grants: readonly string[]) {
  const items = teacherNavigationGroups.flatMap(group => group.items);
  const preferred = items.find(item => item.to === "/giao-vien/lop-hoc")!;
  return (teacherCanOpen(preferred, grants) ? preferred : items.find(item => teacherCanOpen(item, grants)))?.to ?? preferred.to;
}
