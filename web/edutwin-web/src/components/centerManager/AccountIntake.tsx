import { useState, useEffect } from "react";
import type { AccountContactFields } from "../../types/organization";
import { isAxiosError } from "axios";
import { useQuery } from "@tanstack/react-query";
import { organizationApi } from "../../api/organizationApi";
import { useAuthStore } from "../../stores/authStore";
import { permissions } from "../../auth/permissions";
import { httpClient } from "../../api/httpClient";
import { Modal } from "./CenterManagerOverlays";
import { readRosterExcel, rosterTemplate } from "../../utils/rosterExcel";
import {
  todayLocalIso,
  validateBirthDate,
  validateEmail,
  validateManualIntakeForm,
  validatePersonalPhone,
} from "../../utils/accountContactValidation";

type Kind = "teachers" | "students";
type IssuedAccount = { username: string; temporaryPassword: string };
const rotation = "Phải đổi mật khẩu khi đăng nhập lần đầu.";
const titles = ["Tên đăng nhập","Họ tên","Ngày sinh","Email","SĐT cá nhân"];
const endpoint = (kind: Kind) => "/center-accounts/"+kind;
function explain(e:unknown){return isAxiosError(e) ? e.response?.data?.detail || (e.response?.status===403?"Không có quyền thực hiện.":"Không thể xử lý. Kiểm tra định dạng và kết nối.") : e instanceof Error ? e.message : "Không đọc được tệp."}
async function currentClasses(grade: number) {
  const params = { gradeLevel: grade, status: "Active" as const, pageSize: 100 };
  const first = await organizationApi.listClasses({ ...params, page: 1 });
  const all = [...first.data];
  for (let page = 2; page <= first.meta.totalPages; page++)
    all.push(...(await organizationApi.listClasses({ ...params, page })).data);
  return all.filter(c => c.gradeLevel === grade && c.learningScope !== "History" && c.status === "Active");
}

