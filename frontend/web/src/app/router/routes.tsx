import { Navigate, type RouteObject } from "react-router";
import AdminLayout from "@/app/layouts/adminLayout";
import { RequireRole } from "@/app/router/RequireRole";
import AdminDashboardPage from "@/pages/admin/dashboard";
import AdminPlaceholderPage from "@/pages/admin/placeholder";
import AdminLoginPage from "@/pages/auth/admin";
import NotFoundPage from "@/pages/notFound";

const adminPages: RouteObject[] = [
  { path: "/admin", element: <AdminDashboardPage /> },
  { path: "/admin/field-requests", element: <AdminPlaceholderPage title="admin.nav.fieldRequests" /> },
  { path: "/admin/fields", element: <AdminPlaceholderPage title="admin.nav.fields" /> },
  { path: "/admin/company-requests", element: <AdminPlaceholderPage title="admin.nav.companyRequests" /> },
  { path: "/admin/users", element: <AdminPlaceholderPage title="admin.nav.users" /> },
  { path: "/admin/disputes", element: <AdminPlaceholderPage title="admin.nav.disputes" /> },
  { path: "/admin/championships", element: <AdminPlaceholderPage title="admin.nav.championships" /> },
  { path: "/admin/forum-reports", element: <AdminPlaceholderPage title="admin.nav.forumReports" /> },
  { path: "/admin/settings", element: <AdminPlaceholderPage title="admin.nav.settings" /> },
];

export const routes: RouteObject[] = [
  { path: "/", element: <Navigate to="/admin" replace /> },
  { path: "/admin/login", element: <AdminLoginPage /> },
  {
    element: <RequireRole role="Admin" loginPath="/admin/login" />,
    children: [{ element: <AdminLayout />, children: adminPages }],
  },
  { path: "*", element: <NotFoundPage /> },
];
