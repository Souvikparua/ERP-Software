/** Mirrors SmartERP.Common.Models.ApiResponse<T>. Every endpoint returns this shape. */
export interface ApiResponse<T = unknown> {
  success: boolean;
  message: string;
  /** Keyed by camelCase property name, so it binds straight onto a Reactive Form control. */
  errors?: Record<string, string[]>;
  traceId?: string;
  data?: T;
}

/** Mirrors SmartERP.Common.Models.PagedResult<T>. */
export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export interface LoginRequest {
  userNameOrEmail: string;
  password: string;
}

export interface AuthenticatedUser {
  id: string;
  userName: string;
  email: string;
  fullName: string;
  employeeId: string | null;
  roles: string[];
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  refreshToken: string;
  refreshTokenExpiresAtUtc: string;
  user: AuthenticatedUser;
}

/** Matches SmartERP.Common.Constants.ErpRoles exactly, case included. */
export const ErpRoles = {
  Admin: 'Admin',
  HR: 'HR',
  Sales: 'Sales',
  Inventory: 'Inventory',
  Employee: 'Employee',
} as const;

export type ErpRole = (typeof ErpRoles)[keyof typeof ErpRoles];

/**
 * Stable error codes the server sends on a 422. Branch on these, never on `message` -
 * the message is free to change or be translated.
 */
export const ErrorCodes = {
  InvalidCredentials: 'INVALID_CREDENTIALS',
  AccountLocked: 'ACCOUNT_LOCKED',
  AccountDeactivated: 'ACCOUNT_DEACTIVATED',
  RefreshTokenReplayed: 'REFRESH_TOKEN_REPLAYED',
  RefreshTokenExpired: 'REFRESH_TOKEN_EXPIRED',
  RefreshTokenRevoked: 'REFRESH_TOKEN_REVOKED',
} as const;
