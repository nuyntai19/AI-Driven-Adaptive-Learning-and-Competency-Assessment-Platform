import { permissions as p } from "../auth/permissions.ts";

const pages: Record<string, string> = {
  "tong-quan": p.dashboardsStudentRead, "bai-tap": p.assignmentsRead,
  "lo-trinh-hoc-tap": p.recommendationsStudentReadOwn, "luyen-tap": p.recommendationsStudentReadOwn,
  "ho-so-nang-luc": p.twinStudentReadOwn, "so-tay": p.recommendationsStudentReadOwn,
  "thong-bao": p.notificationsReadOwn, "nhat-ky-hoat-dong": p.activityReadOwn,
};
export function studentCanOpen(path: string, grants: readonly string[]) {
  return grants.includes(pages[path.split("/")[2]]);
}
export function studentHome(grants: readonly string[]) {
  return "/hoc-tap/" + (Object.keys(pages).find(key => grants.includes(pages[key])) ?? "tong-quan");
}
