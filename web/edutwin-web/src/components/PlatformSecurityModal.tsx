import React, { useState, useRef } from "react";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { isAxiosError } from "axios";
import { platformApi } from "../api/platformApi";
import { accountSecurityApi } from "../api/accountSecurityApi";
import { useNavigate } from "react-router-dom";
import type { ProblemDetails } from "../types/auth";
import { useModalAccessibility } from "../utils/useModalAccessibility";
import { useAuthStore } from "../stores/authStore";
import { logout } from "../auth/authApi";
import { loginPathFor } from "../auth/loginPortal";
import { validateEmail, validatePersonalPhone } from "../utils/accountContactValidation";

function SecurityPasswordField({ label, value, onChange, current = false }: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  current?: boolean;
}) {
  const id = React.useId();
  const [visible, setVisible] = useState(false);
  return <div>
    <label htmlFor={id} className="mb-1 block text-xs font-semibold text-gray-700 dark:text-gray-300">{label} *</label>
    <div className="relative">
      <input
        id={id}
        type={visible ? "text" : "password"}
        autoComplete={current ? "current-password" : "new-password"}
        required
        minLength={current ? undefined : 12}
        value={value}
        onChange={event => onChange(event.target.value)}
        className="w-full rounded-lg border py-2 pl-3 pr-16 text-sm dark:border-gray-600 dark:bg-gray-700"
      />
      <button type="button" aria-controls={id} aria-label={`${visible ? "Ẩn" : "Hiện"} ${label.toLowerCase()}`}
        className="absolute inset-y-0 right-0 rounded-r-lg px-3 text-xs font-semibold" onClick={() => setVisible(previous => !previous)}>
        {visible ? "Ẩn" : "Hiện"}
      </button>
    </div>
  </div>;
}

interface PlatformSecurityModalProps {
  isOpen: boolean;
  onClose: () => void;
}

