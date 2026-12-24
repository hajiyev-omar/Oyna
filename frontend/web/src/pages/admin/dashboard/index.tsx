import { Building2, FileText, Flag, MessageSquare } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useGetDashboardQuery } from "@/shared/api/dashboardApi";
import { Badge } from "@/shared/ui/badge";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { Panel } from "@/shared/ui/panel";
import { DailyChart } from "./components/DailyChart";
import { PendingRow } from "./components/PendingRow";
import { SmsRow } from "./components/SmsRow";
import { StatCard } from "./components/StatCard";
import { prepareDashboard } from "./prepareDashboard";

export default function AdminDashboardPage() {
  const { t } = useTranslation();
  const { data: dashboard, isError, refetch } = useGetDashboardQuery();

  if (isError) return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!dashboard) return <Loading />;

  const data = prepareDashboard(dashboard);

  return (
    <div className="flex flex-col gap-6">
      <PageHeader title={t("admin.nav.overview")} subtitle={t("admin.dashboard.subtitle")} />

      <div className="grid gap-4 md:grid-cols-3">
        <StatCard label={t("admin.dashboard.bookingsToday")} value={data.bookingsToday} change={data.bookingsChange} />
        <StatCard label={t("admin.dashboard.turnover")} value={data.turnover} change={data.turnoverChange} />
        <StatCard
          label={t("admin.dashboard.activeFields")}
          value={data.activeFields}
          change={data.activeFieldsChange}
        />
      </div>

      <div className="grid grid-cols-1 items-start gap-4 xl:grid-cols-[minmax(0,1.62fr)_minmax(0,1fr)]">
        <Panel
          title={t("admin.dashboard.dailyBookings")}
          badge={
            <Badge tone="success">
              {t("admin.dashboard.today")} {data.bookingsToday}
            </Badge>
          }
        >
          <DailyChart days={data.days} />
        </Panel>

        <div className="flex min-w-0 flex-col gap-4">
          <Panel title={t("admin.dashboard.pending")}>
            <PendingRow
              to="/admin/field-requests"
              icon={Building2}
              label={t("admin.nav.fieldRequests")}
              count={data.fieldRequests}
            />
            <PendingRow
              to="/admin/company-requests"
              icon={FileText}
              label={t("admin.nav.companyRequests")}
              count={data.companyRequests}
            />
            <PendingRow to="/admin/disputes" icon={Flag} label={t("admin.nav.disputes")} count={data.disputes} danger />
            <PendingRow
              to="/admin/forum-reports"
              icon={MessageSquare}
              label={t("admin.nav.forumReports")}
              count={data.forumReports}
            />
          </Panel>

          <Panel title={t("admin.dashboard.smsToday")}>
            <SmsRow label={t("admin.dashboard.smsSent")} value={data.smsSent} />
            <SmsRow label={t("admin.dashboard.smsConfirmed")} value={data.smsConfirmed} />
            <SmsRow label={t("admin.dashboard.smsCost")} value={data.smsCost} />
          </Panel>
        </div>
      </div>
    </div>
  );
}
