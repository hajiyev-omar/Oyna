import { Building2, FileText, Flag, MessageSquare } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useGetDashboardQuery } from "@/shared/api/dashboardApi";
import {
  formatChange,
  formatMoney,
  formatNumber,
  percent,
} from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { InfoRow } from "@/shared/ui/info-row";
import { PageHeader } from "@/shared/ui/page-header";
import { Panel } from "@/shared/ui/panel";
import { StatCard } from "@/shared/ui/stat-card";
import { DailyChart } from "./components/DailyChart";
import { PendingRow } from "./components/PendingRow";

export default function AdminDashboardPage() {
  const { t } = useTranslation();
  const { data, isError, refetch } = useGetDashboardQuery();

  if (isError)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  const days = data.bookingsPerDay.map((count, index) => ({
    day: index + 1,
    count,
    isToday: index === data.bookingsPerDay.length - 1,
  }));

  const bookingsChange = percent(
    data.bookingsToday - data.bookingsBefore,
    data.bookingsBefore,
  );
  const turnoverChange = percent(
    data.turnover - data.turnoverBefore,
    data.turnoverBefore,
  );
  const fieldsChange = data.activeFields - data.activeFieldsBefore;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.overview")}
        subtitle={t("admin.dashboard.subtitle")}
      />

      <div className="grid gap-4 md:grid-cols-3">
        <StatCard
          label={t("admin.dashboard.bookingsToday")}
          value={formatNumber(data.bookingsToday)}
          note={`${formatChange(bookingsChange)}%`}
          danger={bookingsChange < 0}
        />
        <StatCard
          label={t("admin.dashboard.turnover")}
          value={formatMoney(data.turnover)}
          note={`${formatChange(turnoverChange)}%`}
          danger={turnoverChange < 0}
        />
        <StatCard
          label={t("admin.dashboard.activeFields")}
          value={formatNumber(data.activeFields)}
          note={formatChange(fieldsChange)}
          danger={fieldsChange < 0}
        />
      </div>

      <div className="grid grid-cols-1 items-start gap-4 xl:grid-cols-[minmax(0,1.62fr)_minmax(0,1fr)]">
        <Panel
          title={t("admin.dashboard.dailyBookings")}
          badge={
            <Badge tone="success">
              {t("admin.dashboard.today")} {formatNumber(data.bookingsToday)}
            </Badge>
          }
        >
          <DailyChart days={days} />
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
            <PendingRow
              to="/admin/disputes"
              icon={Flag}
              label={t("admin.nav.disputes")}
              count={data.disputes}
              danger
            />
            <PendingRow
              to="/admin/forum-reports"
              icon={MessageSquare}
              label={t("admin.nav.forumReports")}
              count={data.forumReports}
            />
          </Panel>

          <Panel title={t("admin.dashboard.smsToday")}>
            <InfoRow
              label={t("admin.dashboard.smsSent")}
              value={formatNumber(data.smsSent)}
            />
            <InfoRow
              label={t("admin.dashboard.smsConfirmed")}
              value={`${formatNumber(data.smsConfirmed)} · ${percent(data.smsConfirmed, data.smsSent)}%`}
            />
            <InfoRow
              label={t("admin.dashboard.smsCost")}
              value={`${formatMoney(data.smsCost)} / ${formatMoney(data.smsBudget)}`}
            />
          </Panel>
        </div>
      </div>
    </div>
  );
}