export const PlatformSecurityModal: React.FC<PlatformSecurityModalProps> = ({
  isOpen,
  onClose,
}) => {
  const queryClient = useQueryClient();
  const user = useAuthStore((state) => state.user);
  const navigate = useNavigate();
  const isPasswordRecovery = !!user?.passwordRecovery;
  const securityApi = user?.accountType === "PlatformAdmin" ? platformApi : accountSecurityApi;
  const profileKey = ["account-security-profile", user?.centerId, user?.userId];
  const finishSession = (recoveryNotice?: string) => {
    queryClient.removeQueries({ queryKey: profileKey });
    useAuthStore.getState().clearSession();
    onClose();
    navigate(loginPathFor(user?.accountType), {
      replace: true,
      state: recoveryNotice ? { recoveryNotice } : undefined,
    });
  };
  const handleModalClose = () => {
    setContactEmailDraft(null);
    setContactPhoneDraft(null);
    if (user?.mustChangePassword) {
      void logout().catch(() => {});
      finishSession();
      return;
    }
    onClose();
  };
  const modalRef = useRef<HTMLDivElement>(null);

  useModalAccessibility({
    isOpen,
    onClose: handleModalClose,
    containerRef: modalRef,
  });

  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [revokeReason, setRevokeReason] = useState("");
  const [contactEmailDraft, setContactEmailDraft] = useState<string | null>(null);
  const [contactPhoneDraft, setContactPhoneDraft] = useState<string | null>(null);

  const [message, setMessage] = useState<{ type: "success" | "error"; text: string } | null>(null);

  const { data: profile, isLoading, error: profileError, refetch } = useQuery({
    queryKey: profileKey,
    queryFn: () => securityApi.getSecurityProfile(),
    enabled: isOpen,
  });

  const isCenterManager = user?.accountType === "CenterManager";
  const showRecoveryContactForm = isCenterManager && !user?.mustChangePassword;
  const contactEmail = contactEmailDraft ?? profile?.email ?? "";
  const contactPhone = contactPhoneDraft ?? profile?.phone ?? "";
  const contactEmailError = contactEmailDraft !== null ? validateEmail(contactEmail, true) : null;
  const contactPhoneError = contactPhoneDraft !== null ? validatePersonalPhone(contactPhone, false) : null;

  const updateContactMutation = useMutation({
    mutationFn: () =>
      accountSecurityApi.updateContact({
        email: contactEmail.trim(),
        phone: contactPhone.trim() || undefined,
      }),
    onSuccess: (res) => {
      setContactEmailDraft(null);
      setContactPhoneDraft(null);
      queryClient.setQueryData(profileKey, (previous: typeof profile) =>
        previous
          ? {
              ...previous,
              email: res.email ?? null,
              phone: res.phone ?? null,
              rowVersion: res.rowVersion ?? previous.rowVersion,
            }
          : previous,
      );
      void queryClient.invalidateQueries({ queryKey: profileKey });
      setMessage({ type: "success", text: res.message || "Đã cập nhật email và SĐT khôi phục thành công." });
    },
    onError: (error) => {
      if (isAxiosError<ProblemDetails>(error)) {
        setMessage({
          type: "error",
          text: error.response?.data?.detail || "Không thể cập nhật thông tin khôi phục. Vui lòng kiểm tra lại.",
        });
      } else {
        setMessage({ type: "error", text: "Đã xảy ra lỗi khi cập nhật thông tin khôi phục." });
      }
    },
  });

  const changePasswordMutation = useMutation({
    mutationFn: () =>
      isPasswordRecovery
        ? accountSecurityApi.completePasswordRecovery({
            newPassword,
            confirmPassword,
          })
        : securityApi.changePassword({
            currentPassword,
            newPassword,
            confirmPassword,
          }),
    onSuccess: (res) => {
      const notice = res.message || "Đã đổi mật khẩu thành công. Vui lòng đăng nhập lại bằng mật khẩu mới.";
      setMessage({ type: "success", text: notice });
      setCurrentPassword("");
      setNewPassword("");
      setConfirmPassword("");
      finishSession(isPasswordRecovery ? notice : undefined);
    },
    onError: (error) => {
      if (isAxiosError<ProblemDetails>(error)) {
        setMessage({
          type: "error",
          text: error.response?.data?.detail || "Không thể đổi mật khẩu. Vui lòng kiểm tra lại.",
        });
      } else {
        setMessage({ type: "error", text: "Đã xảy ra lỗi khi đổi mật khẩu." });
      }
    },
  });

  const revokeSessionsMutation = useMutation({
    mutationFn: () =>
      securityApi.revokeSessions({
        reason: revokeReason.trim() || undefined,
      }),
    onSuccess: (res) => {
      setMessage({ type: "success", text: res.message || "Đã thu hồi tất cả phiên làm việc thành công." });
      setRevokeReason("");
      finishSession();
    },
    onError: (error) => {
      if (isAxiosError<ProblemDetails>(error)) {
        setMessage({
          type: "error",
          text: error.response?.data?.detail || "Không thể thu hồi phiên.",
        });
      } else {
        setMessage({ type: "error", text: "Đã xảy ra lỗi khi thu hồi phiên." });
      }
    },
  });

  if (!isOpen) return null;

  const handleChangePasswordSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setMessage(null);
    if (newPassword.length < 12) {
      setMessage({ type: "error", text: "Mật khẩu mới phải có ít nhất 12 ký tự." });
      return;
    }
    if (newPassword !== confirmPassword) {
      setMessage({ type: "error", text: "Xác nhận mật khẩu mới không khớp." });
      return;
    }
    changePasswordMutation.mutate();
  };

  const handleContactSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setMessage(null);
    const emailErr = validateEmail(contactEmail, true);
    if (emailErr) {
      setContactEmailDraft(contactEmail);
      setMessage({ type: "error", text: emailErr });
      return;
    }
    const phoneErr = validatePersonalPhone(contactPhone, false);
    if (phoneErr) {
      setContactPhoneDraft(contactPhone);
      setMessage({ type: "error", text: phoneErr });
      return;
    }
    updateContactMutation.mutate();
  };

  const handleRevokeSessionsSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setMessage(null);
    revokeSessionsMutation.mutate();
  };

  const modalTitle =
    user?.accountType === "Student"
      ? "Bảo Mật & Đổi Mật Khẩu Cá Nhân"
      : user?.accountType === "Teacher"
      ? "Bảo Mật Tài Khoản Giáo Viên"
      : user?.accountType === "CenterManager"
      ? "Bảo Mật Tài Khoản Quản Lý Trung Tâm"
      : "Bảo Mật Tài Khoản Quản Trị";

  return (
    <div
      ref={modalRef}
      role="dialog"
      aria-modal="true"
      aria-labelledby="platform-security-modal-title"
      className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/50 backdrop-blur-sm"
    >
      <div className="bg-white dark:bg-gray-800 rounded-2xl max-w-xl w-full p-6 shadow-xl border border-gray-200 dark:border-gray-700 space-y-5 max-h-[90vh] overflow-y-auto">
        <div className="flex justify-between items-center border-b border-gray-200 dark:border-gray-700 pb-3">
          <div className="flex items-center gap-2">
            <span className="text-xl">🛡️</span>
            <h3 id="platform-security-modal-title" className="text-lg font-bold text-gray-900 dark:text-white">
              {isPasswordRecovery
                ? "Đặt lại mật khẩu mới"
                : user?.mustChangePassword
                ? "Đổi mật khẩu tạm trước khi tiếp tục"
                : modalTitle}
            </h3>
          </div>
          <button
            onClick={handleModalClose}
            aria-label="Đóng"
            className="text-gray-400 hover:text-gray-600 dark:hover:text-gray-200 text-lg p-1 rounded-lg hover:bg-gray-100 dark:hover:bg-gray-700 transition"
          >
            ✕
          </button>
        </div>

        {message && (
          <div
            className={`p-3 rounded-lg text-sm border flex items-center justify-between ${
              message.type === "success"
                ? "bg-green-50 text-green-800 dark:bg-green-900/30 dark:text-green-300 border-green-200 dark:border-green-800"
                : "bg-red-50 text-red-800 dark:bg-red-900/30 dark:text-red-300 border-red-200 dark:border-red-800"
            }`}
          >
            <span>{message.text}</span>
            <button onClick={() => setMessage(null)} className="text-xs hover:underline ml-2">
              Đóng
            </button>
          </div>
        )}

        {/* Security Profile Overview */}
        <div className="bg-gray-50 dark:bg-gray-900/40 p-4 rounded-xl border border-gray-200 dark:border-gray-700 space-y-2">
          <h4 className="text-xs font-bold uppercase tracking-wider text-gray-500 dark:text-gray-400">
            Thông Tin Phiên & Định Danh
          </h4>
          {isLoading ? (
            <div className="text-xs text-gray-400 py-2">Đang tải hồ sơ...</div>
          ) : profile ? (
            <div className="grid grid-cols-2 gap-3 text-xs">
              <div>
                <span className="text-gray-500 dark:text-gray-400">Tài khoản:</span>{" "}
                <strong className="text-gray-900 dark:text-white font-mono">@{profile.username}</strong>
              </div>
              <div>
                <span className="text-gray-500 dark:text-gray-400">Tên hiển thị:</span>{" "}
                <strong className="text-gray-900 dark:text-white">{profile.displayName}</strong>
              </div>
              <div>
                <span className="text-gray-500 dark:text-gray-400">Auth Version:</span>{" "}
                <span className="inline-flex px-1.5 py-0.5 rounded bg-blue-100 text-blue-800 dark:bg-blue-900/40 dark:text-blue-300 font-mono">
                  v{profile.authVersion}
                </span>
              </div>
              <div>
                <span className="text-gray-500 dark:text-gray-400">Phiên đang hoạt động:</span>{" "}
                <span className="inline-flex px-1.5 py-0.5 rounded bg-emerald-100 text-emerald-800 dark:bg-emerald-900/40 dark:text-emerald-300 font-semibold">
                  {profile.activeSessionCount} phiên
                </span>
              </div>
              {user?.accountType !== "PlatformAdmin" && (
                <>
                  <div className="col-span-2 sm:col-span-1">
                    <span className="text-gray-500 dark:text-gray-400">Email khôi phục:</span>{" "}
                    {profile.email ? (
                      <strong className="text-gray-900 dark:text-white break-all">{profile.email}</strong>
                    ) : (
                      <span className="inline-flex px-1.5 py-0.5 rounded bg-amber-100 text-amber-800 dark:bg-amber-900/40 dark:text-amber-300 font-medium">
                        Chưa cập nhật
                      </span>
                    )}
                  </div>
                  {profile.phone && (
                    <div className="col-span-2 sm:col-span-1">
                      <span className="text-gray-500 dark:text-gray-400">SĐT cá nhân:</span>{" "}
                      <strong className="text-gray-900 dark:text-white">{profile.phone}</strong>
                    </div>
                  )}
                </>
              )}
            </div>
          ) : profileError ? <div role="alert" className="text-xs text-red-700 dark:text-red-300">Không tải được thông tin bảo mật. <button type="button" className="underline" onClick={() => void refetch()}>Thử lại</button></div> : null}
        </div>

        {isPasswordRecovery && (
          <div className="p-3 rounded-lg text-xs sm:text-sm border bg-emerald-50 text-emerald-900 dark:bg-emerald-900/30 dark:text-emerald-200 border-emerald-200 dark:border-emerald-800">
            Xác nhận liên kết khôi phục thành công! Bạn đã đăng nhập vào tài khoản — hãy đặt mật khẩu mới để tiếp tục sử dụng hệ thống.
          </div>
        )}

        {/* CenterManager Recovery Contact Form */}
        {showRecoveryContactForm && (
          <form onSubmit={handleContactSubmit} className="space-y-3 border-t border-gray-200 dark:border-gray-700 pt-4">
            <div>
              <h4 className="text-xs font-bold uppercase tracking-wider text-gray-500 dark:text-gray-400">
                Email & SĐT Khôi Phục Mật Khẩu
              </h4>
              <p className="mt-1 text-xs text-gray-500 dark:text-gray-400">
                Email dùng để nhận liên kết khôi phục khi quên mật khẩu. Mỗi email và SĐT chỉ gắn với 1 tài khoản duy nhất trong trung tâm.
              </p>
            </div>
            <div className="grid gap-3 sm:grid-cols-2">
              <div>
                <label htmlFor="manager-recovery-email" className="mb-1 block text-xs font-semibold text-gray-700 dark:text-gray-300">
                  Email khôi phục *
                </label>
                <input
                  id="manager-recovery-email"
                  type="email"
                  required
                  maxLength={254}
                  value={contactEmail}
                  onChange={(e) => setContactEmailDraft(e.target.value)}
                  placeholder="quanly@trungtam.edu.vn"
                  className="w-full rounded-lg border py-2 px-3 text-sm dark:border-gray-600 dark:bg-gray-700"
                />
                {contactEmailError && (
                  <p className="mt-1 text-xs text-red-600 dark:text-red-400">{contactEmailError}</p>
                )}
              </div>
              <div>
                <label htmlFor="manager-recovery-phone" className="mb-1 block text-xs font-semibold text-gray-700 dark:text-gray-300">
                  SĐT cá nhân (tùy chọn)
                </label>
                <input
                  id="manager-recovery-phone"
                  type="tel"
                  maxLength={32}
                  value={contactPhone}
                  onChange={(e) => setContactPhoneDraft(e.target.value)}
                  placeholder="0912345678 hoặc +84912345678"
                  className="w-full rounded-lg border py-2 px-3 text-sm dark:border-gray-600 dark:bg-gray-700"
                />
                {contactPhoneError && (
                  <p className="mt-1 text-xs text-red-600 dark:text-red-400">{contactPhoneError}</p>
                )}
              </div>
            </div>
            <div className="flex justify-end pt-1">
              <button
                type="submit"
                disabled={updateContactMutation.isPending || !!contactEmailError || !!contactPhoneError || !contactEmail.trim()}
                className="px-4 py-2 text-xs font-medium text-white bg-indigo-600 hover:bg-indigo-700 rounded-lg disabled:opacity-50 transition-colors"
              >
                {updateContactMutation.isPending ? "Đang lưu..." : "Lưu thông tin khôi phục"}
              </button>
            </div>
          </form>
        )}

        {/* Change Password Form */}
        <form onSubmit={handleChangePasswordSubmit} className="space-y-3 pt-2">
          <h4 className="text-xs font-bold uppercase tracking-wider text-gray-500 dark:text-gray-400">
            {isPasswordRecovery ? "Tạo Mật Khẩu Mới" : "Đổi Mật Khẩu Cá Nhân"}
          </h4>
          {!isPasswordRecovery && (
            <SecurityPasswordField label="Mật khẩu hiện tại" current value={currentPassword} onChange={setCurrentPassword} />
          )}
          <div className="grid gap-3 sm:grid-cols-2">
            <SecurityPasswordField label="Mật khẩu mới (≥12 ký tự)" value={newPassword} onChange={setNewPassword} />
            <SecurityPasswordField label="Xác nhận mật khẩu mới" value={confirmPassword} onChange={setConfirmPassword} />
          </div>
          <div className="flex justify-end pt-1">
            <button
              type="submit"
              disabled={changePasswordMutation.isPending}
              className="px-4 py-2 text-xs font-medium text-white bg-blue-600 hover:bg-blue-700 rounded-lg disabled:opacity-50 transition-colors"
            >
              {changePasswordMutation.isPending
                ? "Đang xử lý..."
                : isPasswordRecovery
                ? "Lưu mật khẩu mới"
                : "Cập nhật mật khẩu"}
            </button>
          </div>
        </form>

        {/* Revoke All Sessions Form */}
        {!user?.mustChangePassword && (
        <div className="border-t border-gray-200 dark:border-gray-700 pt-4 space-y-3">
          <h4 className="text-xs font-bold uppercase tracking-wider text-red-600 dark:text-red-400">
            Thu Hồi Toàn Bộ Phiên Đăng Nhập
          </h4>
          <p className="text-xs text-gray-500 dark:text-gray-400">
            Thao tác này thu hồi toàn bộ phiên đăng nhập của tài khoản, bao gồm phiên hiện tại. Bạn sẽ cần đăng nhập lại trên các thiết bị.
          </p>
          <form onSubmit={handleRevokeSessionsSubmit} className="space-y-3">
            <div>
              <label className="block text-xs font-semibold text-gray-700 dark:text-gray-300 mb-1">
                Lý do thu hồi (tùy chọn)
              </label>
              <input
                type="text"
                placeholder="VD: Chủ động thu hồi sau khi sử dụng thiết bị công cộng"
                value={revokeReason}
                onChange={(e) => setRevokeReason(e.target.value)}
                className="w-full px-3 py-2 text-sm border rounded-lg dark:bg-gray-700 dark:border-gray-600"
              />
            </div>
            <div className="flex justify-end">
              <button
                type="submit"
                disabled={revokeSessionsMutation.isPending}
                className="px-4 py-2 text-xs font-medium text-white bg-red-600 hover:bg-red-700 rounded-lg disabled:opacity-50 transition-colors"
              >
                {revokeSessionsMutation.isPending ? "Đang thu hồi..." : "Thu hồi toàn bộ phiên và đăng xuất"}
              </button>
            </div>
          </form>
        </div>)}
      </div>
    </div>
  );
};
