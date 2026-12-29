import { File } from "expo-file-system";
import type { ImagePickerAsset } from "expo-image-picker";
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

export type Answer = "ScoreA" | "ScoreB" | "SamePerson" | "OtherPerson" | "DontKnow";

// The moderator asks the players who came.
export interface Question {
  disputeId: string;
  kind: "Score" | "Person";
  // What the answers ScoreA and ScoreB mean
  scoreA: Score | null;
  scoreB: Score | null;
  // For Person: was it this player?
  player: Person | null;
  answer: Answer | null;
}

export interface MyDispute {
  id: string;
  kind: "Score" | "Person";
  isDecided: boolean;
  needsStatement: boolean;
}

// A dispute as one of its two sides sees it.
export interface Dispute {
  id: string;
  number: number;
  matchId: string;
  kind: "Score" | "Person";
  // For Person: whom it is about
  player: Person | null;
  openedAt: string;
  openedByMe: boolean;
  // A promise of the moderator, nothing happens by itself
  dueAt: string;
  myScore: Score | null;
  otherScore: Score | null;
  otherParty: Person | null;
  // Mine. The text of the other side is only for the moderator.
  text: string | null;
  files: { id: string; contentType: string; sizeBytes: number }[];
  // null until the players are asked
  answers: {
    scoreA: number;
    scoreB: number;
    samePerson: number;
    otherPerson: number;
    dontKnow: number;
    notAnswered: number;
  } | null;
  decision: {
    decision: "ScoreA" | "ScoreB" | "Rejected" | "NoResult";
    reason: string;
    at: string;
  } | null;
}

interface NewDispute {
  matchId: string;
  text: string;
  // One of the two
  score?: Score;
  playerId?: string;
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
  // null when a dispute about the score cannot be opened
  disputeUntil: string | null;
  // The rating is not written earlier
  ratingAt: string | null;
  // null before Final and when the match did not change the rating
  ratingChange: RatingChange | null;
  me: {
    side: "A" | "B" | null;
    hasEntered: boolean;
    canSendScore: boolean;
    sentScore: Score | null;
    canDisputeScore: boolean;
    canReportPlayer: boolean;
  };
  // Only the disputes of this player
  disputes: MyDispute[];
  questions: Question[];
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

    openDispute: build.mutation<Dispute, NewDispute>({
      query: ({ matchId, text, score, playerId }) => ({
        url: `/matches/${matchId}/disputes`,
        method: "POST",
        body: { kind: score ? "Score" : "Person", score, playerId, text },
      }),
      invalidatesTags: ["Matches"],
    }),

    getDispute: build.query<Dispute, { id: string; userId: string }>({
      query: ({ id }) => `/disputes/${id}`,
      providesTags: ["Matches"],
    }),

    writeStatement: build.mutation<Dispute, { id: string; text: string }>({
      query: ({ id, text }) => ({
        url: `/disputes/${id}/statement`,
        method: "PUT",
        body: { text },
      }),
      invalidatesTags: ["Matches"],
    }),

    addDisputeFile: build.mutation<null, { id: string; asset: ImagePickerAsset }>({
      query: ({ id, asset }) => {
        const body = new FormData();
        // The browser gives a ready file, the phone gives only its address.
        body.append("file", asset.file ?? new File(asset.uri));
        // A video can be 50 MB.
        return { url: `/disputes/${id}/files`, method: "POST", body, timeout: 300_000 };
      },
      invalidatesTags: ["Matches"],
    }),

    answerQuestion: build.mutation<null, { disputeId: string; answer: Answer }>({
      query: ({ disputeId, answer }) => ({
        url: `/disputes/${disputeId}/answer`,
        method: "POST",
        body: { answer },
      }),
      invalidatesTags: ["Matches"],
    }),
  }),
});

export const {
  useGetResultQuery,
  useSendScoreMutation,
  useOpenDisputeMutation,
  useGetDisputeQuery,
  useWriteStatementMutation,
  useAddDisputeFileMutation,
  useAnswerQuestionMutation,
} = resultsApi;
