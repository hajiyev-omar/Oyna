import { baseApi } from "./baseApi";
import type {
  Game,
  GameIds,
  GamePlan,
  GameResultRemove,
  GameResultSave,
  StandingsGroup,
} from "./types";

const gameUrl = ({ championshipId, gameId }: GameIds) =>
  `/admin/championships/${championshipId}/games/${gameId}`;

export const gamesApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getGames: build.query<Game[], string>({
      query: (championshipId) => ({ url: `/admin/championships/${championshipId}/games` }),
      transformResponse: (data: { games: Game[] }) => data.games,
      providesTags: ["Championships"],
    }),

    // The tables are only in the public answer.
    getStandings: build.query<StandingsGroup[], string>({
      query: (championshipId) => ({ url: `/championships/${championshipId}/games` }),
      transformResponse: (data: { groups: StandingsGroup[] }) => data.groups,
      providesTags: ["Championships"],
    }),

    planGame: build.mutation<Game, GamePlan>({
      query: ({ fieldId, startsAt, ...ids }) => ({
        url: `${gameUrl(ids)}/slot`,
        method: "PUT",
        data: { fieldId, startsAt },
      }),
      invalidatesTags: ["Championships"],
    }),

    clearGameSlot: build.mutation<Game, GameIds>({
      query: (ids) => ({ url: `${gameUrl(ids)}/slot`, method: "DELETE" }),
      invalidatesTags: ["Championships"],
    }),

    saveGameResult: build.mutation<Game, GameResultSave>({
      query: ({ championshipId, gameId, ...data }) => ({
        url: `${gameUrl({ championshipId, gameId })}/result`,
        method: "PUT",
        data,
      }),
      invalidatesTags: ["Championships"],
    }),

    removeGameResult: build.mutation<Game, GameResultRemove>({
      query: ({ resultNo, ...ids }) => ({
        url: `${gameUrl(ids)}/result`,
        method: "DELETE",
        params: { resultNo },
      }),
      invalidatesTags: ["Championships"],
    }),
  }),
});

export const {
  useGetGamesQuery,
  useGetStandingsQuery,
  usePlanGameMutation,
  useClearGameSlotMutation,
  useSaveGameResultMutation,
  useRemoveGameResultMutation,
} = gamesApi;
