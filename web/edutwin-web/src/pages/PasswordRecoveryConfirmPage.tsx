import { useEffect, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useQueryClient } from "@tanstack/react-query";
import { isAxiosError } from "axios";
import { confirmPasswordRecovery } from "../auth/authApi";
import type { ProblemDetails } from "../types/auth";

export const PasswordRecoveryConfirmPage = () => {
  const [searchParams] = useSearchParams();
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<"verifying" | "error">("verifying");
  const [errorMsg, setErrorMsg] = useState("");
  const startedRef = useRef(false);

  useEffect(() => {
    if (startedRef.current) return;
    startedRef.current = true;

    const rawToken = searchParams.get("token")?.trim() ?? "";
    if (typeof window !== "undefined" && window.location.search) {
      window.history.replaceState({}, "", "/xac-nhan-khoi-phuc");
    }

    if (!rawToken) {
      setStatus("error");
      setErrorMsg("Liên kết xác nhận thiếu mã thông báo hoặc không hợp lệ. Vui lòng yêu cầu gửi lại email khôi phục.");
      return;
    }

    const verify = async () => {
      try {
        queryClient.clear();
        await confirmPasswordRecovery(rawToken);
      } catch (error) {
        setStatus("error");
        if (isAxiosError<ProblemDetails>(error) && error.response?.data?.detail) {
          setErrorMsg(error.response.data.detail);
        } else {
          setErrorMsg("Liên kết xác nhận không hợp lệ, đã được sử dụng hoặc đã hết hạn. Vui lòng yêu cầu gửi lại.");
        }
      }
    };

    void verify();
  }, [queryClient, searchParams]);

  return (
    <div className="min-h-screen flex items-center justify-center p-6 bg-[radial-gradient(70%_60%_at_100%_0%,#FBDCCF,transparent_70%),radial-gradient(50%_50%_at_0%_100%,#FEF4DA,transparent_70%)] bg-[#FEFCF9] text-[#15110E] [font-family:'Be_Vietnam_Pro',system-ui,sans-serif]">
      <div className="w-full max-w-md bg-white border border-[#EEE7DC] p-8 sm:p-10 rounded-[24px] shadow-[0_30px_60px_-28px_rgba(21,17,14,0.35)] space-y-6 text-center">
        <div className="mx-auto w-12 h-12 rounded-2xl bg-[linear-gradient(135deg,#CB1C01,#F2581D)] flex items-center justify-center text-white font-black text-xl shadow-md">
          E
        </div>

        {status === "verifying" ? (
          <div role="status" aria-live="polite" className="space-y-3">
            <h1 className="text-xl font-extrabold tracking-tight text-[#15110E]">
              Đang xác nhận liên kết khôi phục...
            </h1>
            <p className="text-sm text-[#7A6D60]">
              Hệ thống đang xác thực liên kết email và đăng nhập để bạn đặt lại mật khẩu mới.
            </p>
            <div className="flex justify-center pt-2">
              <svg className="animate-spin h-7 w-7 text-[#CB1C01]" viewBox="0 0 24 24" fill="none">
                <circle className="opacity-25" cx="12" cy="12" r="10" stroke="currentColor" strokeWidth="4" />
                <path className="opacity-75" fill="currentColor" d="M4 12a8 8 0 018-8v8H4z" />
              </svg>
            </div>
          </div>
        ) : (
          <div className="space-y-4">
            <h1 className="text-xl font-extrabold tracking-tight text-[#15110E]">
              Không thể xác nhận liên kết
            </h1>
            <div
              role="alert"
              className="p-3.5 rounded-xl bg-rose-50 border border-rose-200 text-rose-800 text-sm text-left"
            >
              {errorMsg}
            </div>
            <Link
              to="/dang-nhap"
              replace
              className="inline-flex w-full items-center justify-center rounded-full bg-[linear-gradient(100deg,#CB1C01,#F2581D)] px-4 py-3 text-sm font-bold text-white shadow-[0_10px_24px_-10px_rgba(203,28,1,0.55)] hover:brightness-105 transition-all"
            >
              Quay lại trang đăng nhập
            </Link>
          </div>
        )}
      </div>
    </div>
  );
};
