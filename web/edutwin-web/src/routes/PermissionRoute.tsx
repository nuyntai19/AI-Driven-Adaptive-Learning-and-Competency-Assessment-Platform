import type { ReactNode } from "react";
import { Navigate, Outlet, useLocation } from "react-router-dom";
import { useAuthStore } from "../stores/authStore";
import type { AccountType } from "../types/auth";
import { canAccess } from "../auth/capabilities";

interface PermissionRouteProps {
  allOf?: readonly string[];
  anyOf?: readonly string[];
  accountTypes?: readonly AccountType[];
  children?: ReactNode;
}

export const PermissionRoute = ({
  allOf = [],
  anyOf = [],
  accountTypes,
  children,
}: PermissionRouteProps) => {
  const location = useLocation();
  const user = useAuthStore((state) => state.user);

  if (!canAccess(user, { allOf, anyOf, accountTypes })) {
    if ((user?.accountType === "Teacher" && location.pathname.startsWith("/giao-vien/")) ||
        (user?.accountType === "CenterManager" && location.pathname.startsWith("/quan-ly/"))) {
      return <section role="status" className={user.accountType === "Teacher" ? "th-surface p-6" : "cm-surface p-6"}>
        <h1 className="text-xl font-bold">Bạn chưa được cấp quyền dùng chức năng này</h1>
        <p className="mt-2">{user.permissions.length ? "Chọn mục không có biểu tượng khóa trong thanh điều hướng." : "Tài khoản hiện chưa được cấp quyền nghiệp vụ."} Nếu cần thay đổi quyền, hãy liên hệ người quản lý phân quyền của trung tâm.</p>
      </section>;
    }
    return (
      <Navigate
        to="/khong-co-quyen"
        replace
        state={{ attemptedPath: location.pathname }}
      />
    );
  }

  return children ? <>{children}</> : <Outlet />;
};
