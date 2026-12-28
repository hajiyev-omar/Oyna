import { baseApi } from "./baseApi";
import type {
  ApplicationDetails,
  ApplicationIds,
  ApplicationList,
  ApplicationReject,
  BusyComplexes,
  Championship,
  ChampionshipCancel,
  ChampionshipCreate,
  ChampionshipList,
  ChampionshipPublish,
  ChampionshipReopen,
  ChampionshipSave,
} from "./types";

const url = "/admin/championships";

export const championshipsApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getChampionships: build.query<ChampionshipList, void>({
      query: () => ({ url, params: { pageSize: 100 } }),
      providesTags: ["Championships"],
    }),

    getChampionship: build.query<Championship, string>({
      query: (id) => ({ url: `${url}/${id}` }),
      providesTags: ["Championships"],
    }),

    // Hours when the chosen complexes have no free field
    getBusyComplexes: build.query<BusyComplexes, string>({
      query: (id) => ({ url: `${url}/${id}/busy` }),
      providesTags: ["Championships"],
    }),

    createChampionship: build.mutation<Championship, ChampionshipCreate>({
      query: (data) => ({ url, method: "POST", data }),
      invalidatesTags: ["Championships"],
    }),

    saveChampionship: build.mutation<Championship, ChampionshipSave>({
      query: ({ id, ...data }) => ({ url: `${url}/${id}`, method: "PUT", data }),
      invalidatesTags: ["Championships"],
    }),

    publishChampionship: build.mutation<Championship, ChampionshipPublish>({
      query: ({ id, version }) => ({
        url: `${url}/${id}/publish`,
        method: "POST",
        data: { version },
      }),
      invalidatesTags: ["Championships"],
    }),

    deleteChampionship: build.mutation<void, string>({
      query: (id) => ({ url: `${url}/${id}`, method: "DELETE" }),
      invalidatesTags: ["Championships"],
    }),

    closeRegistration: build.mutation<Championship, string>({
      query: (id) => ({ url: `${url}/${id}/close`, method: "POST" }),
      invalidatesTags: ["Championships"],
    }),

    reopenRegistration: build.mutation<Championship, ChampionshipReopen>({
      query: ({ id, registrationUntil }) => ({
        url: `${url}/${id}/reopen`,
        method: "POST",
        data: { registrationUntil },
      }),
      invalidatesTags: ["Championships"],
    }),

    cancelChampionship: build.mutation<Championship, ChampionshipCancel>({
      query: ({ id, reason }) => ({
        url: `${url}/${id}/cancel`,
        method: "POST",
        data: { reason },
      }),
      invalidatesTags: ["Championships"],
    }),

    formGroups: build.mutation<Championship, string>({
      query: (id) => ({ url: `${url}/${id}/groups`, method: "POST" }),
      invalidatesTags: ["Championships"],
    }),

    getApplications: build.query<ApplicationList, { id: string; page: number }>({
      query: ({ id, page }) => ({
        url: `${url}/${id}/applications`,
        params: { page, pageSize: 20 },
      }),
      providesTags: ["Championships"],
    }),

    getApplication: build.query<ApplicationDetails, ApplicationIds>({
      query: ({ championshipId, applicationId }) => ({
        url: `${url}/${championshipId}/applications/${applicationId}`,
      }),
      providesTags: ["Championships"],
    }),

    approveApplication: build.mutation<void, ApplicationIds>({
      query: ({ championshipId, applicationId }) => ({
        url: `${url}/${championshipId}/applications/${applicationId}/approve`,
        method: "POST",
      }),
      invalidatesTags: ["Championships"],
    }),

    rejectApplication: build.mutation<void, ApplicationReject>({
      query: ({ championshipId, applicationId, reason }) => ({
        url: `${url}/${championshipId}/applications/${applicationId}/reject`,
        method: "POST",
        data: { reason },
      }),
      invalidatesTags: ["Championships"],
    }),
  }),
});

export const {
  useGetChampionshipsQuery,
  useGetChampionshipQuery,
  useGetBusyComplexesQuery,
  useCreateChampionshipMutation,
  useSaveChampionshipMutation,
  usePublishChampionshipMutation,
  useDeleteChampionshipMutation,
  useCloseRegistrationMutation,
  useReopenRegistrationMutation,
  useCancelChampionshipMutation,
  useFormGroupsMutation,
  useGetApplicationsQuery,
  useGetApplicationQuery,
  useApproveApplicationMutation,
  useRejectApplicationMutation,
} = championshipsApi;
