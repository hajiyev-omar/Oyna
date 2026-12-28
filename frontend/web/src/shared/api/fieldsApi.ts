import { baseApi } from "./baseApi";
import type { FieldHours, FieldList, FieldsFilter } from "./types";

export const fieldsApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getFields: build.query<FieldList, FieldsFilter>({
      query: ({ complexId, format }) => ({
        url: "/fields",
        params: { complexId, format, pageSize: 100 },
      }),
    }),

    // Free hours change all the time, so they are never taken from the cache.
    getFieldHours: build.query<FieldHours, { fieldId: string; date: string }>({
      query: ({ fieldId, date }) => ({ url: `/fields/${fieldId}/hours`, params: { date } }),
      keepUnusedDataFor: 0,
    }),
  }),
});

export const { useGetFieldsQuery, useGetFieldHoursQuery } = fieldsApi;
