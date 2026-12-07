import test from "node:test";
import assert from "node:assert/strict";
import {
  normalizePersonalPhone,
  validateBirthDate,
  validateEmail,
  validateManualIntakeForm,
  validatePersonalPhone,
} from "../src/utils/accountContactValidation.ts";

test("validateEmail enforces required field and strict email regex", () => {
  assert.equal(validateEmail(""), "Email là bắt buộc.");
  assert.equal(validateEmail("   "), "Email là bắt buộc.");

  for (const valid of [
    "a@b.vn",
    "Person@Example.com",
    "gv.toan+1@school.edu.vn",
    "student_01-a@center-1.vn",
  ]) {
    assert.equal(validateEmail(valid), null, `expected valid email: ${valid}`);
  }

  for (const invalid of [
    "a@b",
    "a@b.c",
    ".abc@example.com",
    "abc.@example.com",
    "a..b@example.com",
    "abc@-example.com",
    "abc@example-.com",
    "a b@example.com",
    "not-an-email",
  ]) {
    assert.ok(validateEmail(invalid), `expected invalid email: ${invalid}`);
  }
});

test("validatePersonalPhone enforces required field and valid VN/international phone regex", () => {
  assert.equal(validatePersonalPhone(""), "SĐT cá nhân là bắt buộc.");
  assert.equal(validatePersonalPhone("   "), "SĐT cá nhân là bắt buộc.");

  for (const [valid, normalized] of [
    ["0912345678", "+84912345678"],
    ["0912 345 678", "+84912345678"],
    ["038.123.4567", "+84381234567"],
    ["056-123-4567", "+84561234567"],
    ["0701234567", "+84701234567"],
    ["0891234567", "+84891234567"],
    ["+84 912 345 678", "+84912345678"],
    ["+1 415 555 2671", "+14155552671"],
  ]) {
    assert.equal(validatePersonalPhone(valid), null, `expected valid phone: ${valid}`);
    assert.equal(normalizePersonalPhone(valid), normalized);
  }

  for (const invalid of [
    "0123456789",
    "0241234567",
    "091234567",
    "09123456789",
    "1234567890",
    "---0912345678",
    "0912abc678",
    "+8412345678",
    "+8491234567",
  ]) {
    assert.ok(validatePersonalPhone(invalid), `expected invalid phone: ${invalid}`);
  }
});

test("validateBirthDate requires valid non-future date", () => {
  assert.equal(validateBirthDate("", true, "2026-12-07"), "Ngày sinh là bắt buộc.");
  assert.equal(validateBirthDate("2010-03-15", true, "2026-12-07"), null);
  assert.equal(validateBirthDate("2026-12-08", true, "2026-12-07"), "Ngày sinh không thể ở tương lai.");
  assert.equal(validateBirthDate("2026-02-30", true, "2026-12-07"), "Ngày sinh không hợp lệ.");
  assert.equal(validateBirthDate("1899-12-31", true, "2026-12-07"), "Ngày sinh không hợp lệ.");
});

test("validateManualIntakeForm blocks creation until all required fields are filled validly", () => {
  const validTeacher = ["gv.toan", "Nguyễn Văn A", "1990-05-12", "gv.toan@school.edu.vn", "0912345678", "MATH"];
  assert.equal(validateManualIntakeForm(validTeacher, true, "2026-12-07").valid, true);

  // Missing DOB, Email, or Phone blocks teacher creation
  assert.equal(validateManualIntakeForm(["gv.toan", "Nguyễn Văn A", "", "gv.toan@school.edu.vn", "0912345678", "MATH"], true, "2026-12-07").valid, false);
  assert.equal(validateManualIntakeForm(["gv.toan", "Nguyễn Văn A", "1990-05-12", "", "0912345678", "MATH"], true, "2026-12-07").valid, false);
  assert.equal(validateManualIntakeForm(["gv.toan", "Nguyễn Văn A", "1990-05-12", "gv.toan@school.edu.vn", "", "MATH"], true, "2026-12-07").valid, false);

  const validStudent = ["hs.01", "Trần Thị B", "2010-08-20", "hs01@gmail.com", "0381234567", "10"];
  assert.equal(validateManualIntakeForm(validStudent, false, "2026-12-07").valid, true);

  // Invalid email or phone blocks student creation
  assert.equal(validateManualIntakeForm(["hs.01", "Trần Thị B", "2010-08-20", "hs01@gmail", "0381234567", "10"], false, "2026-12-07").valid, false);
  assert.equal(validateManualIntakeForm(["hs.01", "Trần Thị B", "2010-08-20", "hs01@gmail.com", "0123456789", "10"], false, "2026-12-07").valid, false);
  assert.equal(validateManualIntakeForm(["hs.01", "Trần Thị B", "2010-08-20", "hs01@gmail.com", "0381234567", ""], false, "2026-12-07").valid, false);
});
