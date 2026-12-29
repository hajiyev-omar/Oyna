import { configureStore } from "@reduxjs/toolkit";
import { authApi } from "@/shared/api/authApi";
import { baseApi } from "@/shared/api/baseApi";
import { authSlice } from "@/shared/auth/authSlice";
import { offlineSlice } from "@/shared/scanner/offlineSlice";
import { readSavedWork } from "@/shared/scanner/offlineWork";
import { filtersSlice } from "@/shared/fields/filtersSlice";

export const store = configureStore({
  reducer: {
    auth: authSlice.reducer,
    filters: filtersSlice.reducer,
    offline: offlineSlice.reducer,
    [baseApi.reducerPath]: baseApi.reducer,
  },
  middleware: (getDefault) => getDefault().concat(baseApi.middleware),
});

export type AppDispatch = typeof store.dispatch;

store.dispatch(readSavedWork());
store.dispatch(authApi.endpoints.restoreSession.initiate());
