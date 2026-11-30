import assert from "node:assert/strict";
import test from "node:test";
import { studentCanOpen, studentHome } from "../src/routes/studentNavigation.ts";
import { permissions as p } from "../src/auth/permissions.ts";
test("empty grants land inside a locked student workspace; a single grant opens only its pages", () => {
  assert.equal(studentHome([]), "/hoc-tap/tong-quan");
  assert.equal(studentCanOpen(studentHome([]), []), false);
  assert.equal(studentHome([p.assignmentsRead]), "/hoc-tap/bai-tap");
  assert.equal(studentCanOpen("/hoc-tap/bai-tap/example", [p.assignmentsRead]), true);
  assert.equal(studentCanOpen("/hoc-tap/bai-tap/example", []), false);
  assert.equal(studentHome([p.notificationsReadOwn]), "/hoc-tap/thong-bao");
});
