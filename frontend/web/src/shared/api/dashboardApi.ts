import { baseApi } from "./baseApi";
import { dashboardMock } from "./mocks/dashboardMock";
import type { Dashboard } from "./types";

export const dashboardApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getDashboard: build.query<Dashboard, void>({
      queryFn: () => ({ data: dashboardMock }), // temporary
    }),
  }),
});

export const { useGetDashboardQuery } = dashboardApi;
