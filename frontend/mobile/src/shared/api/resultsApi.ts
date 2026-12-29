import { baseApi } from "./baseApi";

export interface Score {
  // Side A is the side of the captain of the match.
  scoreA: number;
  scoreB: number;
}

interface Person {
  id: string;
  name: string;
}

interface ResultSide {
  captain: Person | null;
  // Who sends the score: the captain, or another player when the captain did not come. null when nobody came.
  scorer: Person | null;
  hasSent: boolean;
}

export interface RatingChange {
  kind: "Match" | "LateLeave" | "NoShow";
  // null for a new player
  delta: number | null;
  before: number | null;
  after: number | null;
  isNew: boolean;
}

// The result as this player sees it.
export interface MatchResult {
  matchId: string;
  status: "AwaitingScores" | "OneSubmitted" | "Disputed" | "Accepted" | "Final";
  source: "Agreed" | "Timeout" | "Admin" | "NoResult" | null;
  // Only when it is accepted
  score: Score | null;
  // null when the captain did not confirm the sides: there will be no result
  sides: { a: ResultSide; b: ResultSide } | null;
  enteredCount: number;
  seatCount: number;
  noResultAt: string;
  // The time of the second side, then the first score stands
  answerUntil: string | null;
  // The rating is not written earlier
  ratingAt: string | null;
  // null before Final and when the match did not change the rating
  ratingChange: RatingChange | null;
  me: {
    side: "A" | "B" | null;
    hasEntered: boolean;
    canSendScore: boolean;
    sentScore: Score | null;
  };
  serverTime: string;
}

export const resultsApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    // The user id is only for the cache: every player sees their own result.
    getResult: build.query<MatchResult, { matchId: string; userId: string }>({
      query: ({ matchId }) => `/matches/${matchId}/result`,
      providesTags: ["Matches"],
    }),

    sendScore: build.mutation<MatchResult, Score & { matchId: string }>({
      query: ({ matchId, ...body }) => ({ url: `/matches/${matchId}/score`, method: "POST", body }),
      // After an error too: another player may be the one who sends the score now.
      invalidatesTags: ["Matches"],
    }),
  }),
});

export const { useGetResultQuery, useSendScoreMutation } = resultsApi;
