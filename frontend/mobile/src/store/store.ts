import { configureStore } from "@reduxjs/toolkit";
import { authApi } from "@/shared/api/authApi";
import { baseApi } from "@/shared/api/baseApi";
import { authSlice } from "@/shared/auth/authSlice";

export const store = configureStore({
  reducer: { auth: authSlice.reducer, [baseApi.reducerPath]: baseApi.reducer },
  middleware: (getDefault) => getDefault().concat(baseApi.middleware),
});

store.dispatch(authApi.endpoints.restoreSession.initiate());
