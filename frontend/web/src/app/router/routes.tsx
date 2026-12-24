import type { RouteObject } from "react-router";
import MainLayout from "@/app/layouts/mainLayout/index";
import AuthLayout from "../layouts/authLayout";
import OwnerLoginPage from "@/pages/auth/owner";
import NotFoundPage from "@/pages/notFound";

export const routes: RouteObject[] = [
  {
    path: "/",
    Component: MainLayout,
    children: [
      // {
      //   index: true,
      //   Component: HomePage,
      // },
    ],
  },
  {
    Component: AuthLayout,
    children: [{ path: "/owner/login", Component: OwnerLoginPage }],
  },
  { path: "*", Component: NotFoundPage },
];