import { restoreStarted } from "@/shared/auth/authSlice";
import { getRefreshToken } from "@/shared/lib/refreshToken";
import { hasUnsentEntries } from "@/shared/scanner/offlineWork";
import type { AppDispatch } from "@/store/store";
import {
  baseApi,
  endSession,
  handleBlocked,
  refresh,
  sendRequest,
  startSession,
  waitForRefresh,
} from "./baseApi";
import type { CodeSent, Session } from "./types";

export const authApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    requestCode: build.mutation<CodeSent, string>({
      query: (phone) => ({ url: "/auth/otp", method: "POST", body: { phone } }),
    }),

    signIn: build.mutation<null, { phone: string; code: string }>({
      queryFn: async (form, api) => {
        const body = { ...form, client: "mobile" };
        const { data, error } = await sendRequest(
          { url: "/auth/otp/verify", method: "POST", body },
          api,
          {},
        );
        if (error) {
          await handleBlocked(api, error);
          return { error };
        }
        await startSession(api, data as Session);
        return { data: null };
      },
    }),

    signOut: build.mutation<null, void>({
      queryFn: async (_, api) => {
        await waitForRefresh();
        // Entries that were made without internet would be lost with this session.
        if (await (api.dispatch as AppDispatch)(hasUnsentEntries())) {
          return {
            error: {
              status: "CUSTOM_ERROR",
              error: "Unsent entries",
              data: { code: "Client.UnsentEntries" },
            },
          };
        }
        const refreshToken = await getRefreshToken();
        const { error } = await sendRequest(
          { url: "/auth/logout", method: "POST", body: { refreshToken } },
          api,
          {},
        );
        if (error) return { error };
        await endSession(api);
        api.dispatch(baseApi.util.resetApiState());
        return { data: null };
      },
    }),

    restoreSession: build.mutation<null, void>({
      queryFn: async (_, api) => {
        api.dispatch(restoreStarted());
        await refresh(api);
        return { data: null };
      },
    }),
  }),
});

export const {
  useRequestCodeMutation,
  useSignInMutation,
  useSignOutMutation,
  useRestoreSessionMutation,
} = authApi;
