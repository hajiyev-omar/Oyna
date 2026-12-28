import { createApi, type BaseQueryApi, type BaseQueryFn } from "@reduxjs/toolkit/query/react";
import type { AxiosRequestConfig } from "axios";
import { restoreFailed, signedIn, signedOut } from "@/shared/auth/authSlice";
import { sendRequest } from "./http";
import type { ApiError, AuthState, Session } from "./types";

export function getToken(api: BaseQueryApi) {
  const state = api.getState() as { auth: AuthState };
  return state.auth.token;
}

export function withLock<T>(work: () => Promise<T>) {
  return navigator.locks.request("oyna-auth", work);
}

export function refresh(api: BaseQueryApi, oldToken: string | null) {
  return withLock(async () => {
    if (getToken(api) !== oldToken) return;

    const { data, error } = await sendRequest({ url: "/auth/refresh", method: "POST" });
    if (!error) api.dispatch(signedIn(data as Session));
    else if (error.status === 401 || error.status === 403) api.dispatch(signedOut());
    else api.dispatch(restoreFailed());
  });
}

const baseQuery: BaseQueryFn<AxiosRequestConfig, unknown, ApiError> = async (config, api) => {
  const token = getToken(api);
  const result = await sendRequest(config, token);
  if (result.error?.status !== 401) return result;

  await refresh(api, token);
  const newToken = getToken(api);
  return newToken ? sendRequest(config, newToken) : result;
};

export const baseApi = createApi({
  baseQuery,
  tagTypes: ["Dashboard", "FieldRequests", "Complexes", "CompanyRequests", "Users", "Disputes", "Forum", "Settings", "Championships", "MyApplication", "MyCompanyApplication", "Staff"],
  endpoints: () => ({}),
});
