import { createSlice, type PayloadAction } from "@reduxjs/toolkit";
import { useSelector } from "react-redux";
import type { AuthState, Session } from "@/shared/api/types";

const initialState: AuthState = {
  status: "loading",
  user: null,
  token: null,
};

export const authSlice = createSlice({
  name: "auth",
  initialState,
  reducers: {
    signedIn: (_, action: PayloadAction<Session>): AuthState => ({
      status: "ready",
      user: action.payload.user,
      token: action.payload.accessToken,
    }),
    signedOut: (): AuthState => ({ ...initialState, status: "ready" }),
    accountBlocked: (): AuthState => ({ ...initialState, status: "blocked" }),
    restoreStarted: (state) => {
      state.status = "loading";
    },
    restoreFailed: (state) => {
      // A lost connection must not throw a signed-in user out of the screen.
      if (!state.user) state.status = "error";
    },
  },
});

export const {
  signedIn,
  signedOut,
  accountBlocked,
  restoreStarted,
  restoreFailed,
} = authSlice.actions;

export const useAuth = () => useSelector((state: { auth: AuthState }) => state.auth);
