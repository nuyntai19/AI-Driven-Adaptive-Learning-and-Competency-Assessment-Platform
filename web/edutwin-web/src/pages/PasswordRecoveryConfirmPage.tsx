import { useEffect, useState, type FormEvent } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { isAxiosError } from "axios";
import { confirmPasswordRecovery } from "../auth/authApi";

export const PasswordRecoveryConfirmPage = () => {
  const [params] = useSearchParams();
  const [token] = useState(() => params.get("token")?.trim());
  const [password, setPassword] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState(false);
  useEffect(() => {
    if (window.location.search) window.history.replaceState(window.history.state, "", window.location.pathname);
  }, []);
  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!token || busy || done) return;
    if (confirmation !== password) { setError("Hai lần nhập mật khẩu chưa khớp."); return; }
    setBusy(true); setError("");
    try {
      await confirmPasswordRecovery(token, password, confirmation);
      setDone(true); setPassword(""); setConfirmation("");
    } catch (err) {
      setError((isAxiosError(err) && err.response?.data?.detail) || "Không thể đổi mật khẩu. Vui lòng thử lại.");
    } finally { setBusy(false); }
  }
  return <main className="min-h-screen grid place-items-center bg-slate-50 p-5 text-slate-900">
    <section className="w-full max-w-md rounded-2xl bg-white shadow p-7 space-y-5">
      <h1 className="text-2xl font-bold">{done ? "Đã đổi mật khẩu" : "Đặt mật khẩu mới"}</h1>
      {done ? <p>Vui lòng đăng nhập lại bằng mật khẩu mới.</p> : !token ? <p role="alert">Thiếu mã khôi phục. Hãy mở lại liên kết trong email.</p> :
      <form onSubmit={submit} className="space-y-4">
        <p>Chỉ khi bạn xác nhận mật khẩu mới, các phiên đăng nhập cũ mới bị thu hồi.</p>
        <label className="block">Mật khẩu mới (12–200 ký tự)<input className="mt-1 w-full rounded border p-2" type="password" autoComplete="new-password" minLength={12} maxLength={200} required value={password} onChange={e=>setPassword(e.target.value)} /></label>
        <label className="block">Nhập lại mật khẩu mới<input className="mt-1 w-full rounded border p-2" type="password" autoComplete="new-password" required maxLength={200} value={confirmation} onChange={e=>setConfirmation(e.target.value)} /></label>
        {error && <p role="alert" className="text-red-700">{error}</p>}
        <button disabled={busy} className="w-full rounded bg-orange-700 p-3 font-semibold text-white">{busy ? "Đang lưu…" : "Xác nhận đổi mật khẩu"}</button>
      </form>}
      <Link className="inline-block underline" to="/dang-nhap">Quay lại đăng nhập</Link>
    </section>
  </main>;
};
