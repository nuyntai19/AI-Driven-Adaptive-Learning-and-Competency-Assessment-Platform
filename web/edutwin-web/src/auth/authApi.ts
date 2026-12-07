import { httpClient, publicTransport } from "../api/httpClient";
import { useAuthStore } from "../stores/authStore";
import type { LoginRequest, LoginResponse, CurrentUserResponse, ForgotPasswordRequest } from "../types/auth";
import { clearUserScratchpadDrafts } from "../utils/scratchpadStorage";
import { clearUserAttemptSessionIds } from "../utils/attemptSessionStorage";
import { clearAllLegacyAssignmentDrafts } from "../utils/assignmentDraftStorage";

export const login = async (request: LoginRequest): Promise<void> => {
  const response = await publicTransport.post<LoginResponse>("/auth/login", request);
  const { accessToken, user } = response.data.data;
  useAuthStore.getState().setSession(accessToken, user);
};

/** Platform administrator portal (/admin): the platform tenant is implied server-side. */
export const loginAdmin = async (request: { username: string; password: string }): Promise<void> => {
  const response = await publicTransport.post<LoginResponse>("/auth/admin/login", request);
  const { accessToken, user } = response.data.data;
  useAuthStore.getState().setSession(accessToken, user);
};

export const requestPasswordRecovery = async (
  request: ForgotPasswordRequest
): Promise<{ success: boolean; message: string }> => {
  const response = await publicTransport.post<{ data: { success: boolean; message: string } }>(
    "/auth/password-recovery/request",
    request
  );
  return response.data.data;
};

export const confirmPasswordRecovery = async (token: string): Promise<void> => {
  const response = await publicTransport.post<LoginResponse>("/auth/password-recovery/confirm", { token });
  const { accessToken, user } = response.data.data;
  useAuthStore.getState().setSession(accessToken, user);
};

export const refreshSession = async (): Promise<void> => {
  const response = await publicTransport.post<LoginResponse>("/auth/refresh");
  const { accessToken, user } = response.data.data;
  useAuthStore.getState().setSession(accessToken, user);
};

export const getCurrentUser = async (): Promise<void> => {
  const response = await httpClient.get<CurrentUserResponse>("/auth/me");
  useAuthStore.getState().updateCurrentUser(response.data.data);
};

export const logout = async (): Promise<void> => {
  const user = useAuthStore.getState().user;
  try {
    await publicTransport.post("/auth/logout");
  } finally {
    if (user) {
      try {
        await clearUserScratchpadDrafts(user.centerId, user.userId);
      } catch {
        // Session invalidation must still succeed even if browser storage is unavailable.
      }
      clearUserAttemptSessionIds(user.centerId, user.userId);
    }
    clearAllLegacyAssignmentDrafts();
    useAuthStore.getState().clearSession();
  }
};

export const bootstrapSession = async (): Promise<void> => {
  try {
    await refreshSession();
    await getCurrentUser();
  } catch {
    useAuthStore.getState().clearSession();
  }
};
