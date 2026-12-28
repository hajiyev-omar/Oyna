import { baseApi } from "./baseApi";

export interface MatchCard {
  id: string;
  startsAt: string;
  field: { id: string; name: string; complexName: string };
}

interface MyMatches {
  // Soonest first, also a match that is being played now.
  upcoming: MatchCard[];
}

export const matchesApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    // The user id is only for the cache: another user must not see old matches.
    getMyMatches: build.query<MyMatches, string>({
      query: () => "/matches/mine",
    }),
  }),
});

export const { useGetMyMatchesQuery } = matchesApi;
