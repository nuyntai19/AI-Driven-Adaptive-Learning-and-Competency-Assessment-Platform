import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";

const source = (path: string) => readFileSync(new URL(`../src/${path}`, import.meta.url), "utf8");

test("class cache keys include the entire request, including gradeLevel", () => {
  const code = source("pages/ClassListPage.tsx");
  assert.match(code, /gradeLevel: gradeLevel !==/);
  assert.equal((code.match(/queryKey: \["classes", queryParams\]/g) ?? []).length, 2);
});

test("all center manager portal overlays subscribe to the active theme", () => {
  const code = source("components/centerManager/CenterManagerOverlays.tsx");
  assert.equal((code.match(/const \{ theme \} = useThemeMode\(\)/g) ?? []).length, 3);
  assert.equal((code.match(/data-theme=\{theme\}/g) ?? []).length, 3);
});

test("dashboard does not claim unmeasured health or coverage", () => {
  const code = source("pages/CenterDashboardPage.tsx");
  assert.doesNotMatch(code, /100% hoạt động|Đã kết nối Digital Twin|AI đang hoạt động tối ưu|Đồng bộ thời gian thực/);
  assert.match(code, /Bấm làm mới để cập nhật/);
});

test("both notification detail views reveal and focus their panel", () => {
  const code = source("pages/NotificationsPage.tsx");
  assert.match(code, /useRevealNotificationDetail\(id, "Chi tiết thông báo"\)/);
  assert.match(code, /useRevealNotificationDetail\(selected, "Chi tiết đã gửi"\)/);
  assert.match(code, /panel.focus\(\{ preventScroll: true \}\)/);
  assert.match(code, /panel.scrollIntoView/);
});

test("authorization audit does not label a localized time as UTC", () => {
  const code = source("pages/AuthorizationManagementPage.tsx");
  assert.doesNotMatch(code, /toLocaleString\("vi-VN"\)\} UTC/);
  assert.match(code, /giờ địa phương/);
});
