import { baseApi } from "./baseApi";

export interface MyTeam {
  id: string;
  name: string;
  memberCount: number;
  role: "Captain" | "Deputy" | "Player";
}

export const teamsApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    // The user id is only for the cache: another user must not see these teams.
    getMyTeams: build.query<MyTeam[], string>({
      query: () => "/teams/mine",
      transformResponse: ({ teams }: { teams: MyTeam[] }) => teams,
    }),
  }),
});

export const { useGetMyTeamsQuery } = teamsApi;
