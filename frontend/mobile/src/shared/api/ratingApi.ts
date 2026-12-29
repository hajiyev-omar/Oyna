import { baseApi } from "./baseApi";
import type { FieldFormat } from "./fieldsApi";
import type { ProfileForm } from "./profileApi";

// Places are counted inside the district. Without it: all of Baku.
interface RatingFilter {
  // Only for the cache: every player has their own row.
  userId: string;
  district?: string;
}

interface RatedPlayer extends ProfileForm {
  place: number;
  id: string;
  rating: number;
}

interface PlayerRatingPage {
  items: RatedPlayer[];
  nextCursor: string | null;
  me: {
    // null for a new player, and in another district
    place: number | null;
    name: string;
    rating: number | null;
    // Points in this month, null for a new player
    monthChange: number | null;
  } | null;
}

interface RatedTeam {
  place: number;
  id: string;
  name: string;
  logoUpdatedAt: string | null;
  district: string;
  format: FieldFormat;
  memberCount: number;
  rating: number;
}

interface TeamRatingPage {
  items: RatedTeam[];
  nextCursor: string | null;
  // The best team of this player inside the district
  mine: {
    place: number;
    id: string;
    name: string;
    logoUpdatedAt: string | null;
    rating: number;
    monthChange: number;
  } | null;
}

export const ratingApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    getPlayerRating: build.infiniteQuery<PlayerRatingPage, RatingFilter, string | undefined>({
      query: ({ queryArg: { district }, pageParam }) => ({
        url: "/players/rating",
        params: { district, cursor: pageParam },
      }),
      infiniteQueryOptions: {
        initialPageParam: undefined,
        getNextPageParam: ({ nextCursor }) => nextCursor ?? undefined,
      },
    }),

    getTeamRating: build.infiniteQuery<TeamRatingPage, RatingFilter, string | undefined>({
      query: ({ queryArg: { district }, pageParam }) => ({
        url: "/teams/rating",
        params: { district, cursor: pageParam },
      }),
      infiniteQueryOptions: {
        initialPageParam: undefined,
        getNextPageParam: ({ nextCursor }) => nextCursor ?? undefined,
      },
    }),
  }),
});

export const { useGetPlayerRatingInfiniteQuery, useGetTeamRatingInfiniteQuery } = ratingApi;
