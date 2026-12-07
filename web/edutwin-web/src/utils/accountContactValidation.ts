export const EMAIL_REGEX =
  /^[a-zA-Z0-9_%+-]+(?:\.[a-zA-Z0-9_%+-]+)*@(?:[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?\.)+[a-zA-Z]{2,24}$/;

export const RAW_PHONE_REGEX = /^(?:0|\+)[0-9\s().-]+$/;

export const NORMALIZED_PHONE_REGEX = /^(?:\+84[35789][0-9]{8}|\+(?!84)[1-9][0-9]{7,14})$/;

const MIN_BIRTH_DATE = "1900-01-01";

export function todayLocalIso(now: Date = new Date()): string {
  const year = now.getFullYear();
  const month = String(now.getMonth() + 1).padStart(2, "0");
  const day = String(now.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

export function normalizePersonalPhone(raw: string): string {
  let compact = raw.trim().replace(/[\s().-]/g, "");
  if (compact.startsWith("0")) compact = "+84" + compact.slice(1);
  return compact;
}

export function validateBirthDate(dob: string, required = true, todayIso = todayLocalIso()): string | null {
  const value = dob.trim();
  if (!value) return required ? "Ngày sinh là bắt buộc." : null;
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return "Ngày sinh cần có dạng YYYY-MM-DD.";
  const parsed = new Date(`${value}T00:00:00Z`);
  if (!Number.isFinite(parsed.getTime()) || parsed.toISOString().slice(0, 10) !== value || value < MIN_BIRTH_DATE) {
    return "Ngày sinh không hợp lệ.";
  }
  if (value > todayIso) return "Ngày sinh không thể ở tương lai.";
  return null;
}

export function validateEmail(email: string, required = true): string | null {
  const value = email.trim();
  if (!value) return required ? "Email là bắt buộc." : null;
  if (value.length > 254 || !EMAIL_REGEX.test(value)) {
    return "Email không đúng định dạng (ví dụ: ten@domain.com).";
  }
  return null;
}

export function validatePersonalPhone(phone: string, required = true): string | null {
  const value = phone.trim();
  if (!value) return required ? "SĐT cá nhân là bắt buộc." : null;
  if (!RAW_PHONE_REGEX.test(value) || !NORMALIZED_PHONE_REGEX.test(normalizePersonalPhone(value))) {
    return "SĐT cá nhân không hợp lệ (ví dụ: 0912345678 hoặc +84912345678).";
  }
  return null;
}

export interface ManualIntakeValidation {
  valid: boolean;
  errors: Partial<Record<number, string>>;
}

export function validateManualIntakeForm(
  form: readonly string[],
  isTeacher: boolean,
  todayIso = todayLocalIso(),
): ManualIntakeValidation {
  const errors: Partial<Record<number, string>> = {};

  const username = (form[0] ?? "").trim();
  if (!username) errors[0] = "Tên đăng nhập là bắt buộc.";
  else if (username.length > 100) errors[0] = "Tên đăng nhập tối đa 100 ký tự.";

  const fullName = (form[1] ?? "").trim();
  if (!fullName) errors[1] = "Họ tên là bắt buộc.";
  else if (fullName.length > 200) errors[1] = "Họ tên tối đa 200 ký tự.";

  const dobError = validateBirthDate(form[2] ?? "", true, todayIso);
  if (dobError) errors[2] = dobError;

  const emailError = validateEmail(form[3] ?? "", true);
  if (emailError) errors[3] = emailError;

  const phoneError = validatePersonalPhone(form[4] ?? "", true);
  if (phoneError) errors[4] = phoneError;

  const scope = (form[5] ?? "").trim();
  if (isTeacher) {
    if (!scope) errors[5] = "Vui lòng chọn môn giảng dạy.";
  } else if (![10, 11, 12].includes(Number(scope))) {
    errors[5] = "Vui lòng chọn khối (10, 11 hoặc 12).";
  }

  return { valid: Object.keys(errors).length === 0, errors };
}
