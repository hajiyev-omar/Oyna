import { baseApi } from "./baseApi";
import { dashboardMock } from "./mocks/dashboardMock";

export interface Dashboard {
  bookingsToday: number;
  bookingsBefore: number;
  turnover: number;
  turnoverBefore: number;
  activeFields: number;
  activeFieldsBefore: number;
  bookingsPerDay: number[];
  fieldRequests: number;
  companyRequests: number;
  disputes: number;
  forumReports: number;
  smsSent: number;
  smsConfirmed: number;
  smsCost: number;
  smsBudget: number;
}

export const dashboardApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getDashboard: build.query<Dashboard, void>({
      queryFn: () => ({ data: dashboardMock }),
    }),
  }),
});

export const { useGetDashboardQuery } = dashboardApi;
