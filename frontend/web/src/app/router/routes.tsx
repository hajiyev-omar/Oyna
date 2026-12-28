import { Navigate, type RouteObject } from "react-router";
import AdminLayout from "@/app/layouts/adminLayout";
import OwnerLayout from "@/app/layouts/ownerLayout";
import { RequireRole } from "@/app/router/RequireRole";
import AdminDashboardPage from "@/pages/admin/dashboard";
import ChampionshipsPage from "@/pages/admin/championships";
import ChampionshipPage from "@/pages/admin/championships/details";
import EditChampionshipPage from "@/pages/admin/championships/edit";
import AdminLoginPage from "@/pages/auth/admin";
import OwnerLoginPage from "@/pages/auth/owner";
import CompanyPage from "@/pages/company";
import NotFoundPage from "@/pages/notFound";
import OwnerApplicationPage from "@/pages/owner/application";
import StaffPage from "@/pages/owner/staff";
import FieldRequestsPage from "@/pages/admin/fieldRequests";
import FieldRequestPage from "@/pages/admin/fieldRequests/details";
import CompanyRequestsPage from "@/pages/admin/companyRequests";
import ForumReportsPage from "@/pages/admin/forumReports";
import SettingsPage from "@/pages/admin/settings";
import UsersPage from "@/pages/admin/users";
import UserPage from "@/pages/admin/users/details";
import DisputesPage from "@/pages/admin/disputes";
import DisputePage from "@/pages/admin/disputes/details";
import FieldsPage from "@/pages/admin/fields";

const adminPages: RouteObject[] = [
  { path: "/admin", element: <AdminDashboardPage /> },
  {
    path: "/admin/field-requests",
    element: <FieldRequestsPage />,
  },
  {
    path: "/admin/field-requests/:id",
    element: <FieldRequestPage />,
  },
  {
    path: "/admin/fields",
    element: <FieldsPage />,
  },
  {
    path: "/admin/company-requests",
    element: <CompanyRequestsPage />,
  },
  {
    path: "/admin/users",
    element: <UsersPage />,
  },
  {
    path: "/admin/users/:id",
    element: <UserPage />,
  },
  {
    path: "/admin/disputes",
    element: <DisputesPage />,
  },
  {
    path: "/admin/disputes/:id",
    element: <DisputePage />,
  },
  {
    path: "/admin/championships",
    element: <ChampionshipsPage />,
  },
  {
    path: "/admin/championships/new",
    element: <EditChampionshipPage />,
  },
  {
    path: "/admin/championships/:id",
    element: <ChampionshipPage />,
  },
  {
    path: "/admin/championships/:id/edit",
    element: <EditChampionshipPage />,
  },
  {
    path: "/admin/forum-reports",
    element: <ForumReportsPage />,
  },
  {
    path: "/admin/settings",
    element: <SettingsPage />,
  },
];

export const routes: RouteObject[] = [
  { path: "/", element: <Navigate to="/admin" replace /> },
  { path: "/admin/login", element: <AdminLoginPage /> },
  {
    element: <RequireRole role="Admin" loginPath="/admin/login" />,
    children: [{ element: <AdminLayout />, children: adminPages }],
  },
  { path: "/owner", element: <Navigate to="/owner/staff" replace /> },
  { path: "/owner/login", element: <OwnerLoginPage /> },
  { path: "/owner/become-partner", element: <OwnerLoginPage isNewPartner /> },
  {
    element: <RequireRole role="Owner" loginPath="/owner/login" />,
    children: [
      {
        element: <OwnerLayout />,
        children: [{ path: "/owner/staff", element: <StaffPage /> }],
      },
    ],
  },
  {
    // The applicant is not an owner yet.
    element: <RequireRole loginPath="/owner/become-partner" />,
    children: [
      { path: "/owner/application", element: <OwnerApplicationPage /> },
    ],
  },
  // The page itself asks to sign in.
  { path: "/company", element: <CompanyPage /> },
  { path: "*", element: <NotFoundPage /> },
];
