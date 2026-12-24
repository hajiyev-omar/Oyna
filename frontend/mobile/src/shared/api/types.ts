export type Role = "Player" | "Owner" | "Staff" | "CompanyHr" | "Admin";

export interface User {
  id: string;
  phone: string;
  roles: Role[];
}

export interface Session {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  serverTime: string;
  user: User;
  isNewUser: boolean;
}

export interface CodeSent {
  expiresInSeconds: number;
  resendInSeconds: number;
}

export interface Problem {
  code?: string;
  attemptsLeft?: number;
}

export interface AuthState {
  status: "loading" | "error" | "blocked" | "ready";
  user: User | null;
  token: string | null;
  isNewUser: boolean;
}
