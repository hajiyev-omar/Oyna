import { useTranslation } from "react-i18next";
import { PanelLayout } from "@/app/layouts/panelLayout";
import { useGetDashboardQuery } from "@/shared/api/dashboardApi";
import { adminNav } from "./nav";

export default function AdminLayout() {
  const { t } = useTranslation();
  // The dashboard page shows the same answer, so this also updates its numbers.
  const { data } = useGetDashboardQuery(undefined, {
    pollingInterval: 60_000,
    refetchOnFocus: true,
  });

  return (
    <PanelLayout
      role={t("admin.role")}
      title={t("admin.platform")}
      person={t("admin.moderator")}
      nav={adminNav}
      badges={{
        "/admin/field-requests": data?.fields?.waitingApplications,
        "/admin/company-requests": data?.companies?.waitingApplications,
        "/admin/disputes": data?.disputes?.open,
        "/admin/forum-reports": data?.forum?.openComplaints,
      }}
    />
  );
}