export function AccountIntake({ kind, refresh }: { kind: Kind; refresh: () => void }) {
  const teacher = kind === "teachers", label = teacher ? "giáo viên" : "học sinh";
  const cols = [...titles, ...(teacher ? ["Mã môn"] : ["Khối", "Tên lớp (phân cách ;)"])];
  const [mode, setMode] = useState<"manual" | "excel" | null>(null);
  const [form, setForm] = useState<string[]>([]);
  const [touched, setTouched] = useState<boolean[]>([]);
  const [attemptedSubmit, setAttemptedSubmit] = useState(false);
  const [ids, setIds] = useState<string[]>([]);
  const [rows, setRows] = useState<string[][]>([]);
  const [filename, setFilename] = useState("");
  const [valid, setValid] = useState(false);
  const [busy, setBusy] = useState(false);
  const [msg, setMsg] = useState("");
  const [issued, setIssued] = useState<IssuedAccount[]>([]);
  const actor = useAuthStore(s => s.user);
  const canSeeSubjects = !!actor?.permissions.includes(permissions.subjectsRead);
  const canEnroll = !!actor?.permissions.includes(permissions.classesManageMembers);
  const canSeeClasses = canEnroll && !!actor?.permissions.includes(permissions.classesRead);
  const subjects = useQuery({ queryKey: ["intake-subjects", actor?.centerId, actor?.userId],
    queryFn: () => organizationApi.listSubjects(true), enabled: mode === "manual" && teacher && canSeeSubjects });
  const grade = Number(form[5]);
  const classes = useQuery({ queryKey: ["intake-classes", actor?.centerId, actor?.userId, grade],
    queryFn: () => currentClasses(grade), enabled: mode === "manual" && !teacher && canSeeClasses && !!grade });
  function open(m: typeof mode) {
    setMode(m); setForm(Array(6).fill("")); setTouched(Array(6).fill(false)); setAttemptedSubmit(false);
    setIds([]); setRows([]); setFilename(""); setMsg(""); setIssued([]); setValid(false);
  }
  function change(i: number, value: string) {
    setForm(prev => prev.map((v, j) => j === i ? value : v));
    if (i === 5) setIds([]);
    setMsg("");
  }
  function touch(i: number) {
    setTouched(prev => prev.map((v, j) => j === i ? true : v));
  }
  const maxBirthDate = todayLocalIso();
  const manualValidation = validateManualIntakeForm(form, teacher, maxBirthDate);
  async function template() {
    try {
      const x = await import("xlsx");
      x.writeFile(rosterTemplate(x, cols), kind + "_mau.xlsx");
    } catch (e) { setMsg(explain(e)); }
  }
  async function read(file: File) {
    setRows([]); setValid(false); setBusy(true); setMsg(""); setFilename(file.name);
    try {
      if (!file.name.toLowerCase().endsWith(".xlsx") || file.size > 1024 * 1024) throw Error("Chọn tệp .xlsx tối đa 1 MB.");
      const x = await import("xlsx"); setRows(readRosterExcel(x, await file.arrayBuffer(), cols));
    } catch (e) { setMsg(explain(e)); } finally { setBusy(false); }
  }
  async function downloadAccounts(accounts: IssuedAccount[]) {
    try {
      const x = await import("xlsx");
      const sheet = x.utils.aoa_to_sheet([["Tên đăng nhập", "Mật khẩu tạm", "Hướng dẫn"],
        ...accounts.map(a => [a.username, a.temporaryPassword, rotation])]);
      sheet["!cols"] = [{ wch: 32 }, { wch: 32 }, { wch: 48 }];
      const book = x.utils.book_new();
      x.utils.book_append_sheet(book, sheet, "Bàn giao tài khoản");
      x.writeFile(book, "ban-giao-" + kind + "-" + new Date().toISOString().replace(/[:.]/g, "-") + ".xlsx");
      setMsg("Đã tạo " + accounts.length + " tài khoản và yêu cầu tải tệp Excel. Kiểm tra tệp trước khi đóng.");
    } catch {
      setMsg("Tài khoản đã tạo nhưng chưa tải được tệp. Hãy bấm tải lại trước khi đóng; không cần nhập lại danh sách.");
    }
  }
  async function copyAccount(a: IssuedAccount) {
    try {
      await navigator.clipboard.writeText("Tên đăng nhập: " + a.username + "\nMật khẩu tạm: " + a.temporaryPassword + "\n" + rotation);
      setMsg("Đã sao chép. Chỉ gửi thông tin này cho chủ tài khoản.");
    } catch { setMsg("Trình duyệt không cho sao chép. Bạn có thể chọn và sao chép thông tin bên dưới."); }
  }
  async function submit(preview: boolean) {
    if (busy) return;
    if (mode === "manual") {
      setAttemptedSubmit(true);
      const check = validateManualIntakeForm(form, teacher, maxBirthDate);
      if (!check.valid) {
        const firstError = Object.values(check.errors)[0];
        setMsg(firstError || "Vui lòng điền đầy đủ và đúng định dạng các trường bắt buộc.");
        return;
      }
    }
    setBusy(true); setMsg("");
    try {
      const items = (mode === "manual" ? [form] : rows).map(([username, name, dob, email, phone, scope, classNames], i) => {
        const dobErr = validateBirthDate(dob || "", true, maxBirthDate);
        if (dobErr) throw Error("Dòng " + (i + 2) + ": " + dobErr);
        const emailErr = validateEmail(email || "", true);
        if (emailErr) throw Error("Dòng " + (i + 2) + ": " + emailErr);
        const phoneErr = validatePersonalPhone(phone || "", true);
        if (phoneErr) throw Error("Dòng " + (i + 2) + ": " + phoneErr);
        return { username, name, contact: { dateOfBirth: dob.trim(), email: email.trim(), phone: phone.trim() }, subject: teacher ? scope : null,
          grade: teacher ? null : Number(scope), classes: classNames || null, classIds: mode === "manual" && !teacher ? ids : null };
      });
      const { data } = await httpClient.post(endpoint(kind), { rows: items, preview });
      if (preview) { setValid(true); setMsg(data.count + " dòng hợp lệ. Chưa có tài khoản nào được tạo."); }
      else {
        setIssued(data.issued);
        if (mode === "excel") await downloadAccounts(data.issued);
        else setMsg("Đã tạo tài khoản. Hãy bàn giao riêng thông tin đăng nhập trước khi đóng.");
        refresh();
      }
    } catch (e) {
      setValid(false); const message = String(explain(e)); setMsg(mode === "manual" ? message.replace(/^Dòng \d+:\s*/, "") : message);
    } finally { setBusy(false); }
  }
  const note = "text-sm text-[var(--cm-text-secondary)]";
  const panel = "rounded-xl border border-[var(--cm-border)] p-4 space-y-3";
  const grid = "grid gap-3 sm:grid-cols-2";
  function fieldError(i: number): string | undefined {
    const err = manualValidation.errors[i];
    if (!err) return undefined;
    return attemptedSubmit || touched[i] || (form[i] ?? "").trim().length > 0 ? err : undefined;
  }
  function field(i: number, type = "text") {
    const err = fieldError(i);
    const placeholder = i === 3 ? "ten@domain.com" : i === 4 ? "0912345678" : undefined;
    return <label className="grid gap-1 text-sm font-medium">{titles[i]} *
      <input
        className="cm-field w-full"
        type={type}
        required
        aria-invalid={!!err}
        value={form[i] || ""}
        placeholder={placeholder}
        max={type === "date" ? maxBirthDate : undefined}
        maxLength={i === 0 ? 100 : i === 1 ? 200 : i === 3 ? 254 : i === 4 ? 20 : undefined}
        onBlur={() => touch(i)}
        onChange={e => change(i, e.target.value)}
      />
      {err && <span className="text-xs font-normal text-rose-400">{err}</span>}
    </label>;
  }
  const manual = mode === "manual", done = issued.length > 0;
  return <><div className="flex flex-wrap gap-2">
    <button className="cm-primary-button" id={"btn-create-" + (teacher ? "teacher" : "student")} onClick={() => open("manual")}>+ Thêm {label}</button>
    <button className="cm-secondary-button" onClick={() => open("excel")}>Nhập Excel</button>
  </div>
  <Modal isOpen={!!mode} onClose={() => { if (!busy) open(null); }} title={done ? "Tài khoản đã tạo" : manual ? "Thêm " + label : "Nhập " + label + " từ Excel"}
    description={done ? undefined : manual ? "Tạo một hồ sơ trong trung tâm. Các mục có dấu * là bắt buộc." : "Nhập tối đa 100 người mỗi lần. Chỉ tạo tài khoản sau khi bạn xác nhận."}
    maxWidth="max-w-3xl"
    footer={<div className="flex flex-wrap items-center justify-end gap-2">
      <button className="cm-secondary-button" disabled={busy} onClick={() => open(null)}>{done ? "Đóng" : "Hủy"}</button>
      {!done && (manual ? <button type="submit" form="cm-intake-form" className="cm-primary-button" disabled={busy || !manualValidation.valid || (teacher && (!canSeeSubjects || !subjects.data?.data.length))}>{busy ? "Đang tạo…" : "Tạo tài khoản " + label}</button>
        : <button className="cm-primary-button" disabled={busy || !rows.length} onClick={() => submit(!valid)}>{busy ? "Đang xử lý…" : valid ? "Xác nhận tạo " + rows.length + " tài khoản" : "Kiểm tra dữ liệu trong tệp"}</button>)}
    </div>}>
    <div className="space-y-4">
    {!done && (manual ? <form id="cm-intake-form" onSubmit={e => { e.preventDefault(); void submit(false); }}>
      <fieldset disabled={busy} className="space-y-4">
        <section className={panel}><h3 className="font-semibold">Thông tin tài khoản</h3><div className={grid}>{field(0)}{field(1)}</div>
        <p className={note}>Hệ thống tạo mật khẩu tạm ngẫu nhiên khi lưu. {rotation}</p></section>
        <section className={panel}><h3 className="font-semibold">Thông tin cá nhân</h3><div className="grid gap-3 sm:grid-cols-3">{field(2, "date")}{field(3, "email")}{field(4, "tel")}</div>
        <p className={note}>Bắt buộc điền đầy đủ. Email và số điện thoại phải đúng định dạng và duy nhất trong trung tâm.</p></section>
        <section className={panel}><h3 className="font-semibold">{teacher ? "Phân công giảng dạy" : "Khối và lớp theo học"}</h3>
          {teacher ? <><label className="grid gap-1 text-sm font-medium">Môn giảng dạy *
            <select className="cm-field" required aria-invalid={!!fieldError(5)} value={form[5]} onBlur={() => touch(5)} onChange={e => change(5, e.target.value)}>
              <option value="">Chọn môn đang hoạt động</option>{subjects.data?.data.map(s => <option key={s.subjectId} value={s.subjectCode}>{s.subjectName}</option>)}
            </select>
            {fieldError(5) && <span className="text-xs font-normal text-rose-400">{fieldError(5)}</span>}
          </label><p className={note}>{!canSeeSubjects ? "Tài khoản chưa có quyền xem danh mục môn." : subjects.isError ? "Không tải được danh mục môn." : subjects.isPending ? "Đang tải danh mục môn…" : !subjects.data?.data.length ? "Trung tâm chưa có môn hoạt động." : ""}</p>
            {subjects.isError && <button type="button" className="cm-secondary-button" onClick={() => subjects.refetch()}>Tải lại môn</button>}</> :
          <><label className="grid gap-1 text-sm font-medium">Khối *
            <select className="cm-field" required aria-invalid={!!fieldError(5)} value={form[5]} onBlur={() => touch(5)} onChange={e => change(5, e.target.value)}><option value="">Chọn khối</option>{[10, 11, 12].map(g => <option key={g} value={g}>Khối {g}</option>)}</select>
            {fieldError(5) && <span className="text-xs font-normal text-rose-400">{fieldError(5)}</span>}
          </label>
          <fieldset className="space-y-2"><legend className="text-sm font-medium">Lớp theo học · không bắt buộc</legend>
            <p className={note}>{!canEnroll ? "Bạn chưa có quyền quản lý thành viên lớp. Có thể tạo hồ sơ chưa xếp lớp." : !grade ? "Chọn khối để xem các lớp phù hợp." : !canSeeClasses ? "Bạn chưa có quyền xem lớp. Có thể tạo hồ sơ chưa xếp lớp." : classes.isError ? "Không tải được danh sách lớp." : classes.isPending ? "Đang tải lớp…" : classes.data?.length ? "Chọn một hoặc nhiều lớp. Đã chọn: " + ids.length : "Chưa có lớp đang hoạt động trong khối này."}</p>
            {classes.isError && <button type="button" className="cm-secondary-button" onClick={() => classes.refetch()}>Tải lại lớp</button>}
            {!!grade && canSeeClasses && <div className="grid max-h-48 gap-2 overflow-auto sm:grid-cols-2">{classes.data?.map(c =>
              <label key={c.classId} className="flex cursor-pointer items-center gap-3 rounded-lg border border-[var(--cm-border)] bg-[var(--cm-surface-muted)] p-3">
                <input type="checkbox" checked={ids.includes(c.classId)} onChange={e => setIds(prev => e.target.checked ? [...prev, c.classId] : prev.filter(x => x !== c.classId))}/>
                <span className="grid text-sm"><strong>{c.className}</strong><span className={note}>{c.academicYear}</span></span></label>)}</div>}
          </fieldset></>}
        </section>
      </fieldset></form> :
      <><section className={panel}><h3 className="font-semibold">1. Chuẩn bị danh sách</h3>
        <p className={note}>Bắt buộc điền đầy đủ Ngày sinh, Email và SĐT cá nhân hợp lệ. Nhập ngày sinh bằng ô ngày Excel hoặc ghi ngày/tháng/năm (15/03/2010) / 2010-03-15. Cột SĐT trong mẫu giữ nguyên số 0 đầu cho 100 dòng nhập liệu.</p>
        {!teacher && !canEnroll && <p className={note}>Bạn chưa có quyền quản lý thành viên lớp. Giữ tiêu đề cột Tên lớp và để trống giá trị ở tất cả các dòng.</p>}
        <button className="cm-secondary-button" onClick={template}>Tải tệp Excel mẫu</button></section>
        <section className={panel}><h3 className="font-semibold">2. Chọn tệp và xem trước</h3>
          <label className="grid gap-2 rounded-lg border border-dashed border-[var(--cm-border)] bg-[var(--cm-surface-muted)] p-4 text-sm">
            Tệp Excel (.xlsx, tối đa 1 MB)
            <input aria-label="Chọn file Excel" disabled={busy} type="file" accept=".xlsx" onChange={e => { const file = e.target.files?.[0]; if (file) void read(file); e.target.value = ""; }}/></label>
          {filename && <p className={note}>{filename} · {rows.length} dòng đã đọc</p>}
          {!!rows.length && <div className="max-h-56 overflow-auto"><table className="w-full text-left text-sm"><thead><tr>{cols.map(c => <th key={c} className="whitespace-nowrap p-2">{c}</th>)}</tr></thead>
            <tbody>{rows.map((r, i) => <tr key={i}>{cols.map((_, j) => <td key={j} className="p-2">{r[j] || "—"}</td>)}</tr>)}</tbody></table></div>}
        </section><p className={note}>Bước kiểm tra chưa tạo tài khoản. Sau khi xác nhận tạo, trình duyệt sẽ tải một tệp Excel chứa tên đăng nhập và mật khẩu tạm ngẫu nhiên cho từng người. {rotation}</p></>)}
      {msg && <p role="status" className="rounded-lg border border-[var(--cm-border)] bg-[var(--cm-surface-muted)] p-3 text-sm">{msg}</p>}
      {done && <section className={panel}>
        {manual ? <>
          <dl><dt>Tên đăng nhập</dt><dd><code>{issued[0].username}</code></dd>
            <dt>Mật khẩu tạm</dt><dd><code>{issued[0].temporaryPassword}</code></dd></dl>
          <button className="cm-primary-button" onClick={() => void copyAccount(issued[0])}>Sao chép thông tin đăng nhập</button>
        </> : <>
          <p>Tệp chứa mật khẩu của cả danh sách. Chỉ gửi cho mỗi người thông tin của chính họ và xóa tệp sau khi bàn giao.</p>
          <button className="cm-secondary-button" disabled={busy} onClick={() => void downloadAccounts(issued)}>Tải lại tệp bàn giao (.xlsx)</button>
        </>}
        <p className={note}>{rotation}</p>
      </section>}
    </div>
  </Modal></>;
}

