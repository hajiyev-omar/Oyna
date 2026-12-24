import { restoreStarted, signedIn, signedOut } from "@/shared/auth/authSlice";
import { baseApi, getToken, refresh, withLock } from "./baseApi";
import { sendRequest } from "./http";
import type { CodeSent, Session } from "./types";

export const otherTabs = new BroadcastChannel("oyna-auth");

export const authApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    requestCode: build.mutation<CodeSent, string>({
      query: (phone) => ({ url: "/auth/otp", method: "POST", data: { phone } }),
    }),

    signIn: build.mutation<null, { phone: string; code: string }>({
      queryFn: (form, api) =>
        withLock(async () => {
          const body = { ...form, client: "web" };
          const { data, error } = await sendRequest({ url: "/auth/otp/verify", method: "POST", data: body });
          if (error) return { error };
          api.dispatch(signedIn(data as Session));
          return { data: null };
        }),
    }),

    signOut: build.mutation<null, void>({
      queryFn: (_, api) =>
        withLock(async () => {
          const { error } = await sendRequest({ url: "/auth/logout", method: "POST" });
          if (error) return { error };
          api.dispatch(signedOut());
          api.dispatch(baseApi.util.resetApiState());
          otherTabs.postMessage("signed-out");
          return { data: null };
        }),
    }),

    restoreSession: build.mutation<null, void>({
      queryFn: async (_, api) => {
        api.dispatch(restoreStarted());
        await refresh(api, getToken(api));
        return { data: null };
      },
    }),
  }),
});

export const { useRequestCodeMutation, useSignInMutation, useSignOutMutation, useRestoreSessionMutation } = authApi;
