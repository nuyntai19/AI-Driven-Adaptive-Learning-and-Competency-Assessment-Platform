import assert from "node:assert/strict";
import test from "node:test";
import { mapSafeOperationalError, isOptimisticConcurrencyConflict } from "../src/utils/problemDetails.ts";

test("student grade conflict explains enrollment and preserves history", () => {
  const message = mapSafeOperationalError({ response: { status: 400, data: { errorCode: "STUDENT_GRADE_CHANGE_BLOCKED" } } });
  assert.match(message, /khác khối/);
  assert.match(message, /ghi danh/);
  assert.doesNotMatch(message, /trường bắt buộc/);
});
test("class grade and teacher conflicts have actionable messages", () => {
  for (const [errorCode, pattern] of [["CLASS_GRADE_CHANGE_BLOCKED", /giáo trình/], ["CLASS_TEACHER_INCOMPATIBLE", /cùng bộ môn/]] as const) {
    assert.match(mapSafeOperationalError({ response: { status: 400, data: { errorCode } } }), pattern);
  }
});
test("business conflicts are not mistaken for stale row versions", () => {
  for (const errorCode of ["INVALID_STATE_TRANSITION", "DUPLICATE_RESOURCE", "TEACHER_SUBJECT_CHANGE_BLOCKED"]) {
    assert.equal(isOptimisticConcurrencyConflict({ response: { status: 409, data: { errorCode } } }), false);
  }
  assert.equal(isOptimisticConcurrencyConflict({ response: { status: 409, data: { errorCode: "CONCURRENCY_CONFLICT" } } }), true);
  assert.equal(isOptimisticConcurrencyConflict({ response: { status: 409, data: {} } }), true);
});
