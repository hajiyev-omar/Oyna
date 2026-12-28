import { baseApi } from "./baseApi";
import type { Settings, SettingsHistory, SettingsSave } from "./types";

const url = "/admin/settings";

export const settingsApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getSettings: build.query<Settings, void>({
      query: () => ({ url }),
      providesTags: ["Settings"],
    }),

    // The version tells the server which values the admin saw.
    saveSettings: build.mutation<Settings, SettingsSave>({
      query: (data) => ({ url, method: "PUT", data }),
      invalidatesTags: ["Settings"],
    }),

    getSettingsHistory: build.query<SettingsHistory, number>({
      query: (page) => ({ url: `${url}/history`, params: { page, pageSize: 10 } }),
      providesTags: ["Settings"],
    }),
  }),
});

export const { useGetSettingsQuery, useSaveSettingsMutation, useGetSettingsHistoryQuery } =
  settingsApi;
