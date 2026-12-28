import { baseApi } from "./baseApi";
import type { Dispute, DisputeDecide, DisputeFilter, DisputeList } from "./types";

const url = "/admin/disputes";

export const disputesApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getDisputes: build.query<DisputeList, DisputeFilter>({
      query: (params) => ({ url, params }),
      providesTags: ["Disputes"],
    }),

    getDispute: build.query<Dispute, string>({
      query: (id) => ({ url: `${url}/${id}` }),
      providesTags: ["Disputes"],
    }),

    askPlayers: build.mutation<void, string>({
      query: (id) => ({ url: `${url}/${id}/ask`, method: "POST" }),
      invalidatesTags: ["Disputes"],
    }),

    decideDispute: build.mutation<void, DisputeDecide>({
      query: ({ id, decision, reason }) => ({
        url: `${url}/${id}/decide`,
        method: "POST",
        data: { decision, reason },
      }),
      invalidatesTags: ["Disputes", "Dashboard", "Users"],
    }),

    // A file needs the access token, so we load it and get a local address for it.
    getDisputeFile: build.query<string, { id: string; fileId: string }>({
      query: ({ id, fileId }) => ({
        url: `/disputes/${id}/files/${fileId}`,
        responseType: "blob",
        // A video can be up to 50 MB.
        timeout: 300_000,
      }),
      transformResponse: (file: Blob) => URL.createObjectURL(file),
    }),

    getPlayerPhoto: build.query<string, string>({
      query: (playerId) => ({
        url: `/admin/players/${playerId}/photo`,
        responseType: "blob",
      }),
      transformResponse: (file: Blob) => URL.createObjectURL(file),
    }),
  }),
});

export const {
  useGetDisputesQuery,
  useGetDisputeQuery,
  useAskPlayersMutation,
  useDecideDisputeMutation,
  useGetDisputeFileQuery,
  useGetPlayerPhotoQuery,
} = disputesApi;
