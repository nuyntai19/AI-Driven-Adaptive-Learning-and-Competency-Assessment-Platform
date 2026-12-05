import { permissions, authorizationUiPermissions } from "../auth/permissions.ts";
interface NavigationItem {
  locked?: boolean;
  label: string;
  to: string;
  permissions: readonly string[];
  permissionMode?: "all" | "any";
  match: (pathname: string) => boolean;
}

export interface NavigationGroup {
  label: string;
  items: NavigationItem[];
}

const startsWith = (prefix: string) => (pathname: string) => pathname.startsWith(prefix);

export const navigationGroups: NavigationGroup[] = [
  { label: "Thông tin", items: [
    { label: "Thông báo", to: "/quan-ly/thong-bao", permissions: [permissions.notificationsReadOwn], match: startsWith("/quan-ly/thong-bao") },
    { label: "Nhật ký hoạt động", to: "/quan-ly/nhat-ky-hoat-dong", permissions: [permissions.activityReadAdministrative], match: startsWith("/quan-ly/nhat-ky-hoat-dong") },
  ] },
  {
    label: "Tổng quan",
    items: [
      { label: "Tổng quan trung tâm", to: "/quan-ly/tong-quan-trung-tam", permissions: [permissions.dashboardsCenterRead], match: startsWith("/quan-ly/tong-quan-trung-tam") },
      { label: "Thống kê & Báo cáo", to: "/quan-ly/bao-cao", permissions: [permissions.dashboardsCenterRead, permissions.classesRead, permissions.studentsRead], match: startsWith("/quan-ly/bao-cao") },
      { label: "Hồ sơ trung tâm", to: "/quan-ly/trung-tam", permissions: [permissions.centerRead], match: startsWith("/quan-ly/trung-tam") },
    ],
  },
  {
    label: "Tổ chức",
    items: [
      { label: "Giáo viên", to: "/quan-ly/giao-vien", permissions: [permissions.teachersRead], match: startsWith("/quan-ly/giao-vien") },
      { label: "Học sinh", to: "/quan-ly/hoc-sinh", permissions: [permissions.studentsRead], match: startsWith("/quan-ly/hoc-sinh") },
      { label: "Lớp học", to: "/quan-ly/lop-hoc", permissions: [permissions.classesRead], match: startsWith("/quan-ly/lop-hoc") },
      { label: "Môn học", to: "/quan-ly/mon-hoc", permissions: [permissions.subjectsRead], match: startsWith("/quan-ly/mon-hoc") },
    ],
  },
  {
    label: "Quản trị & bảo mật",
    items: [
      { label: "Vai trò & phân quyền", to: "/quan-ly/phan-quyen", permissions: authorizationUiPermissions, permissionMode: "any", match: startsWith("/quan-ly/phan-quyen") },
    ],
  },
];
export function centerCanOpen(item: NavigationItem, grants: readonly string[]) {
  return item.permissionMode === "any" ? item.permissions.some(p => grants.includes(p)) : item.permissions.every(p => grants.includes(p));
}
export function centerHome(grants: readonly string[]) {
  const dashboard = "/quan-ly/tong-quan-trung-tam";
  if (grants.includes(permissions.dashboardsCenterRead)) return dashboard;
  return navigationGroups.flatMap(g => g.items).find(item => centerCanOpen(item, grants))?.to ?? dashboard;
}
