import { baseApi } from "./baseApi";
import type { CompanyRequest, CompanyRequestList, RequestReject } from "./types";

const url = "/admin/company-applications";

export const companyRequestsApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getCompanyRequests: build.query<CompanyRequestList, void>({
      query: () => ({ url, params: { pageSize: 100 } }),
      providesTags: ["CompanyRequests"],
    }),

    getCompanyRequest: build.query<CompanyRequest, string>({
      query: (id) => ({ url: `${url}/${id}` }),
      providesTags: ["CompanyRequests"],
    }),

    approveCompanyRequest: build.mutation<void, string>({
      query: (id) => ({ url: `${url}/${id}/approve`, method: "POST" }),
      invalidatesTags: ["CompanyRequests", "Dashboard"],
    }),

    rejectCompanyRequest: build.mutation<void, RequestReject>({
      query: ({ id, reason, message }) => ({
        url: `${url}/${id}/reject`,
        method: "POST",
        data: { reason, message },
      }),
      invalidatesTags: ["CompanyRequests", "Dashboard"],
    }),

    // A file needs the access token, so we load it and get a local address for it.
    getCompanyRequestFile: build.query<string, { id: string; fileId: string }>({
      query: ({ id, fileId }) => ({
        url: `/company-applications/${id}/files/${fileId}`,
        responseType: "blob",
      }),
      transformResponse: (file: Blob) => URL.createObjectURL(file),
    }),
  }),
});

export const {
  useGetCompanyRequestsQuery,
  useGetCompanyRequestQuery,
  useApproveCompanyRequestMutation,
  useRejectCompanyRequestMutation,
  useGetCompanyRequestFileQuery,
} = companyRequestsApi;
