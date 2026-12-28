import { baseApi } from "./baseApi";
import type { ComplexFilter, ComplexHide, ComplexList, ComplexShow } from "./types";

const url = "/admin/complexes";

export const complexesApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getComplexes: build.query<ComplexList, ComplexFilter>({
      query: ({ search, status }) => ({ url, params: { search, status, pageSize: 100 } }),
      providesTags: ["Complexes"],
    }),

    hideComplex: build.mutation<void, ComplexHide>({
      query: ({ id, reason, days }) => ({
        url: `${url}/${id}/hide`,
        method: "POST",
        data: { reason, days },
      }),
      invalidatesTags: ["Complexes", "Dashboard"],
    }),

    showComplex: build.mutation<void, ComplexShow>({
      query: ({ id, reason }) => ({
        url: `${url}/${id}/show`,
        method: "POST",
        data: { reason },
      }),
      invalidatesTags: ["Complexes", "Dashboard"],
    }),
  }),
});

export const { useGetComplexesQuery, useHideComplexMutation, useShowComplexMutation } =
  complexesApi;
