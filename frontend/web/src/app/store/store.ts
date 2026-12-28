import { configureStore } from "@reduxjs/toolkit";
import { setupListeners } from "@reduxjs/toolkit/query";
import { authApi, otherTabs } from "@/shared/api/authApi";
import { baseApi } from "@/shared/api/baseApi";
import { authSlice, signedOut } from "@/shared/auth/authSlice";

export const store = configureStore({
  reducer: { auth: authSlice.reducer, [baseApi.reducerPath]: baseApi.reducer },
  middleware: (getDefault) => getDefault().concat(baseApi.middleware),
});

// Lets queries read again when the window gets focus.
setupListeners(store.dispatch);

otherTabs.onmessage = () => store.dispatch(signedOut());
store.dispatch(authApi.endpoints.restoreSession.initiate());
