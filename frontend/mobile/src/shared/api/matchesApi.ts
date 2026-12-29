import { baseApi } from "./baseApi";
import type { ProfileForm } from "./profileApi";

export interface MatchCard {
  id: string;
  startsAt: string;
  field: { id: string; name: string; complexName: string };
}

interface MyMatches {
  // Soonest first, also a match that is being played now.
  upcoming: MatchCard[];
}

// Who can join. The rating and the position are only for open matches.
export interface Conditions {
  access: "Closed" | "Open" | "OpenByRequest";
  ratingMin: number | null;
  ratingMax: number | null;
  neededPosition: ProfileForm["position"] | null;
}

interface NewMatch extends Conditions {
  requestId: string;
  bookingId: string;
}

export const matchesApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    // The user id is only for the cache: another user must not see old matches.
    getMyMatches: build.query<MyMatches, string>({
      query: () => "/matches/mine",
      providesTags: ["Matches"],
    }),

    createMatch: build.mutation<{ id: string }, NewMatch>({
      query: (body) => ({ url: "/matches", method: "POST", body }),
      // Also after an error: the match may be there and only the answer was lost.
      invalidatesTags: ["Matches", "Hours"],
    }),
  }),
});

export const { useGetMyMatchesQuery, useCreateMatchMutation } = matchesApi;
