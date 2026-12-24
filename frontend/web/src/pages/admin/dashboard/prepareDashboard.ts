import type { Dashboard } from "@/shared/api/dashboardApi";
import type { Day } from "./components/DailyChart";

export function prepareDashboard(data: Dashboard) {
  const days: Day[] = [];

  return {
    bookingsToday: "—",
    bookingsChange: "",

    turnover: "—",
    turnoverChange: "",

    activeFields: "—",
    activeFieldsChange: "",

    days,

    fieldRequests: data.fieldRequests,
    companyRequests: 0,
    disputes: 0,
    forumReports: 0,

    smsSent: "—",
    smsConfirmed: "—",
    smsCost: "—",
  };
}
