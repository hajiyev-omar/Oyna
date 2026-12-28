import { createSlice, type PayloadAction } from "@reduxjs/toolkit";
import { useSelector } from "react-redux";
import type { AuthState, Session } from "@/shared/api/types";

const initialState: AuthState = { status: "loading", user: null, token: null };

export const authSlice = createSlice({
  name: "auth",
  initialState,
  reducers: {
    signedIn: (_, action: PayloadAction<Session>): AuthState => ({
      status: "ready",
      user: action.payload.user,
      token: action.payload.accessToken,
    }),
    signedOut: (): AuthState => ({ status: "ready", user: null, token: null }),
    restoreStarted: (state) => {
      state.status = "loading";
    },
    restoreFailed: (state) => {
      state.status = "error";
    },
  },
});

export const { signedIn, signedOut, restoreStarted, restoreFailed } = authSlice.actions;

export const useAuth = () => useSelector((state: { auth: AuthState }) => state.auth);
