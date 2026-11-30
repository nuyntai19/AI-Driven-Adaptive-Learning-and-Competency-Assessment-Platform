import { httpClient } from "./httpClient";
import type {
  AuthorizationAuditQueryParams,
  AuthorizationAuditResponse,
  AuthorizationRoleListResponse,
  AuthorizationRoleQueryParams,
  AuthorizationRoleResponse,
  AuthorizationUserListResponse,
  AuthorizationUserQueryParams,
  CreateAuthorizationRoleRequest,
  PermissionListResponse,
  ReplaceRolePermissionsRequest,
  ReplaceUserRolesRequest,
  UpdateAuthorizationRoleRequest,
  UserAuthorizationResponse,
} from "../types/authorization";

export const authorizationApi = {
  listPermissions: async (): Promise<PermissionListResponse> => {
    const fetchPage = (page: number) => httpClient.get<PermissionListResponse>(
      "/authorization/permissions",
      { params: { page, pageSize: 100, status: "Active" } },
    );
    const { data: first } = await fetchPage(1);
    const data = [...first.data];
    for (let page = 2; page <= first.meta.totalPages; page++) {
      data.push(...(await fetchPage(page)).data.data);
    }
    return { ...first, data };
  },

  listRoles: async (
    params?: AuthorizationRoleQueryParams,
  ): Promise<AuthorizationRoleListResponse> => {
    const response = await httpClient.get<AuthorizationRoleListResponse>(
      "/authorization/roles",
      { params: { page: 1, pageSize: 20, ...params } },
    );
    return response.data;
  },

  listUsers: async (
    params?: AuthorizationUserQueryParams,
  ): Promise<AuthorizationUserListResponse> => {
    const response = await httpClient.get<AuthorizationUserListResponse>(
      "/authorization/users",
      { params: { page: 1, pageSize: 20, ...params } },
    );
    return response.data;
  },

  getRole: async (roleId: string): Promise<AuthorizationRoleResponse> => {
    const response = await httpClient.get<AuthorizationRoleResponse>(
      `/authorization/roles/${roleId}`,
    );
    return response.data;
  },

  createRole: async (
    request: CreateAuthorizationRoleRequest,
  ): Promise<AuthorizationRoleResponse> => {
    const response = await httpClient.post<AuthorizationRoleResponse>(
      "/authorization/roles",
      request,
    );
    return response.data;
  },

  updateRole: async (
    roleId: string,
    request: UpdateAuthorizationRoleRequest,
  ): Promise<AuthorizationRoleResponse> => {
    const response = await httpClient.patch<AuthorizationRoleResponse>(
      `/authorization/roles/${roleId}`,
      request,
    );
    return response.data;
  },

  replaceRolePermissions: async (
    roleId: string,
    request: ReplaceRolePermissionsRequest,
  ): Promise<AuthorizationRoleResponse> => {
    const response = await httpClient.put<AuthorizationRoleResponse>(
      `/authorization/roles/${roleId}/permissions`,
      request,
    );
    return response.data;
  },

  getUserAuthorization: async (
    userId: string,
  ): Promise<UserAuthorizationResponse> => {
    const response = await httpClient.get<UserAuthorizationResponse>(
      `/authorization/users/${userId}/roles`,
    );
    return response.data;
  },

  replaceUserRoles: async (
    userId: string,
    request: ReplaceUserRolesRequest,
  ): Promise<UserAuthorizationResponse> => {
    const response = await httpClient.put<UserAuthorizationResponse>(
      `/authorization/users/${userId}/roles`,
      request,
    );
    return response.data;
  },

  listAudit: async (
    params?: AuthorizationAuditQueryParams,
  ): Promise<AuthorizationAuditResponse> => {
    const response = await httpClient.get<AuthorizationAuditResponse>(
      "/authorization/audit",
      { params: { page: 1, pageSize: 20, ...params } },
    );
    return response.data;
  },
};
