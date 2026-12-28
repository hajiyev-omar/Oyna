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
  const { data, currentData, isError, refetch } = useGetDashboardQuery();

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  const { bookings, fields, companies, disputes, forum, sms } = data;

  const bookingsPerDay = bookings?.days ?? [];
  const days = bookingsPerDay.map((day, index) => ({
    day: index + 1,
    count: day.count,
    isToday: index === bookingsPerDay.length - 1,
  }));

  const bookingsChange = bookings?.todayChangePercent ?? null;
  const turnoverChange = bookings?.turnoverChangePercent ?? null;
  const fieldsChange = fields?.activeChange ?? null;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.overview")}
        subtitle={t("admin.dashboard.subtitle")}
      />

      <div className="grid gap-4 md:grid-cols-3">
        <StatCard
          label={t("admin.dashboard.bookingsToday")}
          value={bookings ? formatNumber(bookings.today) : "—"}
          note={bookingsChange === null ? "" : `${formatChange(bookingsChange)}%`}
          danger={Number(bookingsChange) < 0}
        />
        <StatCard
          label={t("admin.dashboard.turnover")}
          value={bookings ? formatMoney(bookings.monthTurnoverMinor) : "—"}
          note={turnoverChange === null ? "" : `${formatChange(turnoverChange)}%`}
          danger={Number(turnoverChange) < 0}
        />
        <StatCard
          label={t("admin.dashboard.activeFields")}
          value={fields ? formatNumber(fields.active) : "—"}
          note={fieldsChange === null ? "" : formatChange(fieldsChange)}
          danger={Number(fieldsChange) < 0}
        />
      </div>

      <div className="grid grid-cols-1 items-start gap-4 xl:grid-cols-[minmax(0,1.62fr)_minmax(0,1fr)]">
        <Panel
          title={t("admin.dashboard.dailyBookings")}
          badge={
            <Badge tone="success">
              {t("admin.dashboard.today")} {bookings ? formatNumber(bookings.today) : "—"}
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
              count={fields?.waitingApplications}
            />
            <PendingRow
              to="/admin/company-requests"
              icon={FileText}
              label={t("admin.nav.companyRequests")}
              count={companies?.waitingApplications}
            />
            <PendingRow
              to="/admin/disputes"
              icon={Flag}
              label={t("admin.nav.disputes")}
              count={disputes?.open}
              danger
            />
            <PendingRow
              to="/admin/forum-reports"
              icon={MessageSquare}
              label={t("admin.nav.forumReports")}
              count={forum?.openComplaints}
            />
          </Panel>

          <Panel title={t("admin.dashboard.smsToday")}>
            <InfoRow
              label={t("admin.dashboard.smsSent")}
              value={sms ? formatNumber(sms.sent) : "—"}
            />
            <InfoRow
              label={t("admin.dashboard.smsConfirmed")}
              value={
                sms
                  ? `${formatNumber(sms.confirmed)} · ${percent(sms.confirmed, sms.sent)}%`
                  : "—"
              }
            />
          </Panel>
        </div>
      </div>
    </div>
  );
}
