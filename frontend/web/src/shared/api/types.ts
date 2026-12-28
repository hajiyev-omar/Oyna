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

// A section is null when the server could not count it.
export interface Dashboard {
  bookings: {
    today: number;
    todayChangePercent: number | null;
    monthTurnoverMinor: number;
    turnoverChangePercent: number | null;
    days: { date: string; count: number }[];
  } | null;
  fields: {
    active: number;
    activeChange: number;
    waitingApplications: number;
  } | null;
  companies: { waitingApplications: number } | null;
  disputes: { open: number } | null;
  forum: { openComplaints: number } | null;
  sms: { sent: number; confirmed: number } | null;
}

export type FieldRequestStatus = "Submitted" | "Approved" | "Rejected";

export interface FieldRequestItem {
  id: string;
  number: number;
  status: FieldRequestStatus;
  companyName: string;
  complexName: string;
  district: string;
  fieldCount: number;
  documentCount: number;
  submittedAt: string;
}

export interface FieldRequestList {
  items: FieldRequestItem[];
  total: number;
  averageReviewHours: number | null;
}

export interface FieldRequest {
  id: string;
  number: number;
  status: FieldRequestStatus;
  submittedAt: string;
  form: {
    companyName: string;
    voen: string;
    directorName: string;
    address: string;
    district: string;
  };
  documents: FieldRequestFile[];
  photos: FieldRequestFile[];
}

export interface FieldRequestFile {
  id: string;
  kind: "Registration" | "DirectorId" | "Lease" | "Photo";
  name: string;
}

export interface FieldRequestReject {
  id: string;
  reason: string;
  message: string;
}

export type ComplexStatus = "Active" | "Hidden";

export interface Complex {
  id: string;
  name: string;
  companyName: string;
  fieldCount: number;
  status: ComplexStatus;
  // null for a hidden complex: until an admin shows it again
  hiddenUntil: string | null;
  hideReason: string | null;
}

export interface ComplexList {
  items: Complex[];
  total: number;
  fieldTotal: number;
}

export interface ComplexFilter {
  search?: string;
  status?: ComplexStatus;
}

export interface ComplexShow {
  id: string;
  reason: string;
}

export interface ComplexHide extends ComplexShow {
  days: number | null;
}
