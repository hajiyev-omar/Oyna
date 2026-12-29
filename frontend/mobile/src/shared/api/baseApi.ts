import {
  createApi,
  fetchBaseQuery,
  type BaseQueryApi,
  type BaseQueryFn,
  type FetchArgs,
  type FetchBaseQueryError,
} from "@reduxjs/toolkit/query/react";
import { accountBlocked, restoreFailed, signedIn, signedOut } from "@/shared/auth/authSlice";
import { API_URL } from "@/shared/lib/apiUrl";
import { deleteRefreshToken, getRefreshToken, saveRefreshToken } from "@/shared/lib/refreshToken";
import { deleteTickets } from "@/shared/lib/savedTickets";
import { deleteDay } from "@/shared/scanner/savedWork";
import type { AuthState, Problem, Session } from "./types";

const getToken = (state: unknown) => (state as { auth: AuthState }).auth.token;

// Sends a request as is. Only sign-in, sign-out and refresh use it directly.
export const sendRequest = fetchBaseQuery({
  baseUrl: `${API_URL}/api/v1`,
  timeout: 30000,
  // The server wants a list as a repeated name: amenities=Shower&amenities=Parking
  paramsSerializer: (params) => {
    const query = new URLSearchParams();
    for (const [name, value] of Object.entries(params)) {
      for (const item of [value].flat()) {
        if (item !== undefined) query.append(name, String(item));
      }
    }
    return query.toString();
  },
  prepareHeaders: (headers, { getState }) => {
    const token = getToken(getState());
    if (token) headers.set("Authorization", `Bearer ${token}`);
  },
});

export async function startSession(api: BaseQueryApi, session: Session) {
  await saveRefreshToken(session.refreshToken);
  api.dispatch(signedIn(session));
}

export async function endSession(api: BaseQueryApi) {
  await deleteRefreshToken();
  await deleteTickets().catch(() => {});
  await deleteDay().catch(() => {});
  api.dispatch(signedOut());
}

// Returns true when the server says that the account is blocked.
export async function handleBlocked(api: BaseQueryApi, error: FetchBaseQueryError) {
  if ((error.data as Problem | undefined)?.code !== "Identity.UserBlocked") return false;
  await deleteRefreshToken();
  await deleteTickets().catch(() => {});
  await deleteDay().catch(() => {});
  api.dispatch(accountBlocked());
  return true;
}

async function refreshSession(api: BaseQueryApi) {
  const refreshToken = await getRefreshToken();
  if (!refreshToken) return endSession(api);

  const { data, error } = await sendRequest(
    { url: "/auth/refresh", method: "POST", body: { refreshToken } },
    api,
    {},
  );
  if (!error) return startSession(api, data as Session);
  if (await handleBlocked(api, error)) return;
  if (error.status === 401 || error.status === 403) return endSession(api);
  api.dispatch(restoreFailed());
}

// The refresh token works only once, so parallel requests share one refresh.
let refreshing: Promise<void> | null = null;

export function refresh(api: BaseQueryApi) {
  refreshing ??= refreshSession(api).finally(() => {
    refreshing = null;
  });
  return refreshing;
}

export const waitForRefresh = () => refreshing;

const baseQuery: BaseQueryFn<string | FetchArgs, unknown, FetchBaseQueryError> = async (
  args,
  api,
  options,
) => {
  const token = getToken(api.getState());
  const result = await sendRequest(args, api, options);
  if (result.error?.status !== 401 || !token) return result;

  // Another request may have refreshed the token while this one was waiting.
  if (getToken(api.getState()) === token) await refresh(api);

  const newToken = getToken(api.getState());
  return newToken && newToken !== token ? sendRequest(args, api, options) : result;
};

export const baseApi = createApi({
  baseQuery,
  tagTypes: [
    "Profile",
    "Hours",
    "Matches",
    "Friends",
    "Teams",
    "Championships",
    "Ticket",
    "Scanner",
  ],
  endpoints: () => ({}),
});
