import { baseApi } from "./baseApi";
import type {
  BusyComplexes,
  Championship,
  ChampionshipCreate,
  ChampionshipList,
  ChampionshipPublish,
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
} = championshipsApi;
