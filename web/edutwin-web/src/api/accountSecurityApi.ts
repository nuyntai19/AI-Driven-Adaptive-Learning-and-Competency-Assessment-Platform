import { httpClient } from "./httpClient";
import type { CompletePasswordRecoveryRequest } from "../types/auth";
import type {
  PlatformSecurityProfile,
  PlatformChangePasswordRequest,
  PlatformRevokeSessionsRequest,
  UpdateAccountContactRequest,
} from "../types/platform";

export const accountSecurityApi = {
  getSecurityProfile: async () => (await httpClient.get<{ data: PlatformSecurityProfile }>("/account/me/security")).data.data,
  updateContact: async (request: UpdateAccountContactRequest) =>
    (await httpClient.put<{ data: { email?: string | null; phone?: string | null; rowVersion: string; message: string } }>("/account/me/contact", request)).data.data,
  changePassword: async (request: PlatformChangePasswordRequest) =>
    (await httpClient.post<{ data: { success: boolean; message: string } }>("/account/me/change-password", request)).data.data,
  completePasswordRecovery: async (request: CompletePasswordRecoveryRequest) =>
    (await httpClient.post<{ data: { success: boolean; message: string } }>("/account/me/complete-password-recovery", request)).data.data,
  revokeSessions: async (request?: PlatformRevokeSessionsRequest) =>
    (await httpClient.post<{ data: { success: boolean; message: string } }>("/account/me/revoke-sessions", request ?? {})).data.data,
};
