export type Role = "Player" | "Owner" | "Staff" | "CompanyHr" | "Admin";

export interface User {
  id: string;
  phone: string;
  roles: Role[];
}

export interface Session {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshTokenExpiresAt: string;
  serverTime: string;
  user: User;
  isNewUser: boolean;
}

export interface CodeSent {
  expiresInSeconds: number;
  resendInSeconds: number;
}

export interface ApiError {
  status: number | null;
  data?: { code?: string; attemptsLeft?: number };
}