const contactFields = [
  { key: "dateOfBirth", label: "Ngày sinh", type: "date" },
  { key: "email", label: "Email", type: "email" },
  { key: "phone", label: "Số điện thoại", type: "tel" },
] as const;

export function contactDraft(row?: Partial<AccountContactFields>): AccountContactFields {
  return { dateOfBirth: row?.dateOfBirth ?? null, email: row?.email ?? null, phone: row?.phone ?? null };
}

export function AccountContact({ kind, id }: { kind: Kind; id: string }) {
  const [value, setValue] = useState<AccountContactFields | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    const ctrl = new AbortController();
    setValue(null); setError("");
    httpClient.get<AccountContactFields>(endpoint(kind) + "/" + id, { signal: ctrl.signal })
      .then(r => { if (!ctrl.signal.aborted) setValue(r.data); })
      .catch(e => { if (!ctrl.signal.aborted) setError(explain(e)); });
    return () => ctrl.abort();
  }, [kind, id]);
  return <section className="cm-surface mb-4 space-y-3 p-4">
    <h3 className="font-semibold">Thông tin liên hệ cá nhân</h3>
    {value ? <dl className="grid gap-3 text-sm sm:grid-cols-2">{contactFields.map(({ key, label }) =>
      <div key={key}><dt className="text-xs text-[var(--cm-text-secondary)]">{label}</dt>
        <dd className="break-words">{(key === "dateOfBirth" ? value[key]?.split("-").reverse().join("/") : value[key]) || "Chưa cập nhật"}</dd></div>
    )}</dl> : <p role="status">{error || "Đang tải thông tin liên hệ…"}</p>}
  </section>;
}

export function AccountContactEditor({ value, change, disabled }: {
  value: AccountContactFields; change: (v: AccountContactFields) => void; disabled: boolean;
}) {
  return <fieldset disabled={disabled} className="cm-surface grid gap-3 p-4 sm:grid-cols-2">
    <legend className="px-1 text-sm font-semibold">Thông tin liên hệ cá nhân</legend>
    {contactFields.map(({ key, label, type }) => <label key={key} className="grid gap-1 text-sm">{label}
      <input className="cm-field w-full" type={type} value={value[key] ?? ""}
        onChange={e => change({ ...value, [key]: e.target.value || null })} />
    </label>)}
  </fieldset>;
}
