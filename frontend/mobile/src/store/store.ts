import { configureStore } from "@reduxjs/toolkit";
import { authApi } from "@/shared/api/authApi";
import { baseApi } from "@/shared/api/baseApi";
import { authSlice } from "@/shared/auth/authSlice";
import { filtersSlice } from "@/shared/fields/filtersSlice";

export const store = configureStore({
  reducer: {
    auth: authSlice.reducer,
    filters: filtersSlice.reducer,
    [baseApi.reducerPath]: baseApi.reducer,
  },
  middleware: (getDefault) => getDefault().concat(baseApi.middleware),
});

export type AppDispatch = typeof store.dispatch;

store.dispatch(authApi.endpoints.restoreSession.initiate());
