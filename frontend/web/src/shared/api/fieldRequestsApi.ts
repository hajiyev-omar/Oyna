import { baseApi } from "./baseApi";
import type { FieldRequest, FieldRequestList, FieldRequestReject } from "./types";

const url = "/admin/field-applications";

export const fieldRequestsApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getFieldRequests: build.query<FieldRequestList, "New" | "Archive">({
      query: (tab) => ({ url, params: { tab, pageSize: 100 } }),
      providesTags: ["FieldRequests"],
    }),

    getFieldRequest: build.query<FieldRequest, string>({
      query: (id) => ({ url: `${url}/${id}` }),
      providesTags: ["FieldRequests"],
    }),

    approveFieldRequest: build.mutation<void, string>({
      query: (id) => ({ url: `${url}/${id}/approve`, method: "POST" }),
      invalidatesTags: ["FieldRequests", "Dashboard"],
    }),

    rejectFieldRequest: build.mutation<void, FieldRequestReject>({
      query: ({ id, reason, message }) => ({
        url: `${url}/${id}/reject`,
        method: "POST",
        data: { reason, message },
      }),
      invalidatesTags: ["FieldRequests", "Dashboard"],
    }),

    // A file needs the access token, so we load it and get a local address for it.
    getFieldRequestFile: build.query<string, { id: string; fileId: string }>({
      query: ({ id, fileId }) => ({
        url: `/field-applications/${id}/files/${fileId}`,
        responseType: "blob",
      }),
      transformResponse: (file: Blob) => URL.createObjectURL(file),
    }),
  }),
});

export const {
  useGetFieldRequestsQuery,
  useGetFieldRequestQuery,
  useApproveFieldRequestMutation,
  useRejectFieldRequestMutation,
  useGetFieldRequestFileQuery,
} = fieldRequestsApi;
