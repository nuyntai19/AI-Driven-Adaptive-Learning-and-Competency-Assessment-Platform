import assert from "node:assert/strict";
import test from "node:test";
import { permissions as p } from "../src/auth/permissions.ts";
import { teacherHome, teacherNavigationGroups, teacherCanOpen } from "../src/routes/teacherNavigation.ts";

test("read-only teacher lands on the bank and other menu entries remain locked", () => {
  const grants = [p.questionsRead];
  const menu = teacherNavigationGroups.flatMap(group => group.items);
  assert.equal(teacherHome(grants), "/giao-vien/cau-hoi");
  assert.deepEqual(menu.filter(item => teacherCanOpen(item, grants)).map(item => item.to), [teacherHome(grants)]);
  assert.ok(menu.some(item => item.to === "/giao-vien/lop-hoc"));
  assert.equal(teacherHome([...grants, p.dashboardsTeacherRead]), "/giao-vien/lop-hoc");
  assert.ok(menu.every(item => !teacherCanOpen(item, [])));
});
