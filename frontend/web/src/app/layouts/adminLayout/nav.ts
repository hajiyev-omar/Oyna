import { Building2, Columns2, FileText, Flag, LayoutGrid, MessageSquare, Settings, Trophy, User } from "lucide-react";

export const adminNav = [
  { path: "/admin", label: "admin.nav.overview", icon: LayoutGrid },
  {
    path: "/admin/field-requests",
    label: "admin.nav.fieldRequests",
    icon: Building2,
    badge: 3,
  },
  { path: "/admin/fields", label: "admin.nav.fields", icon: Columns2 },
  {
    path: "/admin/company-requests",
    label: "admin.nav.companyRequests",
    icon: FileText,
    badge: 1,
  },
  { path: "/admin/users", label: "admin.nav.users", icon: User },
  {
    path: "/admin/disputes",
    label: "admin.nav.disputes",
    icon: Flag,
    badge: 2,
  },
  {
    path: "/admin/championships",
    label: "admin.nav.championships",
    icon: Trophy,
  },
  {
    path: "/admin/forum-reports",
    label: "admin.nav.forumReports",
    icon: MessageSquare,
    badge: 5,
  },
  { path: "/admin/settings", label: "admin.nav.settings", icon: Settings },
] as const;
