import { Provider } from "react-redux";
import { RouterProvider } from "react-router/dom";
import { router } from "@/app/router/router";
import { store } from "@/app/store/store";

export default function AppProviders() {
  return (
    <Provider store={store}>
      <RouterProvider router={router} />
    </Provider>
  );
}
