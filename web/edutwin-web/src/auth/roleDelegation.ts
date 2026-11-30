import type { AuthorizationRoleDto, PermissionDto } from "../types/authorization";

// Mirrors ReplaceRolePermissionsUseCase. Delegating an academic permission
// is not the same as holding permission to perform that academic action.
export function evaluateRoleGrant(role: AuthorizationRoleDto | null | undefined, permission: PermissionDto,
  owned: ReadonlySet<string>, selectedPermissions: readonly string[], canManage: boolean) {
  const isOwnerByActor = owned.has(permission.permissionCode);
  const isActive = permission.status === "Active";
  const isDelegable = permission.isDelegable && !permission.permissionCode.toLowerCase().startsWith("platform.");
  const isCompatible = !!role && role.accountType !== "PlatformAdmin" && permission.allowedAccountTypes.includes(role.accountType);
  const isOutOfScope = role?.accountType === "CenterManager" && !isOwnerByActor;
  return { isOwnerByActor, isActive, isDelegable, isCompatible, isOutOfScope,
    isAssigned: selectedPermissions.includes(permission.permissionCode),
    canToggle: canManage && role?.status === "Active" && !role.isSystemRole && isActive && isDelegable && isCompatible && !isOutOfScope };
}
