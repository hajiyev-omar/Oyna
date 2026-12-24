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

export type ApiResult =
  { data: unknown; error?: undefined } | { data?: undefined; error: ApiError };

export interface AuthState {
  status: "loading" | "error" | "ready";
  user: User | null;
  token: string | null;
}

export interface Dashboard {
  bookingsToday: number;
  bookingsBefore: number;
  turnover: number;
  turnoverBefore: number;
  activeFields: number;
  activeFieldsBefore: number;
  bookingsPerDay: number[];
  fieldRequests: number;
  companyRequests: number;
  disputes: number;
  forumReports: number;
  smsSent: number;
  smsConfirmed: number;
  smsCost: number;
  smsBudget: number;
}

export interface FieldRequest {
  id: string;
  kind: "New" | "Change";
  status: "Pending" | "Approved" | "Rejected";
  company: string;
  complex: string;
  fieldsCount: number;
  district: string;
  sentAt: string;
  address: string;
  director: string;
  taxId: string;
  taxIdFound: boolean;
  photosCount: number;
  documents: FieldDocument[];
}

export interface FieldDocument {
  type: "registration" | "directorId" | "lease";
  fileName: string | null;
}

export interface FieldRequestDecision {
  id: string;
  status: "Approved" | "Rejected";
  reason?: string;
  message?: string;
}
