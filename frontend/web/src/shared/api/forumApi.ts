import { baseApi } from "./baseApi";
import type { ForumDecide, ForumReport, ForumReportList, ForumTab, ForumUndo } from "./types";

const url = "/admin/forum";

export const forumApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getForumReports: build.query<ForumReportList, ForumTab>({
      query: (tab) => ({ url: `${url}/complaints`, params: { tab, pageSize: 100 } }),
      providesTags: ["Forum"],
    }),

    getForumReport: build.query<ForumReport, string>({
      query: (messageId) => ({ url: `${url}/messages/${messageId}` }),
      providesTags: ["Forum"],
    }),

    decideForumReport: build.mutation<void, ForumDecide>({
      query: ({ id, decision }) => ({
        url: `${url}/messages/${id}/decide`,
        method: "POST",
        data: { decision },
      }),
      invalidatesTags: ["Forum", "Dashboard"],
    }),

    showForumMessage: build.mutation<void, ForumUndo>({
      query: ({ id, reason }) => ({
        url: `${url}/messages/${id}/show`,
        method: "POST",
        data: { reason },
      }),
      invalidatesTags: ["Forum"],
    }),

    // Here the id is of the player, not of the message.
    liftWritingBan: build.mutation<void, ForumUndo>({
      query: ({ id, reason }) => ({
        url: `${url}/players/${id}/lift-writing-ban`,
        method: "POST",
        data: { reason },
      }),
      invalidatesTags: ["Forum"],
    }),
  }),
});

export const {
  useGetForumReportsQuery,
  useGetForumReportQuery,
  useDecideForumReportMutation,
  useShowForumMessageMutation,
  useLiftWritingBanMutation,
} = forumApi;
