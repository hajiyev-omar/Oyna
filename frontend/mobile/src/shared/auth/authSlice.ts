import { createSlice, type PayloadAction } from "@reduxjs/toolkit";
import { useSelector } from "react-redux";
import type { AuthState, Session } from "@/shared/api/types";

const initialState: AuthState = {
  status: "loading",
  user: null,
  token: null,
  isNewUser: false,
};

export const authSlice = createSlice({
  name: "auth",
  initialState,
  reducers: {
    signedIn: (state, action: PayloadAction<Session>): AuthState => ({
      status: "ready",
      user: action.payload.user,
      token: action.payload.accessToken,
      // A token refresh in the middle of filling in the profile must not skip it.
      isNewUser: state.isNewUser || action.payload.isNewUser,
    }),
    signedOut: (): AuthState => ({ ...initialState, status: "ready" }),
    accountBlocked: (): AuthState => ({ ...initialState, status: "blocked" }),
    onboardingFinished: (state) => {
      state.isNewUser = false;
    },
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
  onboardingFinished,
  restoreStarted,
  restoreFailed,
} = authSlice.actions;

export const useAuth = () => useSelector((state: { auth: AuthState }) => state.auth);
